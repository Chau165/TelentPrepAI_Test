using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Infrastructure;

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

    public static async Task<Dictionary<Guid, JobFlowContext>> LoadFlowContextsAsync(
        ExamReadinessDbContext db,
        Guid actor,
        CancellationToken ct)
    {
        if (!await HasFlowsTableAsync(db, ct)) return [];
        var rows = await db.Database.SqlQuery<JobFlowContext>(
            $"SELECT f.Id, f.CurriculumId, t.name AS Exam, f.Subject, f.Grade, f.Revision, f.ApprovedAt, f.PublishedAt FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id = f.TrackId WHERE f.OwnerId = {actor}")
            .ToListAsync(ct);
        return rows.ToDictionary(r => r.Id);
    }

    public static async Task<JobFlowContext?> LoadFlowContextAsync(
        ExamReadinessDbContext db,
        Guid actor,
        Guid flowId,
        CancellationToken ct)
    {
        if (!await HasFlowsTableAsync(db, ct)) return null;
        return await db.Database.SqlQuery<JobFlowContext>(
            $"SELECT f.Id, f.CurriculumId, t.name AS Exam, f.Subject, f.Grade, f.Revision, f.ApprovedAt, f.PublishedAt FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id = f.TrackId WHERE f.OwnerId = {actor} AND f.Id = {flowId}")
            .SingleOrDefaultAsync(ct);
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
