using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;

namespace TPAI.Module.ExamReadiness.Interactive;

public sealed record SourcePublicationCheckResult(
    bool CurriculumPublished,
    bool LessonApproved,
    bool CitationsVerified,
    string? BlockedReason)
{
    public bool AllPassed => CurriculumPublished && LessonApproved && CitationsVerified;
}

public interface ISourcePublicationGate
{
    Task<SourcePublicationCheckResult> CheckSourcePublishedAsync(Guid curriculumVersionId, Guid lessonContentId, CancellationToken ct);
    Task<bool> IsStudentAuthorizedForTrackAsync(Guid studentId, Guid examTrackId, Guid curriculumVersionId, CancellationToken ct);
}

public sealed class InMemorySourcePublicationGate : ISourcePublicationGate
{
    private readonly ConcurrentDictionary<(Guid, Guid), SourcePublicationCheckResult> states = new();
    private readonly ConcurrentDictionary<Guid, HashSet<Guid>> studentTracks = new();

    public void SetSourceState(Guid curriculumVersionId, Guid lessonContentId, bool curriculumPublished, bool lessonApproved, bool citationsVerified)
    {
        string? reason = null;
        if (!curriculumPublished) reason = "Chương trình học nguồn chưa ở trạng thái PUBLISHED.";
        else if (!lessonApproved) reason = "Bài học nguồn trong SQL chưa được duyệt xuất bản (APPROVED).";
        else if (!citationsVerified) reason = "Bài học nguồn vẫn còn trích dẫn UNVERIFIED chưa qua rà soát.";
        states[(curriculumVersionId, lessonContentId)] = new(curriculumPublished, lessonApproved, citationsVerified, reason);
    }

    public void SetStudentTracks(Guid studentId, IEnumerable<Guid> trackIds) =>
        studentTracks[studentId] = new HashSet<Guid>(trackIds);

    public Task<SourcePublicationCheckResult> CheckSourcePublishedAsync(Guid curriculumVersionId, Guid lessonContentId, CancellationToken ct)
    {
        if (states.TryGetValue((curriculumVersionId, lessonContentId), out var state))
            return Task.FromResult(state);
        return Task.FromResult(new SourcePublicationCheckResult(false, false, false, "Không xác minh được trạng thái xuất bản của bài học nguồn."));
    }

    public Task<bool> IsStudentAuthorizedForTrackAsync(Guid studentId, Guid examTrackId, Guid curriculumVersionId, CancellationToken ct)
    {
        if (!studentTracks.TryGetValue(studentId, out var allowed))
            return Task.FromResult(true); // Chưa cấu hình hạn chế riêng -> cho phép trong ngữ cảnh curriculum công bố
        return Task.FromResult(allowed.Contains(examTrackId));
    }
}

public sealed class SqlSourcePublicationGate(ExamReadinessDbContext db) : ISourcePublicationGate
{
    private List<AcademicEndpoints.ProgramView>? publishedPrograms;

    internal async Task<bool> ReleasedForStudents(Guid trackId, Guid curriculumId, CancellationToken ct)
    {
        // The service is request-scoped. Keep the list and direct activity checks aligned.
        publishedPrograms ??= await AcademicEndpoints.PublishedPrograms(db, null, ct);
        if (publishedPrograms.Any(p => p.TrackId == trackId && p.Papers.Any(x => x.CurriculumId == curriculumId))) return true;
        // Standalone activities without an admissions track retain their original source gates.
        return !await db.ExamTracks.AnyAsync(t => t.Id == trackId, ct)
            && !await db.ExamComponentCurricula.AnyAsync(x => x.CurriculumVersionId == curriculumId, ct);
    }

    public async Task<SourcePublicationCheckResult> CheckSourcePublishedAsync(Guid curriculumVersionId, Guid lessonContentId, CancellationToken ct)
    {
        var curriculum = await db.CurriculumVersions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == curriculumVersionId, ct);
        if (curriculum is null || curriculum.Status != "PUBLISHED")
            return new(false, false, false, "Chương trình học nguồn chưa được xuất bản (PUBLISHED).");

        var lesson = await db.LessonContents.AsNoTracking().FirstOrDefaultAsync(l => l.Id == lessonContentId, ct);
        if (lesson is null || lesson.ApprovalStatus != "APPROVED")
            return new(true, false, false, "Bài học nguồn chưa ở trạng thái APPROVED sau xuất bản.");

