using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using Microsoft.EntityFrameworkCore.Storage;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;

namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintApply
{
    private static string Code() => $"BP-{Guid.NewGuid():N}";

    public static async Task<bool> Commit(ExamReadinessDbContext db, SourceStagingService staging, FlowRow flow, int revision,
        bool publish, decimal maxScore, CancellationToken ct, IInteractiveApprovalHook? interactiveHook = null)
    {
        using var validationGate = BlueprintFlow.AcquireAcademicValidationGates([flow.Id], ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var current = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WITH (UPDLOCK) WHERE Id={flow.Id} AND OwnerId={flow.OwnerId}").SingleOrDefaultAsync(ct)
            ?? throw new AcademicValidationException("Không tìm thấy hồ sơ hoặc không có quyền thực hiện.");
        if (current.Revision != revision || revision < 1) throw new AcademicValidationException("Cần xem lại phiên bản mới nhất.");
        if (publish && current.ApprovedAt == null) throw new AcademicValidationException("Phải duyệt trước khi xuất bản.");
        if (current.PublishedAt != null || (!publish && current.ApprovedAt != null)) return false;
        var currentHistory = BlueprintHistory.Read(current.History, current.Revision);
        if (currentHistory.Length < current.Revision || currentHistory[current.Revision - 1]?.Lessons is null)
            throw new AcademicValidationException("Thiếu lịch sử bản thiết kế.");
        var rows = currentHistory[current.Revision - 1].Lessons;
        BlueprintBook.Validate(rows);
        BlueprintPublicationPolicy.RequireCoverage(rows);
        var ownershipCheck = QuestionOwnershipValidator.ValidateLessons(rows);
        if (!ownershipCheck.IsValid)
            throw new AcademicValidationException("Lỗi quyền sở hữu/trùng lặp câu hỏi: " +
                string.Join("; ", ownershipCheck.Issues.Take(3).Select(i => $"{i.Code}@{i.Pointer}")));
        var track = await db.ExamTracks.SingleAsync(x => x.Id == current.TrackId, ct);
        var rule = await db.AdmissionRuleSets.SingleAsync(x => x.Id == track.RuleSetId, ct);
        var school = await db.Schools.SingleAsync(x => x.Id == current.SchoolId, ct);
        var componentId = current.ExamComponentId
            ?? throw new AcademicValidationException("Hồ sơ chưa gắn exam component canonical của Main Flow 1A.");
        var curriculumId = current.CurriculumId
            ?? throw new AcademicValidationException("Hồ sơ chưa gắn curriculum canonical của Main Flow 1A.");
        var component = await db.ExamComponents.SingleOrDefaultAsync(x => x.Id == componentId && x.IsActive, ct)
            ?? throw new AcademicValidationException("Exam component đã bị xóa hoặc ngừng hoạt động.");
        if (!await db.ExamTrackComponents.AnyAsync(x =>
                x.ExamTrackId == track.Id && x.ExamComponentId == component.Id && x.IsActive, ct))
            throw new AcademicValidationException("Exam component không còn được gắn vào track đã chọn.");
        var curriculum = await db.CurriculumVersions.SingleOrDefaultAsync(x => x.Id == curriculumId, ct)
            ?? throw new AcademicValidationException("Curriculum canonical của component không tồn tại.");
        if (!await db.ExamComponentCurricula.AnyAsync(x =>
                x.ExamComponentId == component.Id && x.CurriculumVersionId == curriculum.Id && x.IsActive, ct))
            throw new AcademicValidationException("Curriculum không còn được gắn vào exam component.");
        var approvalRuleSource = new BlueprintRuleSourceEvidence(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear,
            rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence,
            rule.BlueprintSourceDecision, rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt,
            rule.BlueprintSourceReviewNote);
        var jobs = await staging.ListJobsAsync(ct, requireComplete: true);
        var reviewRows = BlueprintFlow.IncludePendingValidationDiagnostics(rows, jobs, current.Id,
            current.OwnerId, current.Revision, current.History);
        BlueprintReviewPolicy.RequireReady(reviewRows, approvalRuleSource, school.Name, school.ProvinceCode,
            current.AcademicYear, publish, staging.ProvenanceV2);
        if (rule.Status is not ("DRAFT" or "PUBLISHED") || rule.AcademicYear != current.AcademicYear || !track.IsActive ||
            curriculum.Status != "DRAFT" || !school.IsActive ||
            !await db.SchoolExamOfferings.AnyAsync(o => o.SchoolId == current.SchoolId && o.ExamTrackId == track.Id && o.IsActive, ct))
            throw new AcademicValidationException("Cấu hình trường, kỳ thi hoặc quy chế đã thay đổi.");
        var now = DateTime.UtcNow;
        var actor = current.OwnerId;
        if (publish)
        {
            var ruleSource = new BlueprintRuleSourceEvidence(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear,
                rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence,
                rule.BlueprintSourceDecision, rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt,
                rule.BlueprintSourceReviewNote);
            var cohort = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WITH (UPDLOCK) WHERE SchoolId={current.SchoolId} AND TrackId={current.TrackId} AND AcademicYear={current.AcademicYear}").ToListAsync(ct);
            using var cohortGates = BlueprintFlow.AcquireAcademicValidationGates(
                cohort.Where(member => member.Id != current.Id).Select(member => member.Id), ct);
            var cohortJobs = await staging.ListJobsAsync(ct, requireComplete: true);
            var trackLinks = await db.ExamTrackComponents.AsNoTracking()
                .Where(x => x.ExamTrackId == track.Id && x.IsActive)
                .Select(x => new { x.ExamComponentId, x.IsRequired })
                .ToListAsync(ct);
            var requiredComponentIds = trackLinks.Where(x => x.IsRequired).Select(x => x.ExamComponentId).ToHashSet();
            var flowCurriculumIds = cohort.Select(x => x.CurriculumId).Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToArray();
            var flowCurriculumStatusById = flowCurriculumIds.Length == 0
                ? new Dictionary<Guid, string>()
                : await db.CurriculumVersions.AsNoTracking()
                    .Where(x => flowCurriculumIds.Contains(x.Id))
                    .Select(x => new { x.Id, x.Status })
                    .ToDictionaryAsync(x => x.Id, x => x.Status, ct);
            var draftSatisfiedComponentIds = new HashSet<Guid>();
            var publishedEligibleByComponent = new Dictionary<Guid, Guid?>();
            foreach (var requiredComponentId in requiredComponentIds)
            {
                var hasApprovedDraft = cohort.Any(member =>
                    member.ExamComponentId == requiredComponentId &&
                    member.CurriculumId is Guid memberCurriculumId &&
                    flowCurriculumStatusById.TryGetValue(memberCurriculumId, out var memberStatus) && memberStatus == "DRAFT" &&
                    member.ApprovedAt is not null && member.Revision >= 1);
                if (hasApprovedDraft)
                {
                    draftSatisfiedComponentIds.Add(requiredComponentId);
                    continue;
                }
                var eligiblePublishedId = await ResolvePublishedReusableCurriculumAsync(db, requiredComponentId, ct);
                publishedEligibleByComponent[requiredComponentId] = eligiblePublishedId;
                if (eligiblePublishedId is null)
                    throw new AcademicValidationException(
                        $"Component bắt buộc {requiredComponentId} chưa có curriculum đã xuất bản đủ điều kiện hoặc hồ sơ biên soạn đã duyệt cho curriculum nháp.");
            }
            var cohortRows = new List<(FlowRow Flow, BlueprintLesson[] Lessons)>();
            var publishedFlowsToMark = new List<FlowRow>();
            foreach (var member in cohort)
            {
                if (member.ExamComponentId is not Guid memberComponentId ||
                    member.CurriculumId is not Guid memberCurriculumId ||
                    !await db.ExamTrackComponents.AnyAsync(x =>
                        x.ExamTrackId == member.TrackId &&
                        x.ExamComponentId == memberComponentId &&
                        x.IsActive, ct) ||
                    !await db.ExamComponentCurricula.AnyAsync(x =>
                        x.ExamComponentId == memberComponentId &&
                        x.CurriculumVersionId == memberCurriculumId &&
                        x.IsActive, ct))
                    throw new AcademicValidationException("Một hồ sơ trong kỳ thi thiếu liên kết component–curriculum canonical.");
                var isRequired = requiredComponentIds.Contains(memberComponentId);
                var isCurrent = member.Id == current.Id;
                var memberCurriculumStatus = flowCurriculumStatusById.TryGetValue(memberCurriculumId, out var status) ? status : null;
                if (memberCurriculumStatus == "PUBLISHED")
                {
                    if (!publishedEligibleByComponent.TryGetValue(memberComponentId, out var eligiblePublishedId))
                    {
                        eligiblePublishedId = await ResolvePublishedReusableCurriculumAsync(db, memberComponentId, ct);
                        publishedEligibleByComponent[memberComponentId] = eligiblePublishedId;
                    }
                    if (eligiblePublishedId == memberCurriculumId && member.ApprovedAt is not null && member.Revision >= 1)
                    {
                        var publishedHistory = BlueprintHistory.Read(member.History, member.Revision);
                        if (publishedHistory.Length < member.Revision || publishedHistory[member.Revision - 1]?.Lessons is null ||
                            publishedHistory[member.Revision - 1].Lessons.Length == 0)
                            throw new AcademicValidationException("Thiếu lịch sử bản thiết kế của một môn trong kỳ thi.");
                        var publishedLessons = publishedHistory[member.Revision - 1].Lessons;
                        BlueprintBook.Validate(publishedLessons);
                        await ValidatePublishedFlowLessonsAsync(db, memberCurriculumId, publishedLessons, ct);
                        publishedFlowsToMark.Add(member);
                    }
                    else if (isCurrent || (isRequired && !draftSatisfiedComponentIds.Contains(memberComponentId)))
                    {
                        throw new AcademicValidationException(
                            "Curriculum đã xuất bản của component không đủ điều kiện tái sử dụng; hãy dùng curriculum chính đã xuất bản hoặc hoàn tất biên soạn curriculum nháp.");
                    }
                    continue;
                }
                if (memberCurriculumStatus != "DRAFT")
                    throw new AcademicValidationException("Một hồ sơ trong kỳ thi thiếu liên kết component–curriculum canonical.");
                if (!isRequired && !isCurrent && (member.Revision < 1 || member.ApprovedAt is null))
                    continue;
                if (member.Revision < 1) throw new AcademicValidationException("Mọi môn của kỳ thi phải có bản thiết kế trước khi xuất bản.");
                var history = BlueprintHistory.Read(member.History, member.Revision);
                if (history.Length < member.Revision || history[member.Revision - 1]?.Lessons is null)
                    throw new AcademicValidationException("Thiếu lịch sử bản thiết kế của một môn trong kỳ thi.");
                var memberLessons = history[member.Revision - 1].Lessons;
                BlueprintBook.Validate(memberLessons);
                BlueprintPublicationPolicy.RequireCoverage(memberLessons);
                var memberOwnership = QuestionOwnershipValidator.ValidateLessons(memberLessons);
                if (!memberOwnership.IsValid)
                    throw new AcademicValidationException("Lỗi quyền sở hữu/trùng lặp câu hỏi: " +
                        string.Join("; ", memberOwnership.Issues.Take(3).Select(i => $"{i.Code}@{i.Pointer}")));
                var memberReviewRows = BlueprintFlow.IncludePendingValidationDiagnostics(memberLessons, cohortJobs, member.Id,
                    member.OwnerId, member.Revision, member.History);
                BlueprintReviewPolicy.RequireReady(memberReviewRows, ruleSource, school.Name, school.ProvinceCode,
                    current.AcademicYear, publish: true, staging.ProvenanceV2);
                cohortRows.Add((member, memberLessons));
            }

            if (cohortRows.Count > 0)
            {
            var citationsByLessonId = ValidateCohortCitations(
                ruleSource,
                school.Name,
                school.ProvinceCode,
                current.AcademicYear,
                cohortRows,
                cohortRows.Count,
                cohortRows.Count(x => x.Flow.ApprovedAt != null));

            var curriculumIdByLessonId = new Dictionary<Guid, Guid>();
            foreach (var (member, memberLessons) in cohortRows)
            {
                foreach (var memberLesson in memberLessons)
                {
                    if (!curriculumIdByLessonId.TryAdd(memberLesson.Id, member.CurriculumId!.Value))
                        throw new AcademicValidationException("Mã bài học bị trùng giữa các môn trong kỳ thi.");
                }
            }
            var cohortCurriculumIds = cohortRows.Select(x => x.Flow.CurriculumId!.Value).Distinct().ToArray();
            var cohortCurricula = await db.CurriculumVersions
                .Where(x => cohortCurriculumIds.Contains(x.Id))
                .ToListAsync(ct);
            if (cohortCurricula.Count != cohortCurriculumIds.Length || cohortCurricula.Any(x => x.Status != "DRAFT"))
                throw new AcademicValidationException("Chương trình của các môn trong kỳ thi phải ở trạng thái DRAFT trước khi xuất bản.");
            var lessonIds = citationsByLessonId.Keys.ToArray();
            var unitRows = await db.CurriculumUnits.AsNoTracking()
                .Where(u => cohortCurriculumIds.Contains(u.CurriculumVersionId) && u.UnitType == "LESSON" && u.IsActive && lessonIds.Contains(u.Id))
                .Select(u => new { u.Id, u.CurriculumVersionId })
                .ToListAsync(ct);
            if (unitRows.Count != lessonIds.Length || unitRows.Any(u => curriculumIdByLessonId[u.Id] != u.CurriculumVersionId))
                throw new AcademicValidationException("Bài học không thuộc chương trình của component tương ứng trong kỳ thi.");
            var lessons = await db.LessonContents.Where(x => lessonIds.Contains(x.CurriculumUnitId)).ToListAsync(ct);
            if (lessons.Count != lessonIds.Length ||
                lessons.Any(x => x.ApprovalStatus != "DRAFT") || !NonEmpty(rule.SourceReference, 1000))
                throw new AcademicValidationException("Cần đủ bài nháp và nguồn quy chế trước khi xuất bản.");
            var lessonsByUnitId = IndexLessonsByUnitId(lessons);

            var lessonUpdates = new List<(LessonContent Lesson, string ContentJson)>(lessons.Count);
            foreach (var (member, memberLessons) in cohortRows)
            {
                foreach (var source in memberLessons.GroupBy(r => r.SourceId))
                {
                    var m = await staging.GetAsync(source.Key, ct);
                    if (m == null || m.FlowId != member.Id || m.UploadedBy != member.OwnerId || m.Status != "INDEXED" ||
                        source.Any(row => row.Hash != m.Sha256 || row.File != m.OriginalFileName || row.Kb != null && row.Kb != m.KnowledgeBaseName))
                        throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
                    await BlueprintBook.VerifyFile(staging, m, m.Sha256, ct);
                    foreach (var row in source)
                    {
                        if (!lessonsByUnitId.TryGetValue(row.Id, out var lessonContent))
                            throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
                        var syncedJson = SynchronizeLessonCitations(lessonContent, row, citationsByLessonId[row.Id]);
                        lessonUpdates.Add((lessonContent, syncedJson));
                    }
                }
            }

            foreach (var (lesson, contentJson) in lessonUpdates)
            {
                lesson.ContentJson = contentJson;
                lesson.ApprovalStatus = "APPROVED";
                lesson.ApprovedAt = now;
                lesson.ApprovedBy = actor;
            }
            foreach (var cohortCurriculum in cohortCurricula)
            {
                cohortCurriculum.Status = "PUBLISHED";
                cohortCurriculum.PublishedAt = now;
                cohortCurriculum.PublishedBy = actor;
            }
            await db.SaveChangesAsync(ct);
            }
            if (rule.Status == "DRAFT")
            {
                rule.Status = "PUBLISHED";
                rule.PublishedAt = now;
                rule.PublishedBy = actor;
            }
            await db.SaveChangesAsync(ct);
            foreach (var member in cohortRows.Select(x => x.Flow).Concat(publishedFlowsToMark))
            {
                var updated = await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET PublishedAt={now} WHERE Id={member.Id} AND PublishedAt IS NULL", ct);
                if (updated != 1) throw new AcademicValidationException("Trạng thái hồ sơ đã thay đổi trong lúc xuất bản.");
            }
            await tx.CommitAsync(ct);
            return true;
        }
        if (maxScore <= 0 || maxScore > 1000)
            throw new AcademicValidationException("Kiểm tra thang điểm và các thành phần kỳ thi.");
        var sources = new List<StagedSourceManifest>();
        foreach (var group in rows.GroupBy(r => r.SourceId))
        {
            var m = await BlueprintBook.Source(staging, group.Key, actor, ct);
            if (m.FlowId != flow.Id || group.Any(x => x.Hash != m.Sha256 || x.File != m.OriginalFileName || x.Kb != null && x.Kb != m.KnowledgeBaseName) ||
                await db.LearningMaterials.AnyAsync(x => x.StorageUri == $"local-staging://{m.Id:N}/{m.StoredFileName}", ct))
                throw new AcademicValidationException("Nguồn đã thay đổi hoặc đã được liên kết.");
            sources.Add(m);
        }
        await using var learning = new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(db.Database.GetDbConnection()).Options);
        await learning.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
        var subject = await learning.Subjects.SingleOrDefaultAsync(x => x.Name == current.Subject, ct);
        if (subject == null || !subject.IsActive || component.SubjectId != subject.Id)
            throw new AcademicValidationException("Môn học của hồ sơ không khớp component canonical đã chọn.");
        var skillIds = new Dictionary<Guid, Guid[]>();
        var approvedSkillMeta = new Dictionary<Guid, CanonicalSkillRef[]>();
        var approvedDomainTopic = new Dictionary<Guid, (Guid DomainId, string DomainName, Guid TopicId, string TopicName)>();
        foreach (var row in rows)
        {
            var domainCandidates = await learning.KnowledgeDomains
                .Where(d => d.SubjectId == subject.Id && d.Name == row.Domain.Trim()).Take(2).ToListAsync(ct);
            var domain = TaxonomyResolver.ResolveDomain(subject.Id, row.Domain, domainCandidates);
            var topicCandidates = await learning.KnowledgeTopics
                .Where(t => t.DomainId == domain.Id && t.Name == row.Topic.Trim()).Take(2).ToListAsync(ct);
            var topic = TaxonomyResolver.ResolveTopic(domain.Id, row.Topic, topicCandidates);
            var rowSkillIds = new List<Guid>();
            var rowSkillRefs = new List<CanonicalSkillRef>();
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
                        LearningObjective = null,
                        GradeLevel = current.Grade,
                        DifficultyTier = 1,
                        IsActive = true,
                        CreatedAt = now
                    };
                    learning.Skills.Add(skill);
                }
                if (!skill.IsActive) throw new AcademicValidationException("Một kỹ năng trong bản thiết kế đã ngừng hoạt động.");
                rowSkillIds.Add(skill.Id);
                rowSkillRefs.Add(new CanonicalSkillRef(skill.Id, skill.Code, skill.Name, skill.LearningObjective));
            }
            skillIds.Add(row.Id, rowSkillIds.ToArray());
            approvedSkillMeta.Add(row.Id, rowSkillRefs.ToArray());
            approvedDomainTopic.Add(row.Id, (domain.Id, domain.Name, topic.Id, topic.Name));
            await learning.SaveChangesAsync(ct);
        }
        var edges = (await learning.SkillPrerequisites.Select(e => new { e.SkillId, e.PrerequisiteSkillId }).ToListAsync(ct)).Select(e => (e.SkillId, e.PrerequisiteSkillId)).ToList();
        foreach (var edge in BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges(rows, skillIds, edges, staging.RelationSemantics))
            learning.SkillPrerequisites.Add(new SkillPrerequisite
            {
                Id = Guid.NewGuid(), SkillId = edge.SkillId, PrerequisiteSkillId = edge.PrerequisiteSkillId,
                MinMasteryThreshold = 0.7m, CreatedAt = now
            });
        await learning.SaveChangesAsync(ct);
        if (curriculum.Status != "DRAFT")
            throw new AcademicValidationException("Chương trình dùng chung đã được xuất bản.");
        var rowIds = rows.Select(r => r.Id).ToArray();
        var existingUnits = await db.CurriculumUnits.Where(u => rowIds.Contains(u.Id)).ToListAsync(ct);
        if (existingUnits.Any(u => u.CurriculumVersionId != curriculumId || u.UnitType != "LESSON" || !u.IsActive))
            throw new AcademicValidationException("Bài học đã thuộc về chương trình khác hoặc không còn hợp lệ; không thể tái sử dụng.");
        var existingUnitById = existingUnits.ToDictionary(u => u.Id);
        var existingUnitIds = existingUnitById.Keys.ToHashSet();
        var existingLessonByUnitId = new Dictionary<Guid, LessonContent>();
        foreach (var existingLesson in await db.LessonContents.Where(l => existingUnitIds.Contains(l.CurriculumUnitId)).ToListAsync(ct))
        {
            if (!existingLessonByUnitId.TryAdd(existingLesson.CurriculumUnitId, existingLesson))
                throw new AcademicValidationException("Chương trình đã có nhiều nội dung cho cùng một bài học.");
        }
        var reusableLessonIds = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (!existingLessonByUnitId.TryGetValue(row.Id, out var existingLesson)) continue;
            if (existingUnitById[row.Id].Title != row.Title || existingLesson.Title != row.Title)
                throw new AcademicValidationException("Bài học đã tồn tại trong chương trình với nội dung khác.");
            EnsureReusableLessonMatches(row, existingLesson);
            reusableLessonIds.Add(row.Id);
        }
        var order = await db.CurriculumUnits.Where(u => u.CurriculumVersionId == curriculumId).MaxAsync(u => (int?)u.SortOrder, ct) ?? 0;
        var approvedSkills = skillIds.Values.SelectMany(x => x).Distinct().ToArray();
        var existingComponentSkills = await db.ExamComponentSkills
            .Where(x => x.ExamComponentId == component.Id)
            .Select(x => x.SkillId)
            .ToListAsync(ct);
        foreach (var skillId in approvedSkills.Except(existingComponentSkills))
            db.ExamComponentSkills.Add(new ExamComponentSkill
            {
                Id = Guid.NewGuid(),
                ExamComponentId = component.Id,
                SkillId = skillId,
                PriorityWeight = 1,
                IsRequired = true
            });
        foreach (var chapter in rows.GroupBy(r => r.Chapter))
        {
            var newRows = chapter.Where(r => !reusableLessonIds.Contains(r.Id)).ToArray();
            if (newRows.Length == 0) continue;
            var parent = Guid.NewGuid();
            db.CurriculumUnits.Add(new CurriculumUnit { Id = parent, CurriculumVersionId = curriculumId, Title = chapter.Key, UnitType = "CHAPTER", SortOrder = ++order, IsActive = true });
            foreach (var row in newRows)
            {
                if (!existingUnitIds.Contains(row.Id))
                    db.CurriculumUnits.Add(new CurriculumUnit { Id = row.Id, CurriculumVersionId = curriculumId, ParentUnitId = parent, Title = row.Title, SkillId = skillIds[row.Id][0], UnitType = "LESSON", SortOrder = ++order, IsActive = true });
            }
        }
        await db.SaveChangesAsync(ct);
        foreach (var m in sources)
        {
            var sourceRows = rows.Where(r => r.SourceId == m.Id).ToArray();
            if (sourceRows.Length > 0 && sourceRows.All(r => reusableLessonIds.Contains(r.Id))) continue;
            m.CurriculumUnitId = sourceRows.First().Id;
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
        var createdLessons = new List<(BlueprintLesson Row, LessonContent Lesson)>(rows.Length);
        foreach (var row in rows)
        {
            if (existingLessonByUnitId.TryGetValue(row.Id, out var reusableLesson))
            {
                createdLessons.Add((row, reusableLesson));
                continue;
            }
            var lessonEntity = new LessonContent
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
                    schemaVersion = row.SchemaVersion,
                    blocks = JsonSerializer.SerializeToElement(row.Blocks, LessonQuality.Web),
                    sourceAnchors = row.SourceAnchors,
                    quality = JsonSerializer.SerializeToElement(row.Quality, LessonQuality.Web),
                    coverage = JsonSerializer.SerializeToElement(row.Coverage, LessonQuality.Web),
                    resolution = JsonSerializer.SerializeToElement(row.Resolution, LessonQuality.Web),
                    claimEvidence = BlueprintBook.ClaimsForReview(row).Select(claim => new
                    {
                        blockId = claim.BlockId,
                        claimText = claim.ClaimText,
                        machineResult = claim.MachineResult,
                        claim.AcademicGateStatus,
                        classification = BlueprintReviewPolicy.IsAutoCheckedClaim(claim)
                            ? BlueprintReviewCategories.AutoChecked
                            : BlueprintReviewPolicy.IsHumanResolvedClaim(claim)
                                ? BlueprintReviewCategories.Resolved
                                : BlueprintReviewCategories.NeedsReview,
                        claim.MachineVerificationStatus,
                        claim.HumanReviewStatus,
                        reviewerDecision = claim.ReviewerDecision,
                        sourceId = claim.SourceId,
                        sourceReference = claim.SourceReference,
                        sourcePage = claim.SourcePage,
                        sourceExcerpt = claim.SourceExcerpt,
                        reviewedBy = claim.ReviewedBy,
                        reviewedAt = claim.ReviewedAt,
                        note = claim.Note,
                        origin = claim.Origin,
                        verificationStatus = claim.VerificationStatus,
                        providerName = claim.ProviderName,
                        modelName = claim.ModelName,
                        providerVersion = claim.ProviderVersion,
                        confidence = claim.Confidence,
                        evidencePointers = claim.EvidencePointers,
                        reviewHistory = claim.ReviewHistory
                    }),
                    kb = row.Kb,
                    originalTaxonomy = JsonSerializer.SerializeToElement(row.OriginalTaxonomy, LessonQuality.Web),
                    objective = row.Objective,
                    learningObjectives = BlueprintBook.LearningObjectivesForLesson(row, skillIds[row.Id], revision).Select(objective => new
                    {
                        id = objective.Id,
                        text = objective.Text,
                        skillIds = objective.SkillIds,
                        assessmentCriteria = objective.AssessmentCriteria,
                        lessonId = objective.LessonId,
                        revision = objective.Revision,
                        sourceEvidence = objective.SourceEvidence
                    }),
                    domain = row.Domain,
                    topic = row.Topic,
                    skillProposals = BlueprintBook.SkillsForLesson(row).Select((proposal, index) => new
                    {
                        id = skillIds[row.Id][index],
                        name = proposal.Name,
                        objectives = proposal.Objectives
                    }),
                    citations = BlueprintBook.CitationsForReview(row).Select(c => new
                    {
                        value = c.Text,
                        status = c.Status,
                        classification = BlueprintReviewPolicy.ClassifyCitation(row, c).Category,
                        evidence = string.IsNullOrWhiteSpace(c.Evidence) ? null : c.Evidence.Trim(),
                        reviewedBy = c.ReviewedBy,
                        reviewedAt = c.ReviewedAt is { } citationReviewedAt ? NormalizeUtc(citationReviewedAt) : (DateTime?)null,
                        note = c.Note?.Trim()
                    }),
                    provenance = new { deepTutorBookId = row.Book, pageId = row.Page, generationJobId = row.GenerationJobId, sourceId = row.SourceId, sha256 = row.Hash }
                })
            };
            db.LessonContents.Add(lessonEntity);
            createdLessons.Add((row, lessonEntity));
        }
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET CurriculumId={curriculumId},ApprovedAt={now} WHERE Id={current.Id}", ct);
        await tx.CommitAsync(ct);
        // SQL owns the link. A stale manifest must not turn a committed approval into a failed one.
        foreach (var m in sources)
        {
            try { await staging.SaveAsync(m, CancellationToken.None); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* repaired on read */ }
        }
        // Durable post-commit hook: asynchronously enqueue DRAFT interactive generation jobs without ever rolling back approval.
        if (interactiveHook is not null)
        {
            try
            {
                var approvedSnapshots = createdLessons.Select(pair =>
                {
                    var dt = approvedDomainTopic[pair.Row.Id];
                    return new ApprovedLessonSqlRecord(
                        FlowId: current.Id,
                        FlowRevision: current.Revision,
                        FlowApprovedAt: now,
                        FlowPublishedAt: null,
                        AcademicOwnerId: actor,
                        SchoolId: current.SchoolId,
                        ExamTrackId: current.TrackId,
                        CurriculumVersionId: curriculumId,
                        CurriculumUnitId: pair.Lesson.CurriculumUnitId,
                        LessonContentId: pair.Lesson.Id,
                        LessonVersion: pair.Lesson.VersionNo,
                        LessonTitle: pair.Lesson.Title,
                        LessonApprovalStatus: pair.Lesson.ApprovalStatus,
                        ContentJson: pair.Lesson.ContentJson,
                        SubjectId: subject.Id,
                        SubjectCode: subject.Code,
                        SubjectName: subject.Name,
                        Grade: current.Grade,
                        DomainId: dt.DomainId,
                        DomainName: dt.DomainName,
                        TopicId: dt.TopicId,
                        TopicName: dt.TopicName,
                        Skills: approvedSkillMeta[pair.Row.Id]);
                }).ToArray();
                await interactiveHook.OnFlowApprovedAsync(approvedSnapshots, CancellationToken.None);
            }
            catch
            {
                // Interactive Builder enqueue failure never reverses a committed Academic approval.
            }
        }
        return true;
    }

    private static async Task<Guid?> ResolvePublishedReusableCurriculumAsync(ExamReadinessDbContext db, Guid componentId, CancellationToken ct)
    {
        var links = await (from link in db.ExamComponentCurricula.AsNoTracking()
                           join curriculum in db.CurriculumVersions.AsNoTracking() on link.CurriculumVersionId equals curriculum.Id
                           where link.ExamComponentId == componentId && link.IsActive
                           select new { link.CurriculumVersionId, link.IsPrimary, curriculum.Status }).ToListAsync(ct);
        var primary = links.FirstOrDefault(x => x.IsPrimary);
        if (primary is not null)
        {
            return primary.Status == "PUBLISHED" &&
                   await HasApprovedPublishedContentAsync(db, primary.CurriculumVersionId, ct)
                ? primary.CurriculumVersionId
                : null;
        }

        var candidates = new List<Guid>();
        foreach (var link in links.Where(x => x.Status == "PUBLISHED"))
        {
            if (await HasApprovedPublishedContentAsync(db, link.CurriculumVersionId, ct))
                candidates.Add(link.CurriculumVersionId);
        }
        if (candidates.Count > 1)
            throw new AcademicValidationException(
                "Component có nhiều curriculum đã xuất bản đủ điều kiện nhưng chưa có curriculum chính; hãy đặt một curriculum chính trong Main Flow 1A trước khi xuất bản.");
        return SelectSingleEligiblePublishedCurriculum(candidates);
    }

    internal static Guid? SelectSingleEligiblePublishedCurriculum(IReadOnlyCollection<Guid> candidates) =>
        candidates.Count == 1 ? candidates.Single() : (Guid?)null;

    private static async Task<bool> HasApprovedPublishedContentAsync(ExamReadinessDbContext db, Guid curriculumId, CancellationToken ct)
    {
        var unitIds = await db.CurriculumUnits.AsNoTracking()
            .Where(u => u.CurriculumVersionId == curriculumId && u.UnitType == "LESSON" && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);
        if (unitIds.Count == 0) return false;
        var lessons = await db.LessonContents.AsNoTracking()
            .Where(l => unitIds.Contains(l.CurriculumUnitId))
            .Select(l => new { l.CurriculumUnitId, l.ApprovalStatus })
            .ToListAsync(ct);
        return lessons.Count > 0 &&
               lessons.All(l => l.ApprovalStatus == "APPROVED") &&
               unitIds.All(id => lessons.Any(l => l.CurriculumUnitId == id));
    }

    private static async Task ValidatePublishedFlowLessonsAsync(ExamReadinessDbContext db, Guid curriculumId,
        BlueprintLesson[] lessons, CancellationToken ct)
    {
        var lessonIds = lessons.Select(l => l.Id).ToArray();
        var units = await db.CurriculumUnits.AsNoTracking()
            .Where(u => lessonIds.Contains(u.Id))
            .Select(u => new { u.Id, u.CurriculumVersionId })
            .ToListAsync(ct);
        if (units.Count != lessons.Length || units.Any(u => u.CurriculumVersionId != curriculumId))
            throw new AcademicValidationException("Bài học của hồ sơ không thuộc curriculum đã xuất bản được tái sử dụng.");
        var contents = await db.LessonContents.AsNoTracking()
            .Where(l => lessonIds.Contains(l.CurriculumUnitId))
            .ToListAsync(ct);
        if (contents.Count != lessons.Length || contents.Any(l => l.ApprovalStatus != "APPROVED"))
            throw new AcademicValidationException("Bài học của hồ sơ chưa được duyệt trong curriculum đã xuất bản.");
        var contentsByUnitId = contents.ToDictionary(l => l.CurriculumUnitId);
        foreach (var lesson in lessons)
        {
            var content = contentsByUnitId[lesson.Id];
            if (content.Title != lesson.Title || content.SourceMaterialId != lesson.SourceId)
                throw new AcademicValidationException("Bài học của hồ sơ không khớp nội dung đã xuất bản.");
        }
    }

    private static void EnsureReusableLessonMatches(BlueprintLesson row, LessonContent existingLesson)
    {
        static string? Text(JsonNode? node) =>
            node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

        AcademicValidationException Mismatch() =>
            new("Bài học đã tồn tại trong chương trình với nội dung hoặc nguồn khác.");

        if (existingLesson.SourceMaterialId != row.SourceId) throw Mismatch();
        JsonObject root;
        try
        {
            root = JsonNode.Parse(existingLesson.ContentJson ?? "") as JsonObject ?? throw Mismatch();
        }
        catch (AcademicValidationException) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            throw Mismatch();
        }

        if (Text(root["title"]) != row.Title) throw Mismatch();
        var provenance = root["provenance"] as JsonObject;
        var provenanceMatches = provenance is not null &&
                                Text(provenance["deepTutorBookId"]) == row.Book &&
                                Text(provenance["pageId"]) == row.Page &&
                                Text(provenance["sourceId"]) == row.SourceId.ToString() &&
                                Text(provenance["sha256"]) == row.Hash;
        if (row.SchemaVersion > 0)
        {
            if (!provenanceMatches ||
                !JsonNode.DeepEquals(root["schemaVersion"], JsonValue.Create(row.SchemaVersion)) ||
                !JsonNode.DeepEquals(root["body"], JsonValue.Create(row.Body)) ||
                !JsonNode.DeepEquals(root["blocks"], JsonSerializer.SerializeToNode(row.Blocks, LessonQuality.Web)) ||
                !JsonNode.DeepEquals(root["sourceAnchors"], JsonSerializer.SerializeToNode(row.SourceAnchors)))
                throw Mismatch();
        }
        else
        {
            if (provenance is not null && !provenanceMatches) throw Mismatch();
            if (root["body"] is not null && Text(root["body"]) != row.Body) throw Mismatch();
        }
    }

    /// <summary>Validates citation reviews for every lesson across all subjects sharing the exam track.</summary>
    public static IReadOnlyDictionary<Guid, BlueprintCitationEvidence[]> ValidateCohortCitations(
        BlueprintRuleSourceEvidence ruleSource,
        string schoolName,
        string? provinceCode,
        short academicYear,
        IReadOnlyCollection<(FlowRow Flow, BlueprintLesson[] Lessons)> cohortRows,
        int flowCount,
        int approvedFlowCount)
    {
        var citationsByLessonId = new Dictionary<Guid, BlueprintCitationEvidence[]>();
        foreach (var (_, memberLessons) in cohortRows)
        {
            foreach (var row in memberLessons)
            {
                var lessonCitations = ExtractRequiredLessonCitations(row);
                if (!citationsByLessonId.TryAdd(row.Id, lessonCitations))
                    throw new AcademicValidationException("Mã bài học bị trùng giữa các môn trong kỳ thi.");
                if (lessonCitations.Select(c => c.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != lessonCitations.Length)
                    throw new AcademicValidationException("Trích dẫn trong cùng một bài học bị trùng lặp.");
                foreach (var citation in lessonCitations)
                {
                    var (category, _) = BlueprintReviewPolicy.ClassifyCitation(row, citation);
                    // Human VERIFIED records are still fully validated; automatic
                    // checks and non-source markers never fabricate one.
                    if (category == BlueprintReviewCategories.Resolved)
                        BlueprintPublicationPolicy.ValidateCitation(citation);
                    else if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                        throw new AcademicValidationException("Trích dẫn chưa được xác minh hoặc đối chiếu tự động đủ căn cứ trước khi xuất bản.");
                    else if (category == BlueprintReviewCategories.Accepted)
                        throw new AcademicValidationException("Trích dẫn ACCEPTED_UNRESOLVED còn chưa xác minh và không đủ điều kiện xuất bản.");
                }
                var report = LessonQuality.Review(row);
                var issuesByBlock = report.Issues
                    .GroupBy(i => i.BlockId, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => (IReadOnlyCollection<QualityIssue>)g.ToArray(), StringComparer.Ordinal);
                foreach (var claim in BlueprintBook.ClaimsForReview(row))
                {
                    var (category, _) = BlueprintReviewPolicy.ClassifyClaim(claim,
                        issuesByBlock.TryGetValue(claim.BlockId, out var found) ? found : null);
                    if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                        throw new AcademicValidationException("Còn claim chưa được xác minh độc lập, không có ngoại lệ được ghi nhận, hoặc đang bị chặn.");
                }
            }
        }

        if (flowCount < 1 || approvedFlowCount != flowCount)
            throw new AcademicValidationException("Cần duyệt đầy đủ các môn của kỳ thi trước khi xuất bản.");
        var allLessons = cohortRows.SelectMany(x => x.Lessons).ToArray();
        if (BlueprintReviewPolicy.RegulationApplicable(ruleSource.Reference, allLessons))
            BlueprintPublicationPolicy.ValidateRuleSource(ruleSource, schoolName, provinceCode, academicYear);
        return citationsByLessonId;
    }

    /// <summary>Verifies lesson identity/provenance and synchronizes individually reviewed citations into ContentJson.</summary>
    public static string SynchronizeLessonCitations(
        LessonContent lessonContent,
        BlueprintLesson lesson,
        IReadOnlyCollection<BlueprintCitationEvidence>? reviewedCitations = null)
    {
        if (lessonContent.CurriculumUnitId != lesson.Id ||
            lessonContent.SourceMaterialId != lesson.SourceId ||
            lessonContent.Title != lesson.Title ||
            lessonContent.ApprovalStatus != "DRAFT")
            throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");

        var citations = (reviewedCitations ?? ExtractRequiredLessonCitations(lesson)).ToArray();
        if (citations.Length == 0 || citations.Any(c => c is null))
            throw new AcademicValidationException("Bản thiết kế chưa có trích dẫn để rà soát.");
        if (citations.Select(c => c.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != citations.Length)
            throw new AcademicValidationException("Trích dẫn trong cùng một bài học bị trùng lặp.");
        foreach (var citation in citations)
        {
            var (category, _) = BlueprintReviewPolicy.ClassifyCitation(lesson, citation);
            if (category == BlueprintReviewCategories.Resolved)
                BlueprintPublicationPolicy.ValidateCitation(citation);
            else if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                throw new AcademicValidationException("Trích dẫn chưa được xác minh hoặc đối chiếu tự động đủ căn cứ.");
        }
        var claimEvidence = BlueprintBook.ClaimsForReview(lesson);
        var syncReport = LessonQuality.Review(lesson);
        var syncIssuesByBlock = syncReport.Issues
            .GroupBy(i => i.BlockId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => (IReadOnlyCollection<QualityIssue>)g.ToArray(), StringComparer.Ordinal);
        foreach (var claim in claimEvidence)
        {
            var (category, _) = BlueprintReviewPolicy.ClassifyClaim(claim,
                syncIssuesByBlock.TryGetValue(claim.BlockId, out var found) ? found : null);
            if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                throw new AcademicValidationException("Còn claim chưa được xác minh độc lập, không có ngoại lệ được ghi nhận, hoặc đang bị chặn.");
            // Legacy human-reviewed claims keep their full publication validation.
            if (category == BlueprintReviewCategories.Resolved)
                BlueprintPublicationPolicy.ValidateClaimForPublication(claim);
        }

        if (string.IsNullOrWhiteSpace(lessonContent.ContentJson))
            throw new AcademicValidationException("Nội dung bài học không hợp lệ để đồng bộ trích dẫn.");

        JsonObject root;
        try
        {
            root = JsonNode.Parse(lessonContent.ContentJson) as JsonObject
                ?? throw new AcademicValidationException("Nội dung bài học không hợp lệ để đồng bộ trích dẫn.");
        }
        catch (JsonException)
        {
            throw new AcademicValidationException("Nội dung bài học không hợp lệ để đồng bộ trích dẫn.");
        }

        if (lesson.SchemaVersion > 0 && (root["provenance"] == null ||
            !JsonNode.DeepEquals(root["schemaVersion"], JsonValue.Create(lesson.SchemaVersion)) ||
            !JsonNode.DeepEquals(root["kb"], JsonValue.Create(lesson.Kb)) ||
            !JsonNode.DeepEquals(root["resolution"], JsonSerializer.SerializeToNode(lesson.Resolution, LessonQuality.Web)) ||
            !JsonNode.DeepEquals(root["body"], JsonValue.Create(lesson.Body)) ||
            !JsonNode.DeepEquals(root["blocks"], JsonSerializer.SerializeToNode(lesson.Blocks, LessonQuality.Web)) ||
            !JsonNode.DeepEquals(root["sourceAnchors"], JsonSerializer.SerializeToNode(lesson.SourceAnchors))))
            throw new AcademicValidationException("Nội dung khối không khớp bản đã duyệt.");

        if (root.TryGetPropertyValue("title", out var titleNode) && titleNode is not null &&
            (titleNode.GetValueKind() != JsonValueKind.String || titleNode.GetValue<string>() != lesson.Title))
            throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");

        if (root.TryGetPropertyValue("provenance", out var provenanceNode) && provenanceNode is not null)
            ValidateProvenance(provenanceNode, lesson);

        root["citations"] = JsonSerializer.SerializeToNode(citations.Select(citation => new
        {
            value = citation.Text.Trim(),
            status = citation.Status,
            classification = BlueprintReviewPolicy.ClassifyCitation(lesson, citation).Category,
            evidence = string.IsNullOrWhiteSpace(citation.Evidence) ? null : citation.Evidence.Trim(),
            reviewedBy = citation.ReviewedBy,
            reviewedAt = citation.ReviewedAt is { } reviewedAt ? NormalizeUtc(reviewedAt) : (DateTime?)null,
            note = citation.Note?.Trim()
        }));
        root["claimEvidence"] = JsonSerializer.SerializeToNode(claimEvidence.Select(claim => new
        {
            blockId = claim.BlockId,
            claimText = claim.ClaimText,
            machineResult = claim.MachineResult,
            claim.AcademicGateStatus,
            claim.MachineVerificationStatus,
            claim.HumanReviewStatus,
            reviewerDecision = claim.ReviewerDecision,
            sourceId = claim.SourceId,
            sourceReference = claim.SourceReference?.Trim(),
            sourcePage = claim.SourcePage?.Trim(),
            sourceExcerpt = claim.SourceExcerpt?.Trim(),
            reviewedBy = claim.ReviewedBy,
            reviewedAt = claim.ReviewedAt is { } claimReviewedAt ? NormalizeUtc(claimReviewedAt) : (DateTime?)null,
            note = claim.Note?.Trim(),
            origin = claim.Origin,
            verificationStatus = claim.VerificationStatus,
            providerName = claim.ProviderName,
            modelName = claim.ModelName,
            providerVersion = claim.ProviderVersion,
            confidence = claim.Confidence,
            evidencePointers = claim.EvidencePointers,
            reviewHistory = claim.ReviewHistory
        }));
        return root.ToJsonString();
    }

    private static BlueprintCitationEvidence[] ExtractRequiredLessonCitations(BlueprintLesson row)
    {
        if (row.CitationReviews is not { Length: > 0 } && string.IsNullOrWhiteSpace(row.Citation))
            throw new AcademicValidationException("Bản thiết kế chưa có trích dẫn để rà soát.");

        var citations = BlueprintBook.CitationsForReview(row);
        if (citations.Length == 0 || citations.Any(c => c is null))
            throw new AcademicValidationException("Mỗi trích dẫn cần quyết định của Quản lý học thuật, thời điểm và ghi chú.");
        return citations;
    }

    private static void ValidateLessonCitations(IReadOnlyCollection<BlueprintCitationEvidence> citations)
    {
        if (citations.Count == 0 || citations.Any(c => c is null))
            throw new AcademicValidationException("Bản thiết kế chưa có trích dẫn để rà soát.");
        foreach (var citation in citations)
            BlueprintPublicationPolicy.ValidateCitation(citation);
        if (citations.Select(c => c.Text.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != citations.Count)
            throw new AcademicValidationException("Trích dẫn trong cùng một bài học bị trùng lặp.");
    }

    private static Dictionary<Guid, LessonContent> IndexLessonsByUnitId(IReadOnlyCollection<LessonContent> lessons)
    {
        var byUnitId = new Dictionary<Guid, LessonContent>(lessons.Count);
        foreach (var lesson in lessons)
        {
            if (!byUnitId.TryAdd(lesson.CurriculumUnitId, lesson))
                throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
        }
        return byUnitId;
    }

    private static void ValidateProvenance(JsonNode provenanceNode, BlueprintLesson lesson)
    {
        if (provenanceNode is not JsonObject provenance ||
            !TryGetString(provenance, "deepTutorBookId", out var bookId) || bookId != lesson.Book ||
            (lesson.GenerationJobId is Guid jobId && (!TryGetString(provenance, "generationJobId", out var rawJob)
                || !Guid.TryParse(rawJob, out var persistedJob) || persistedJob != jobId)) ||
            !TryGetString(provenance, "pageId", out var pageId) || pageId != lesson.Page ||
            !TryGetString(provenance, "sourceId", out var sourceIdText) || !Guid.TryParse(sourceIdText, out var sourceId) || sourceId != lesson.SourceId ||
            !TryGetString(provenance, "sha256", out var sha256) || !string.Equals(sha256, lesson.Hash, StringComparison.OrdinalIgnoreCase))
            throw new AcademicValidationException("Liên kết tài liệu hoặc bài học đã thay đổi.");
    }

    private static bool TryGetString(JsonObject obj, string propertyName, out string value)
    {
        if (obj.TryGetPropertyValue(propertyName, out var node) && node is not null && node.GetValueKind() == JsonValueKind.String)
        {
            value = node.GetValue<string>();
            return true;
        }
        value = "";
        return false;
    }

    private static DateTime NormalizeUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
