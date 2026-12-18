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
        var school = await db.Schools.SingleAsync(x => x.Id == current.SchoolId, ct);
        if (rule.Status != "DRAFT" || rule.AcademicYear != current.AcademicYear || !track.IsActive ||
            (current.CurriculumId != null && track.CurriculumVersionId != current.CurriculumId) || !school.IsActive ||
            !await db.SchoolExamOfferings.AnyAsync(o => o.SchoolId == current.SchoolId && o.ExamTrackId == track.Id && o.IsActive, ct))
            throw new AcademicValidationException("Cấu hình trường, kỳ thi hoặc quy chế đã thay đổi.");
        var curriculumId = track.CurriculumVersionId ?? current.CurriculumId ?? current.Id;
        var now = DateTime.UtcNow;
        var actor = current.OwnerId;
        if (publish)
        {
            var ruleSource = new BlueprintRuleSourceEvidence(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear,
                rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence,
                rule.BlueprintSourceDecision, rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt,
                rule.BlueprintSourceReviewNote);
            var cohort = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WHERE SchoolId={current.SchoolId} AND TrackId={current.TrackId} AND AcademicYear={current.AcademicYear}").ToListAsync(ct);
            var cohortRows = new List<(FlowRow Flow, BlueprintLesson[] Lessons)>();
            foreach (var member in cohort)
            {
                if (member.Revision < 1) throw new AcademicValidationException("Mọi môn của kỳ thi phải có bản thiết kế trước khi xuất bản.");
                var history = JsonSerializer.Deserialize<BlueprintRevision[]>(member.History) ?? [];
                if (history.Length < member.Revision) throw new AcademicValidationException("Thiếu lịch sử bản thiết kế của một môn trong kỳ thi.");
                var memberLessons = history[member.Revision - 1].Lessons;
                BlueprintBook.Validate(memberLessons);
                cohortRows.Add((member, memberLessons));
            }
            var citations = cohortRows.SelectMany(x => x.Lessons).SelectMany(BlueprintBook.CitationsForReview).ToArray();
            BlueprintPublicationPolicy.ValidatePublication(ruleSource, school.Name, school.ProvinceCode,
                current.AcademicYear, citations, cohort.Count, cohort.Count(x => x.ApprovedAt != null));

            var curriculum = await db.CurriculumVersions.SingleAsync(x => x.Id == curriculumId, ct);
            if (cohortRows.Any(x => x.Flow.CurriculumId != curriculum.Id))
                throw new AcademicValidationException("Các môn chưa cùng trỏ tới chương trình học được chia sẻ.");
            var lessonIds = cohortRows.SelectMany(x => x.Lessons).Select(x => x.Id).ToArray();
            var lessons = await db.LessonContents.Where(x => lessonIds.Contains(x.CurriculumUnitId)).ToListAsync(ct);
            if (curriculum.Status != "DRAFT" || lessons.Count != lessonIds.Length || lessons.Any(x => x.ApprovalStatus != "DRAFT") || !NonEmpty(rule.SourceReference, 1000))
                throw new AcademicValidationException("Cần đủ bài nháp và nguồn quy chế trước khi xuất bản.");
            foreach (var (member, memberLessons) in cohortRows)
            {
                foreach (var source in memberLessons.GroupBy(r => r.SourceId))
                {
                    var m = await staging.GetAsync(source.Key, ct);
                    if (m == null || m.FlowId != member.Id || m.UploadedBy != member.OwnerId || m.Status != "INDEXED" ||
                        source.Any(row => !lessons.Any(l => l.SourceMaterialId == source.Key && l.CurriculumUnitId == row.Id && l.Title == row.Title)))
                        throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
                    await BlueprintBook.VerifyFile(staging, m, source.First().Hash, ct);
                }
            }
            foreach (var lesson in lessons)
            {
                lesson.ApprovalStatus = "APPROVED"; lesson.ApprovedAt = now; lesson.ApprovedBy = actor;
            }
            curriculum.Status = rule.Status = "PUBLISHED"; curriculum.PublishedAt = rule.PublishedAt = now; curriculum.PublishedBy = rule.PublishedBy = actor;
            await db.SaveChangesAsync(ct);
            foreach (var member in cohort)
                await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET PublishedAt={now} WHERE Id={member.Id} AND PublishedAt IS NULL", ct);
            await tx.CommitAsync(ct);
            return true;
        }
        if (maxScore <= 0 || maxScore > 1000)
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
        if (await db.ExamComponents.AnyAsync(c => c.ExamTrackId == track.Id && c.SubjectId == subject.Id, ct))
            throw new AcademicValidationException("Môn này đã có thành phần trong kỳ thi.");
        var skillIds = new Dictionary<Guid, Guid[]>();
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
            var rowSkillIds = new List<Guid>();
            foreach (var proposal in BlueprintBook.SkillsForLesson(row))
            {
                var skill = await learning.Skills.SingleOrDefaultAsync(s => s.TopicId == topic.Id && s.Name == proposal.Name.Trim() && s.GradeLevel == current.Grade, ct);
                if (skill == null)
                {
                    skill = new Skill
                    {
                        Id = Guid.NewGuid(),
                        TopicId = topic.Id,
                        Code = Code(),
                        Name = proposal.Name.Trim(),
                        LearningObjective = string.Join("\n", proposal.Objectives.Select(objective => objective.Trim())),
                        GradeLevel = current.Grade,
                        DifficultyTier = 1,
                        IsActive = true,
                        CreatedAt = now
                    };
                    learning.Skills.Add(skill);
                }
                if (!skill.IsActive) throw new AcademicValidationException("Một kỹ năng trong bản thiết kế đã ngừng hoạt động.");
                rowSkillIds.Add(skill.Id);
            }
            skillIds.Add(row.Id, rowSkillIds.ToArray());
            await learning.SaveChangesAsync(ct);
        }
        var edges = (await learning.SkillPrerequisites.Select(e => new { e.SkillId, e.PrerequisiteSkillId }).ToListAsync(ct)).Select(e => (e.SkillId, e.PrerequisiteSkillId)).ToList();
        foreach (var r in rows)
            foreach (var p in r.Requires)
            {
                var edge = (skillIds[r.Id][0], skillIds[p][0]);
                if (edges.Contains(edge)) continue;
                if (SkillGraph.WouldCreateCycle(edge.Item1, edge.Item2, edges)) throw new AcademicValidationException("Tiên quyết xung đột với đồ thị hiện tại.");
                learning.SkillPrerequisites.Add(new SkillPrerequisite { Id = Guid.NewGuid(), SkillId = edge.Item1, PrerequisiteSkillId = edge.Item2, MinMasteryThreshold = 0.7m, CreatedAt = now });
                edges.Add(edge);
            }
        await learning.SaveChangesAsync(ct);
        if (await db.CurriculumVersions.AnyAsync(x => x.Id == curriculumId, ct))
        {
            var shared = await db.CurriculumVersions.SingleAsync(x => x.Id == curriculumId, ct);
            if (shared.Status != "DRAFT") throw new AcademicValidationException("Chương trình dùng chung đã được xuất bản.");
        }
        else
            db.CurriculumVersions.Add(new CurriculumVersion { Id = curriculumId, Name = track.Name, Code = rule.Code, VersionNo = 1, Status = "DRAFT", CreatedBy = actor, CreatedAt = now });
        var componentOrder = (await db.ExamComponents.Where(c => c.ExamTrackId == track.Id).MaxAsync(c => (int?)c.DisplayOrder, ct) ?? 0) + 1;
        var component = new ExamComponent { Id = Guid.NewGuid(), ExamTrackId = track.Id, SubjectId = subject.Id, Code = Code(), Name = subject.Name, Weight = 1, MaxScore = maxScore, IsActive = true, DisplayOrder = componentOrder };
        db.ExamComponents.Add(component);
        await db.SaveChangesAsync(ct);
        track.CurriculumVersionId = curriculumId;
        var order = await db.CurriculumUnits.Where(u => u.CurriculumVersionId == curriculumId).MaxAsync(u => (int?)u.SortOrder, ct) ?? 0;
        foreach (var skillId in skillIds.Values.SelectMany(x => x).Distinct())
            db.ExamComponentSkills.Add(new ExamComponentSkill { Id = Guid.NewGuid(), ExamComponentId = component.Id, SkillId = skillId, PriorityWeight = 1, IsRequired = true });
        foreach (var chapter in rows.GroupBy(r => r.Chapter))
        {
            var parent = Guid.NewGuid();
            db.CurriculumUnits.Add(new CurriculumUnit { Id = parent, CurriculumVersionId = curriculumId, Title = chapter.Key, UnitType = "CHAPTER", SortOrder = ++order, IsActive = true });
            foreach (var row in chapter)
            {
                db.CurriculumUnits.Add(new CurriculumUnit { Id = row.Id, CurriculumVersionId = curriculumId, ParentUnitId = parent, Title = row.Title, SkillId = skillIds[row.Id][0], UnitType = "LESSON", SortOrder = ++order, IsActive = true });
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
                    domain = row.Domain,
                    topic = row.Topic,
                    skillProposals = BlueprintBook.SkillsForLesson(row).Select((proposal, index) => new
                    {
                        id = skillIds[row.Id][index],
                        name = proposal.Name,
                        objectives = proposal.Objectives
                    }),
                    citations = new[] { new { value = row.Citation, status = "UNVERIFIED" } },
                    provenance = new { deepTutorBookId = row.Book, pageId = row.Page, sourceId = row.SourceId, sha256 = row.Hash }
                })
            });
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET CurriculumId={curriculumId},ApprovedAt={now} WHERE Id={current.Id}", ct);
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