        var citationsVerified = AreLessonCitationsReviewed(lesson.ContentJson);
        if (!citationsVerified)
            return new(true, true, false, "Bài học nguồn còn trích dẫn ở trạng thái UNVERIFIED.");

        return new(true, true, true, null);
    }

    public async Task<bool> IsStudentAuthorizedForTrackAsync(Guid studentId, Guid examTrackId, Guid curriculumVersionId, CancellationToken ct)
    {
        var targets = await db.LearnerAdmissionTargets.AsNoTracking()
            .Where(t => t.StudentId == studentId && t.IsCurrent)
            .Select(t => t.ExamTrackId)
            .ToListAsync(ct);

        if (targets.Count == 0) return true;
        if (targets.Contains(examTrackId)) return true;

        return await (from trackComponent in db.ExamTrackComponents.AsNoTracking()
                      join track in db.ExamTracks.AsNoTracking() on trackComponent.ExamTrackId equals track.Id
                      join curriculum in db.ExamComponentCurricula.AsNoTracking()
                          on trackComponent.ExamComponentId equals curriculum.ExamComponentId
                      where targets.Contains(track.Id)
                            && track.IsActive
                            && trackComponent.IsActive
                            && curriculum.IsActive
                            && curriculum.CurriculumVersionId == curriculumVersionId
                      select trackComponent.Id).AnyAsync(ct);
    }

    internal static bool AreLessonCitationsReviewed(string? contentJson, bool requireVerified = false, bool publishedFlow = false)
    {
        if (string.IsNullOrWhiteSpace(contentJson)) return false;
        try
        {
            using var doc = JsonDocument.Parse(contentJson);
            if (!doc.RootElement.TryGetProperty("citations", out var arr) || arr.ValueKind != JsonValueKind.Array || arr.GetArrayLength() == 0)
                return false;
            foreach (var item in arr.EnumerateArray())
            {
                var status = item.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                if (publishedFlow && status != "ACCEPTED_UNRESOLVED" && item.TryGetProperty("classification", out var category)
                    && category.GetString() is BlueprintReviewCategories.AutoChecked or BlueprintReviewCategories.NonSource)
                    continue;
                if (status is not ("VERIFIED" or "ACCEPTED_UNRESOLVED" or "VERIFIED_SOURCE_MATCH") ||
                    requireVerified && status == "ACCEPTED_UNRESOLVED")
                    return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }
}

public sealed record RecordedEvidenceSummary(Guid SessionId, IReadOnlyList<Guid> EvidenceIds);

public interface ILearningEvidenceRecorder
{
    Task<Guid> StartSessionAsync(Guid studentId, CancellationToken ct);
    Task<RecordedEvidenceSummary> RecordAttemptEvidenceAsync(
        Guid studentId,
        Guid? learningSessionId,
        IReadOnlyList<Guid> skillIds,
        decimal score,
        decimal maxScore,
        bool isPassed,
        CancellationToken ct);
    Task<IReadOnlyList<MasteryRecord>> ListMasteryAsync(Guid studentId, CancellationToken ct);
    Task<IReadOnlyList<EvidenceRecord>> ListEvidenceAsync(Guid studentId, CancellationToken ct);
}

public sealed class InMemoryLearningEvidenceRecorder : ILearningEvidenceRecorder
{
    private readonly object gate = new();
    public List<LearningSession> Sessions { get; } = [];
    public List<EvidenceRecord> Evidences { get; } = [];
    public Dictionary<(Guid StudentId, Guid SkillId), MasteryRecord> Masteries { get; } = new();

    public Task<Guid> StartSessionAsync(Guid studentId, CancellationToken ct)
    {
        var session = new LearningSession
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            LearningMode = "HOME",
            Status = "ACTIVE",
            StartedAt = DateTime.UtcNow
        };
        lock (gate) Sessions.Add(session);
        return Task.FromResult(session.Id);
    }

    public Task<RecordedEvidenceSummary> RecordAttemptEvidenceAsync(
        Guid studentId, Guid? learningSessionId, IReadOnlyList<Guid> skillIds, decimal score, decimal maxScore, bool isPassed, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ratio = maxScore > 0 ? Math.Clamp(score / maxScore, 0m, 1m) : 0m;
        var delta = isPassed ? Math.Round(15m * ratio, 2) : Math.Round(-5m * (1m - ratio), 2);
        var evidenceIds = new List<Guid>();
        Guid sessionId;

        lock (gate)
        {
            var session = learningSessionId.HasValue ? Sessions.FirstOrDefault(s => s.Id == learningSessionId.Value && s.StudentId == studentId) : null;
            if (session is null)
            {
                session = new LearningSession { Id = Guid.NewGuid(), StudentId = studentId, LearningMode = "HOME", Status = "ACTIVE", StartedAt = now };
                Sessions.Add(session);
            }
            if (isPassed) { session.Status = "COMPLETED"; session.EndedAt = now; }
            sessionId = session.Id;

            foreach (var skillId in skillIds.Distinct())
            {
                var ev = new EvidenceRecord
                {
                    Id = Guid.NewGuid(),
                    StudentId = studentId,
                    SkillId = skillId,
                    LearningSessionId = session.Id,
                    EvidenceKind = "INTERACTIVE_PRACTICE",
                    ScoreDelta = delta,
                    ConfidencePercent = Math.Round(ratio * 100m, 2),
                    RecordedAt = now
                };
                Evidences.Add(ev);
                evidenceIds.Add(ev.Id);

                if (!Masteries.TryGetValue((studentId, skillId), out var mastery))
                {
                    mastery = new MasteryRecord
                    {
                        Id = Guid.NewGuid(),
                        StudentId = studentId,
                        SkillId = skillId,
                        MasteryScore = Math.Round(ratio * 100m, 2),
                        VerificationStatus = "UNVERIFIED",
                        ConsecutiveFailures = isPassed ? 0 : 1,
                        UpdatedAt = now
                    };
                    Masteries[(studentId, skillId)] = mastery;
                }
                else
                {
                    mastery.MasteryScore = Math.Clamp(Math.Round(mastery.MasteryScore + delta, 2), 0m, 100m);
                    mastery.ConsecutiveFailures = isPassed ? 0 : mastery.ConsecutiveFailures + 1;
                    mastery.UpdatedAt = now;
                }
            }
        }
        return Task.FromResult(new RecordedEvidenceSummary(sessionId, evidenceIds));
    }

    public Task<IReadOnlyList<MasteryRecord>> ListMasteryAsync(Guid studentId, CancellationToken ct)
    {
        lock (gate)
            return Task.FromResult<IReadOnlyList<MasteryRecord>>(Masteries.Values.Where(m => m.StudentId == studentId).OrderByDescending(m => m.UpdatedAt).ToArray());
    }

    public Task<IReadOnlyList<EvidenceRecord>> ListEvidenceAsync(Guid studentId, CancellationToken ct)
    {
        lock (gate)
            return Task.FromResult<IReadOnlyList<EvidenceRecord>>(Evidences.Where(e => e.StudentId == studentId).OrderByDescending(e => e.RecordedAt).Take(100).ToArray());
    }
}

