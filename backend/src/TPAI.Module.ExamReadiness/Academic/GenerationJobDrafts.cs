using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Domain;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record JobFlowContext(
    Guid Id,
    Guid? CurriculumId,
    string Exam,
    string Subject,
    byte Grade,
    int Revision,
    DateTime? ApprovedAt,
    DateTime? PublishedAt)
{
    public string DisplayName => string.IsNullOrWhiteSpace(Exam)
        ? $"{Subject} lớp {Grade}"
        : $"{Exam} · {Subject} lớp {Grade}";
}

public sealed record LessonDraftItem(
    Guid UnitId,
    string UnitTitle,
    string UnitType,
    int SortOrder,
    Guid? SkillId,
    Guid LessonId,
    string LessonTitle,
    string ApprovalStatus,
    Guid? SourceMaterialId,
    string? ContentJson);

/// <summary>
/// Resolves generation-job targets and previewable lesson drafts across both classic AI Studio
/// CurriculumVersion jobs and Blueprint authoring flow jobs (before or after approval).
/// </summary>
public static class GenerationJobDrafts
{
    public static async Task<bool> HasFlowsTableAsync(ExamReadinessDbContext db, CancellationToken ct) =>
        await db.Database.SqlQuery<int>($"SELECT ISNULL(OBJECT_ID(N'dbo.academic_flows',N'U'),0) AS Value")
            .AnyAsync(x => x != 0, ct);

    public sealed record AuthorizedJob(GenerationJobManifest Job, JobFlowContext? Flow, CurriculumVersion? Curriculum);

    // A managed curriculum may have the same GUID as its first flow. Reserve both namespaces
    // before resolving older manifests that have no explicit target kind.
    public static async Task<List<AuthorizedJob>> AccessibleAsync(ExamReadinessDbContext db, Guid actor,
        IEnumerable<GenerationJobManifest> jobs, CancellationToken ct)
    {
        var owned = jobs.Where(j => j.CreatedBy == actor && actor != Guid.Empty).ToArray();
        if (owned.Length == 0) return [];
        var ids = owned.Select(j => j.CurriculumVersionId).Distinct().ToArray();
        Dictionary<Guid, JobFlowContext> flows = [];
        HashSet<Guid> managed = [];
        if (await HasFlowsTableAsync(db, ct))
        {
            flows = await db.Database.SqlQuery<JobFlowContext>(
                $"SELECT f.Id, f.CurriculumId, t.name AS Exam, f.Subject, f.Grade, f.Revision, f.ApprovedAt, f.PublishedAt FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id = f.TrackId WHERE f.OwnerId = {actor}")
                .Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct);
            managed = (await db.Database.SqlQuery<Guid>(
                $"SELECT Id AS Value FROM dbo.academic_flows UNION SELECT CurriculumId AS Value FROM dbo.academic_flows WHERE CurriculumId IS NOT NULL")
                .Where(id => ids.Contains(id)).ToListAsync(ct)).ToHashSet();
        }
        var curricula = await db.CurriculumVersions.AsNoTracking()
            .Where(c => c.CreatedBy == actor && ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        List<AuthorizedJob> result = [];
        foreach (var job in owned)
        {
            var id = job.CurriculumVersionId;
            if (flows.TryGetValue(id, out var flow) && job.Blueprint != false)
                result.Add(new(job, flow, null));
            else if (job.Blueprint != true && !managed.Contains(id) && curricula.TryGetValue(id, out var curriculum)
                && (job.Blueprint == false || !curriculum.Code.StartsWith("BP-", StringComparison.OrdinalIgnoreCase)))
                result.Add(new(job, null, curriculum));
        }
        return result;
    }

    public static async Task<AuthorizedJob?> FindAsync(ExamReadinessDbContext db, SourceStagingService staging,
        Guid actor, Guid id, CancellationToken ct)
    {
        var job = await staging.GetJobAsync(id, ct);
        return job?.Id == id ? (await AccessibleAsync(db, actor, [job], ct)).SingleOrDefault() : null;
    }

