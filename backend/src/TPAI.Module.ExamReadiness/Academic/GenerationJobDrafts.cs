using System.Text.Json;
using System.Text.Json.Nodes;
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
        var history = BlueprintHistory.Read(flow.History, flow.Revision);
        if (flow.Id != job.CurriculumVersionId || job.Blueprint == false ||
            job.Status is not ("COMPLETED" or "PARTIAL") || string.IsNullOrWhiteSpace(job.ExternalBookId) ||
            job.PageIds is not { Count: > 0 } || job.PageIds.Any(string.IsNullOrWhiteSpace) ||
            job.PageIds.Distinct().Count() != job.PageIds.Count) return [];

        // Legacy snapshots lack a job id. Only accept an exact book and page set,
        // from its first appearance, before any later manual edits.
        var index = job.BlueprintRevision is int revision ? revision - 1 :
            Array.FindIndex(history, r => r.Lessons.Any(l => l.Book == job.ExternalBookId));
        if (index < 0 || index >= history.Length) return [];
        var lessons = history[index].Lessons.Where(l => l.Book == job.ExternalBookId).ToArray();
        if (lessons.Length == 0 || lessons.Any(l => !job.PageIds.Contains(l.Page) ||
            (job.BlueprintRevision.HasValue || l.GenerationJobId.HasValue) && l.GenerationJobId != job.Id ||
            job.SourceId.HasValue && l.SourceId != job.SourceId ||
            job.SourceHash != null && !string.Equals(l.Hash, job.SourceHash, StringComparison.OrdinalIgnoreCase) ||
            l.Kb != null && job.KnowledgeBaseName != null && l.Kb != job.KnowledgeBaseName) ||
            lessons.DistinctBy(l => l.Page).Count() != lessons.Length ||
            lessons.Any(l => l.GenerationJobId == null) && lessons.Length != job.PageIds.Count) return [];
        return lessons.OrderBy(l => job.PageIds.IndexOf(l.Page)).ToArray();
    }

    public static bool MatchesClassic(string? content, GenerationJobManifest job)
    {
        if (content is null || job.Id == Guid.Empty || job.Blueprint == true) return false;
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("provenance", out var p) ||
                p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("generationJobId", out var id) ||
                id.ValueKind != JsonValueKind.String || !id.TryGetGuid(out var guid) || guid != job.Id) return false;
            // Exact job id is mandatory even on legacy rows missing optional book/page metadata.
            return (string.IsNullOrWhiteSpace(job.ExternalBookId) || LessonBlock.Field(p, "deepTutorBookId") == job.ExternalBookId)
                && (job.PageIds.Count == 0 || job.PageIds.Contains(LessonBlock.Field(p, "pageId")));
        }
        catch (JsonException) { return false; }
    }

    public static bool PreservesProvenance(string? original, string updated)
    {
        try
        {
            var before = original == null ? null : JsonNode.Parse(original) as JsonObject;
            var after = JsonNode.Parse(updated) as JsonObject;
            return after != null && JsonNode.DeepEquals(before?["provenance"], after["provenance"]);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return false; }
    }

    public static LessonDraftItem[] ProjectBlueprintDrafts(
        BlueprintLesson[] lessons,
        FlowRow flow,
        GenerationJobManifest job)
    {
        // A history snapshot cannot establish the approval status of a persisted lesson.
        var knowledgeBases = string.IsNullOrWhiteSpace(job.KnowledgeBaseName)
            ? Array.Empty<string>()
            : new[] { job.KnowledgeBaseName };

        return lessons.Select((lesson, index) =>
        {
            var citations = BlueprintBook.CitationsForReview(lesson)
                .Select(c => new
                {
                    value = c.Text,
                    status = c.Status == "VERIFIED" ? "VERIFIED_SOURCE_MATCH" : c.Status,
                    decision = c.Status, evidence = c.Evidence, reviewedBy = c.ReviewedBy,
                    reviewedAt = c.ReviewedAt, note = c.Note
                })
                .ToArray();

            var contentJson = JsonSerializer.Serialize(new
            {
                title = lesson.Title,
                body = lesson.Body,
                schemaVersion = lesson.SchemaVersion,
                blocks = JsonSerializer.SerializeToElement(lesson.Blocks, LessonQuality.Web),
                sourceAnchors = lesson.SourceAnchors,
                quality = JsonSerializer.SerializeToElement(lesson.Quality, LessonQuality.Web),
                coverage = JsonSerializer.SerializeToElement(lesson.Coverage, LessonQuality.Web),
                resolution = JsonSerializer.SerializeToElement(lesson.Resolution, LessonQuality.Web),
                claimEvidence = JsonSerializer.SerializeToElement(BlueprintBook.ClaimsForReview(lesson), LessonQuality.Web),
                sourceManifest = lesson.SourceManifest is null ? (System.Text.Json.JsonElement?)null : JsonSerializer.SerializeToElement(lesson.SourceManifest, LessonQuality.Web),
                duplicateCandidates = JsonSerializer.SerializeToElement(lesson.DuplicateCandidates, LessonQuality.Web),
                objectiveSuggestions = JsonSerializer.SerializeToElement(lesson.ObjectiveSuggestions, LessonQuality.Web),
                kb = lesson.Kb,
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
                    revision = job.BlueprintRevision,
                    sourceId = lesson.SourceId,
                    file = lesson.File,
                    sha256 = lesson.Hash,
                    knowledgeBases
                },
                reviewNote = "Bản lịch sử chỉ đọc. Trạng thái duyệt và xuất bản của hồ sơ hiện tại có thể khác."
            });

            return new LessonDraftItem(
                UnitId: lesson.Id,
                UnitTitle: lesson.Chapter,
                UnitType: "LESSON",
                SortOrder: index + 1,
                SkillId: null,
                LessonId: lesson.Id,
                LessonTitle: lesson.Title,
                ApprovalStatus: "DRAFT",
                SourceMaterialId: lesson.SourceId == Guid.Empty ? null : lesson.SourceId,
                ContentJson: contentJson);
        }).ToArray();
    }
}