public sealed class SqlLearningEvidenceRecorder(LearningDbContext db) : ILearningEvidenceRecorder
{
    public async Task<Guid> StartSessionAsync(Guid studentId, CancellationToken ct)
    {
        var session = new LearningSession
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            LearningMode = "HOME",
            Status = "ACTIVE",
            StartedAt = DateTime.UtcNow
        };
        db.LearningSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return session.Id;
    }

    public async Task<RecordedEvidenceSummary> RecordAttemptEvidenceAsync(
        Guid studentId, Guid? learningSessionId, IReadOnlyList<Guid> skillIds, decimal score, decimal maxScore, bool isPassed, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ratio = maxScore > 0 ? Math.Clamp(score / maxScore, 0m, 1m) : 0m;
        var delta = isPassed ? Math.Round(15m * ratio, 2) : Math.Round(-5m * (1m - ratio), 2);

        LearningSession? session = null;
        if (learningSessionId is Guid sid)
            session = await db.LearningSessions.FirstOrDefaultAsync(s => s.Id == sid && s.StudentId == studentId, ct);

        if (session is null)
        {
            session = new LearningSession { Id = Guid.NewGuid(), StudentId = studentId, LearningMode = "HOME", Status = "ACTIVE", StartedAt = now };
            db.LearningSessions.Add(session);
        }
        if (isPassed) { session.Status = "COMPLETED"; session.EndedAt = now; }

        var evidenceIds = new List<Guid>();
        foreach (var skillId in skillIds.Distinct())
        {
            var skillExists = await db.Skills.AsNoTracking().AnyAsync(s => s.Id == skillId, ct);
            if (!skillExists) continue;

            var ev = new EvidenceRecord
            {
                Id = Guid.NewGuid(),
                StudentId = studentId,
                SkillId = skillId,
                LearningSessionId = session.Id,
                EvidenceKind = "PRACTICE",
                ScoreDelta = delta,
                ConfidencePercent = Math.Round(ratio * 100m, 2),
                RecordedAt = now
            };
            db.EvidenceRecords.Add(ev);
            evidenceIds.Add(ev.Id);

            var mastery = await db.MasteryRecords.FirstOrDefaultAsync(m => m.StudentId == studentId && m.SkillId == skillId, ct);
            if (mastery is null)
            {
                db.MasteryRecords.Add(new MasteryRecord
                {
                    Id = Guid.NewGuid(),
                    StudentId = studentId,
                    SkillId = skillId,
                    MasteryScore = Math.Round(ratio * 100m, 2),
                    VerificationStatus = "UNVERIFIED",
                    ConsecutiveFailures = isPassed ? 0 : 1,
                    UpdatedAt = now
                });
            }
            else
            {
                mastery.MasteryScore = Math.Clamp(Math.Round(mastery.MasteryScore + delta, 2), 0m, 100m);
                mastery.ConsecutiveFailures = isPassed ? 0 : mastery.ConsecutiveFailures + 1;
                mastery.UpdatedAt = now;
            }
        }

        await db.SaveChangesAsync(ct);
        return new(session.Id, evidenceIds);
    }

    public async Task<IReadOnlyList<MasteryRecord>> ListMasteryAsync(Guid studentId, CancellationToken ct) =>
        await db.MasteryRecords.AsNoTracking().Where(m => m.StudentId == studentId).OrderByDescending(m => m.UpdatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<EvidenceRecord>> ListEvidenceAsync(Guid studentId, CancellationToken ct) =>
        await db.EvidenceRecords.AsNoTracking().Where(e => e.StudentId == studentId).OrderByDescending(e => e.RecordedAt).Take(100).ToListAsync(ct);
}