    public static BlueprintLesson[] SelectBlueprintLessons(FlowRow flow, GenerationJobManifest job)
    {
        if (string.IsNullOrWhiteSpace(flow.History)) return [];
        BlueprintRevision[] history;
        try
        {
            history = JsonSerializer.Deserialize<BlueprintRevision[]>(flow.History) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
        if (history.Length == 0) return [];

        var activeIndex = flow.Revision >= 1 && flow.Revision <= history.Length
            ? flow.Revision - 1
            : history.Length - 1;
        var activeLessons = history[activeIndex]?.Lessons ?? [];

        if (!string.IsNullOrWhiteSpace(job.ExternalBookId))
        {
            var matchedActive = FilterLessonsForJob(activeLessons, job);
            if (matchedActive.Length > 0) return matchedActive;

            for (var i = history.Length - 1; i >= 0; i--)
            {
                if (i == activeIndex) continue;
                var candidate = FilterLessonsForJob(history[i]?.Lessons ?? [], job);
                if (candidate.Length > 0) return candidate;
            }
        }

        return activeLessons;
    }

    private static BlueprintLesson[] FilterLessonsForJob(BlueprintLesson[] lessons, GenerationJobManifest job)
    {
        if (lessons.Length == 0 || string.IsNullOrWhiteSpace(job.ExternalBookId)) return [];
        var byBook = lessons.Where(l => string.Equals(l.Book, job.ExternalBookId, StringComparison.Ordinal)).ToArray();
        if (byBook.Length == 0 || job.PageIds.Count == 0) return byBook;

        var pageOrder = job.PageIds
            .Select((pageId, idx) => (pageId, idx))
            .GroupBy(x => x.pageId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().idx, StringComparer.Ordinal);
        var byPages = byBook
            .Where(l => pageOrder.ContainsKey(l.Page))
            .OrderBy(l => pageOrder[l.Page])
            .ToArray();
        return byPages.Length > 0 ? byPages : byBook;
    }

    public static LessonDraftItem[] ProjectBlueprintDrafts(
        BlueprintLesson[] lessons,
        FlowRow flow,
        GenerationJobManifest job)
    {
        var approvalStatus = flow.PublishedAt is not null ? "APPROVED" : "DRAFT";
        var knowledgeBases = string.IsNullOrWhiteSpace(job.KnowledgeBaseName)
            ? Array.Empty<string>()
            : new[] { job.KnowledgeBaseName };

        return lessons.Select((lesson, index) =>
        {
            var citations = BlueprintBook.CitationsForReview(lesson)
                .Select(c => new
                {
                    value = c.Text,
                    status = c.Status == "VERIFIED" ? "VERIFIED_SOURCE_MATCH" : c.Status
                })
                .ToArray();

            var contentJson = JsonSerializer.Serialize(new
            {
                title = lesson.Title,
                body = lesson.Body,
                objective = lesson.Objective,
                domain = lesson.Domain,
                topic = lesson.Topic,
                skill = lesson.Skill,
                citations,
                provenance = new
                {
                    deepTutorBookId = lesson.Book,
                    pageId = lesson.Page,
                    generationJobId = job.Id,
                    flowId = flow.Id,
                    sourceId = lesson.SourceId,
                    file = lesson.File,
                    sha256 = lesson.Hash,
                    knowledgeBases
                },
                reviewNote = flow.ApprovedAt is null
                    ? "Bản nháp thuộc hồ sơ biên soạn học thuật (chưa phê duyệt vào chương trình). Mở hồ sơ biên soạn để chỉnh sửa, rà soát trích dẫn và phê duyệt."
                    : "Bản nháp thuộc hồ sơ biên soạn học thuật. Mở hồ sơ biên soạn để quản lý phê duyệt và xuất bản."
            });

            return new LessonDraftItem(
                UnitId: lesson.Id,
                UnitTitle: lesson.Chapter,
                UnitType: "LESSON",
                SortOrder: index + 1,
                SkillId: null,
                LessonId: lesson.Id,
                LessonTitle: lesson.Title,
                ApprovalStatus: approvalStatus,
                SourceMaterialId: lesson.SourceId == Guid.Empty ? null : lesson.SourceId,
                ContentJson: contentJson);
        }).ToArray();
    }
}
