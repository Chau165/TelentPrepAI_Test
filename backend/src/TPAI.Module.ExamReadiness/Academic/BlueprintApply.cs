using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using Microsoft.EntityFrameworkCore.Storage;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;

namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintApply
{
    private static string Code() => $"BP-{Guid.NewGuid():N}";

    public static async Task<bool> Commit(ExamReadinessDbContext db, SourceStagingService staging, FlowRow flow, int revision,
        bool publish, decimal maxScore, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var current = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WITH (UPDLOCK) WHERE Id={flow.Id} AND OwnerId={flow.OwnerId}").SingleAsync(ct);
        if (current.Revision != revision || revision < 1) throw new AcademicValidationException("Cần xem lại phiên bản mới nhất.");
        if (publish && current.ApprovedAt == null) throw new AcademicValidationException("Phải duyệt trước khi xuất bản.");
        if (current.PublishedAt != null || (!publish && current.ApprovedAt != null)) return false;
        var rows = JsonSerializer.Deserialize<BlueprintRevision[]>(current.History)!.Last().Lessons;
        BlueprintBook.Validate(rows);
        var track = await db.ExamTracks.SingleAsync(x => x.Id == current.TrackId, ct);
        var rule = await db.AdmissionRuleSets.SingleAsync(x => x.Id == track.RuleSetId, ct);
        if (rule.Status != "DRAFT" || !track.IsActive || track.CurriculumVersionId != current.CurriculumId ||
            !await db.Schools.AnyAsync(x => x.Id == current.SchoolId && x.IsActive, ct) ||
            !await db.SchoolExamOfferings.AnyAsync(o => o.SchoolId == current.SchoolId && o.ExamTrackId == track.Id && o.IsActive, ct))
            throw new AcademicValidationException("Cấu hình trường, kỳ thi hoặc quy chế đã thay đổi.");
        var now = DateTime.UtcNow;
        var actor = current.OwnerId;
        if (publish)
        {
            var curriculum = await db.CurriculumVersions.SingleAsync(x => x.Id == current.CurriculumId, ct);
            var lessons = await db.LessonContents.Where(x => db.CurriculumUnits.Any(u => u.Id == x.CurriculumUnitId && u.CurriculumVersionId == curriculum.Id)).ToListAsync(ct);
            if (curriculum.Status != "DRAFT" || lessons.Count != rows.Length || lessons.Any(x => x.ApprovalStatus != "DRAFT") || !NonEmpty(rule.SourceReference, 1000))
                throw new AcademicValidationException("Cần đủ bài nháp và nguồn quy chế trước khi xuất bản.");
            foreach (var source in rows.GroupBy(r => r.SourceId))
            {
                var m = await staging.GetAsync(source.Key, ct);
                if (m == null || m.FlowId != current.Id || m.UploadedBy != actor || m.Status != "INDEXED" ||
                    source.Any(row => !lessons.Any(l => l.SourceMaterialId == source.Key && l.CurriculumUnitId == row.Id && l.Title == row.Title)))
                    throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
                await BlueprintBook.VerifyFile(staging, m, source.First().Hash, ct);
            }
            foreach (var lesson in lessons)
            {
                lesson.ApprovalStatus = "APPROVED"; lesson.ApprovedAt = now; lesson.ApprovedBy = actor;
            }
            curriculum.Status = rule.Status = "PUBLISHED"; curriculum.PublishedAt = rule.PublishedAt = now; curriculum.PublishedBy = rule.PublishedBy = actor;
            await db.SaveChangesAsync(ct);
            await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET PublishedAt={now} WHERE Id={current.Id}", ct);
            await tx.CommitAsync(ct);
            return true;
        }
        if (maxScore <= 0 || maxScore > 1000 || await db.ExamComponents.AnyAsync(c => c.ExamTrackId == track.Id, ct))
            throw new AcademicValidationException("Kiểm tra thang điểm và các thành phần kỳ thi.");
        var sources = new List<StagedSourceManifest>();
        foreach (var group in rows.GroupBy(r => r.SourceId))
        {
            var m = await BlueprintBook.Source(staging, group.Key, actor, ct);
            if (m.FlowId != flow.Id || group.Any(x => x.Hash != m.Sha256 || x.File != m.OriginalFileName) ||
                await db.LearningMaterials.AnyAsync(x => x.StorageUri == $"local-staging://{m.Id:N}/{m.StoredFileName}", ct))
                throw new AcademicValidationException("Nguồn đã thay đổi hoặc đã được liên kết.");
            sources.Add(m);
        }
        await using var learning = new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(db.Database.GetDbConnection()).Options);
        await learning.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
        var subject = await learning.Subjects.SingleOrDefaultAsync(x => x.Name == current.Subject, ct);
        if (subject == null)
        {
            subject = new Subject { Id = Guid.NewGuid(), Code = Code(), Name = current.Subject, IsActive = true };
            learning.Subjects.Add(subject);
        }
        if (!subject.IsActive) throw new AcademicValidationException("Môn học đã ngừng hoạt động.");
        var skills = new Dictionary<Guid, Guid>();
        foreach (var row in rows)
        {
            var domain = await learning.KnowledgeDomains.SingleOrDefaultAsync(d => d.SubjectId == subject.Id && d.Name == row.Domain, ct);
            if (domain == null)
            {
                domain = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subject.Id, Code = Code(), Name = row.Domain };
                learning.KnowledgeDomains.Add(domain);
            }
            var topic = await learning.KnowledgeTopics.SingleOrDefaultAsync(t => t.DomainId == domain.Id && t.Name == row.Topic, ct);
            if (topic == null)
            {
                topic = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = domain.Id, Code = Code(), Name = row.Topic };
                learning.KnowledgeTopics.Add(topic);
            }
            var skill = await learning.Skills.SingleOrDefaultAsync(s => s.TopicId == topic.Id && s.Name == row.Skill && s.GradeLevel == current.Grade, ct);
            if (skill == null)
            {
                skill = new Skill
                {
                    Id = Guid.NewGuid(),
                    TopicId = topic.Id,
                    Code = Code(),
                    Name = row.Skill,
                    LearningObjective = row.Objective,
                    GradeLevel = current.Grade,
                    DifficultyTier = 1,
                    IsActive = true,
                    CreatedAt = now
                };
                learning.Skills.Add(skill);
            }
            if (!skill.IsActive || skills.ContainsValue(skill.Id)) throw new AcademicValidationException("Kỹ năng trùng hoặc ngừng hoạt động.");
            skills.Add(row.Id, skill.Id);
            await learning.SaveChangesAsync(ct);
        }
        var edges = (await learning.SkillPrerequisites.Select(e => new { e.SkillId, e.PrerequisiteSkillId }).ToListAsync(ct)).Select(e => (e.SkillId, e.PrerequisiteSkillId)).ToList();
        foreach (var r in rows)
            foreach (var p in r.Requires)
            {
                var edge = (skills[r.Id], skills[p]);
                if (edges.Contains(edge)) continue;
                if (SkillGraph.WouldCreateCycle(edge.Item1, edge.Item2, edges)) throw new AcademicValidationException("Tiên quyết xung đột với đồ thị hiện tại.");
                learning.SkillPrerequisites.Add(new SkillPrerequisite { Id = Guid.NewGuid(), SkillId = edge.Item1, PrerequisiteSkillId = edge.Item2, MinMasteryThreshold = 0.7m, CreatedAt = now });
                edges.Add(edge);
            }
        await learning.SaveChangesAsync(ct);
        db.CurriculumVersions.Add(new CurriculumVersion { Id = current.Id, Name = track.Name, Code = rule.Code, VersionNo = 1, Status = "DRAFT", CreatedBy = actor, CreatedAt = now });
        var component = new ExamComponent { Id = Guid.NewGuid(), ExamTrackId = track.Id, SubjectId = subject.Id, Code = Code(), Name = subject.Name, Weight = 1, MaxScore = maxScore, IsActive = true, DisplayOrder = 1 };
        db.ExamComponents.Add(component);
        await db.SaveChangesAsync(ct);
        track.CurriculumVersionId = current.Id;
        var order = 0;
        foreach (var chapter in rows.GroupBy(r => r.Chapter))
        {
            var parent = Guid.NewGuid();
            db.CurriculumUnits.Add(new CurriculumUnit { Id = parent, CurriculumVersionId = current.Id, Title = chapter.Key, UnitType = "CHAPTER", SortOrder = ++order, IsActive = true });
            foreach (var row in chapter)
            {
                db.ExamComponentSkills.Add(new ExamComponentSkill { Id = Guid.NewGuid(), ExamComponentId = component.Id, SkillId = skills[row.Id], PriorityWeight = 1, IsRequired = true });
                db.CurriculumUnits.Add(new CurriculumUnit { Id = row.Id, CurriculumVersionId = current.Id, ParentUnitId = parent, Title = row.Title, SkillId = skills[row.Id], UnitType = "LESSON", SortOrder = ++order, IsActive = true });
            }
        }
        await db.SaveChangesAsync(ct);
        foreach (var m in sources)
        {
            m.CurriculumUnitId = rows.First(r => r.SourceId == m.Id).Id;
            m.LearningMaterialId = m.Id;
            db.LearningMaterials.Add(new LearningMaterial
            {
                Id = m.Id,
                CurriculumUnitId = m.CurriculumUnitId,
                UploadedBy = actor,
                Title = m.OriginalFileName,
                MaterialType = AcademicCurriculumEndpoints.MaterialTypeFromExtension(Path.GetExtension(m.OriginalFileName)),
                StorageUri = $"local-staging://{m.Id:N}/{m.StoredFileName}",
                SourceCitation = m.SourceCitation,
                ApprovalStatus = "DRAFT",
                CreatedAt = now
            });
        }
        await db.SaveChangesAsync(ct);
        foreach (var row in rows)
            db.LessonContents.Add(new LessonContent
            {
                Id = Guid.NewGuid(),
                CurriculumUnitId = row.Id,
                SourceMaterialId = row.SourceId,
                Title = row.Title,
                ContentType = "TEXT",
                VersionNo = 1,
                ApprovalStatus = "DRAFT",
                CreatedAt = now,
                ContentJson = JsonSerializer.Serialize(new
                {
                    title = row.Title,
                    body = row.Body,
                    objective = row.Objective,
                    citations = new[] { new { value = row.Citation, status = "UNVERIFIED" } },
                    provenance = new { deepTutorBookId = row.Book, pageId = row.Page, sourceId = row.SourceId, sha256 = row.Hash }
                })
            });
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET CurriculumId={current.Id},ApprovedAt={now} WHERE Id={current.Id}", ct);
        await tx.CommitAsync(ct);
        // SQL owns the link. A stale manifest must not turn a committed approval into a failed one.
        foreach (var m in sources)
        {
            try { await staging.SaveAsync(m, CancellationToken.None); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* repaired on read */ }
        }
        return true;
    }
}