public interface IInteractivePrincipalResolver
{
    Task<AcademicPrincipal?> AuthenticateStudentAsync(string email, string password, CancellationToken ct);
    Task<AcademicPrincipal?> GetPrincipalAsync(Guid userId, CancellationToken ct);
    Task AuditQuietlyAsync(Guid actorId, string action, string entityType, Guid? entityId, object metadata, CancellationToken ct);
}

public sealed class SqlInteractivePrincipalResolver(AcademicAuthService auth) : IInteractivePrincipalResolver
{
    public Task<AcademicPrincipal?> AuthenticateStudentAsync(string email, string password, CancellationToken ct) =>
        auth.AuthenticateAsync(email, password, ct);

    public Task<AcademicPrincipal?> GetPrincipalAsync(Guid userId, CancellationToken ct) =>
        auth.GetPrincipalAsync(userId, ct);

    public Task AuditQuietlyAsync(Guid actorId, string action, string entityType, Guid? entityId, object metadata, CancellationToken ct) =>
        AcademicEndpointHelpers.AuditQuietlyAsync(auth, actorId, action, entityType, entityId, metadata, ct);
}

/// <summary>Sliding-window per-student/activity rate limiter to block rapid answer-guessing loops.</summary>
public sealed class InteractiveRateLimiter
{
    private readonly ConcurrentDictionary<(Guid StudentId, Guid ActivityId), Queue<DateTimeOffset>> windows = new();

    public bool TryAcquire(Guid studentId, Guid activityId, int maxPerMinute)
    {
        var limit = Math.Max(1, maxPerMinute);
        var now = DateTimeOffset.UtcNow;
        var cutoff = now.AddMinutes(-1);
        var queue = windows.GetOrAdd((studentId, activityId), _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && queue.Peek() < cutoff) queue.Dequeue();
            if (queue.Count >= limit) return false;
            queue.Enqueue(now);
            return true;
        }
    }
}
