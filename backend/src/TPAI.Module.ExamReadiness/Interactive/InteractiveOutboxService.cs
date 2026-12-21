using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;

namespace TPAI.Module.ExamReadiness.Interactive;

public sealed record InteractiveActivityFilter(
    Guid? AcademicOwnerId = null,
    Guid? CurriculumVersionId = null,
    Guid? LessonContentId = null,
    string? SubjectCode = null,
    string? Status = null,
    bool? PublishedOnly = null);

public interface IInteractiveActivityRepository
{
    Task<CanonicalLessonSnapshotEntity> SaveSnapshotAsync(CanonicalLessonSnapshot snapshot, CancellationToken ct);
    Task<CanonicalLessonSnapshot?> GetSnapshotAsync(Guid snapshotId, CancellationToken ct);
    Task<InteractiveGenerationJobEntity?> FindJobByDeduplicationKeyAsync(string deduplicationKey, CancellationToken ct);
    Task<InteractiveGenerationJobEntity> SaveJobAsync(InteractiveGenerationJobEntity job, CancellationToken ct);
    Task<InteractiveGenerationJobEntity?> GetJobAsync(Guid jobId, CancellationToken ct);
    Task<IReadOnlyList<InteractiveGenerationJobEntity>> ListJobsAsync(Guid? requestedBy, CancellationToken ct);
    Task<IReadOnlyList<InteractiveGenerationJobEntity>> ClaimDueJobsAsync(string leaseOwner, int maxCount, TimeSpan leaseDuration, CancellationToken ct);

    Task<InteractiveActivityEntity> SaveActivityAsync(InteractiveActivityEntity activity, CancellationToken ct);
    Task<InteractiveActivityEntity?> GetActivityAsync(Guid activityId, CancellationToken ct);
    Task<IReadOnlyList<InteractiveActivityEntity>> ListActivitiesAsync(InteractiveActivityFilter? filter, CancellationToken ct);

    Task<InteractiveActivityVersionEntity> SaveVersionAsync(InteractiveActivityVersionEntity version, CancellationToken ct);
    Task<IReadOnlyList<InteractiveActivityVersionEntity>> ListVersionsAsync(Guid activityId, CancellationToken ct);
    Task<InteractiveActivityVersionEntity?> GetVersionAsync(Guid activityId, int versionNo, CancellationToken ct);

    Task<InteractiveActivityReviewEntity> AddReviewAsync(InteractiveActivityReviewEntity review, CancellationToken ct);
    Task<IReadOnlyList<InteractiveActivityReviewEntity>> ListReviewsAsync(Guid activityId, CancellationToken ct);

    Task<InteractiveActivityAttemptEntity?> FindAttemptByIdempotencyAsync(Guid studentId, Guid activityId, string idempotencyKey, CancellationToken ct);
    Task<InteractiveActivityAttemptEntity> AddAttemptAsync(InteractiveActivityAttemptEntity attempt, CancellationToken ct);
    Task<IReadOnlyList<InteractiveActivityAttemptEntity>> ListAttemptsAsync(Guid studentId, Guid? activityId, CancellationToken ct);
    Task<int> CountAttemptsAsync(Guid studentId, Guid activityId, CancellationToken ct);
}

public sealed class InMemoryInteractiveActivityRepository : IInteractiveActivityRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly object gate = new();
    private readonly ConcurrentDictionary<Guid, CanonicalLessonSnapshotEntity> snapshots = new();
    private readonly ConcurrentDictionary<Guid, InteractiveGenerationJobEntity> jobs = new();
    private readonly ConcurrentDictionary<Guid, InteractiveActivityEntity> activities = new();
    private readonly ConcurrentDictionary<Guid, InteractiveActivityVersionEntity> versions = new();
    private readonly ConcurrentDictionary<Guid, InteractiveActivityReviewEntity> reviews = new();
    private readonly ConcurrentDictionary<Guid, InteractiveActivityAttemptEntity> attempts = new();

    public Task<CanonicalLessonSnapshotEntity> SaveSnapshotAsync(CanonicalLessonSnapshot snapshot, CancellationToken ct)
    {
        lock (gate)
        {
            var existing = snapshots.Values.FirstOrDefault(x =>
                x.FlowId == snapshot.FlowId && x.LessonContentId == snapshot.LessonContentId && x.LessonContentHash == snapshot.LessonContentHash);
            if (existing is not null) return Task.FromResult(existing);

            var entity = ToEntity(snapshot);
            snapshots[entity.Id] = entity;
            return Task.FromResult(entity);
        }
    }

    public Task<CanonicalLessonSnapshot?> GetSnapshotAsync(Guid snapshotId, CancellationToken ct)
    {
        if (!snapshots.TryGetValue(snapshotId, out var entity)) return Task.FromResult<CanonicalLessonSnapshot?>(null);
        return Task.FromResult(JsonSerializer.Deserialize<CanonicalLessonSnapshot>(entity.SnapshotJson, JsonOpts));
    }

    public Task<InteractiveGenerationJobEntity?> FindJobByDeduplicationKeyAsync(string deduplicationKey, CancellationToken ct) =>
        Task.FromResult(jobs.Values.FirstOrDefault(j => string.Equals(j.DeduplicationKey, deduplicationKey, StringComparison.Ordinal)));

    public Task<InteractiveGenerationJobEntity> SaveJobAsync(InteractiveGenerationJobEntity job, CancellationToken ct)
    {
        lock (gate)
        {
            job.UpdatedAt = DateTime.UtcNow;
            jobs[job.Id] = Clone(job);
            return Task.FromResult(Clone(job));
        }
    }

    public Task<InteractiveGenerationJobEntity?> GetJobAsync(Guid jobId, CancellationToken ct) =>
        Task.FromResult(jobs.TryGetValue(jobId, out var j) ? Clone(j) : null);

    public Task<IReadOnlyList<InteractiveGenerationJobEntity>> ListJobsAsync(Guid? requestedBy, CancellationToken ct)
    {
        var list = jobs.Values
            .Where(j => requestedBy is null || j.RequestedBy == requestedBy.Value)
            .OrderByDescending(j => j.CreatedAt)
            .Select(Clone)
            .ToArray();
        return Task.FromResult<IReadOnlyList<InteractiveGenerationJobEntity>>(list);
    }

    public Task<IReadOnlyList<InteractiveGenerationJobEntity>> ClaimDueJobsAsync(string leaseOwner, int maxCount, TimeSpan leaseDuration, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var claimed = new List<InteractiveGenerationJobEntity>();
        lock (gate)
        {
            var candidates = jobs.Values
                .Where(j => j.Status == "QUEUED" || (j.Status == "RUNNING" && j.LeaseExpiresAt.HasValue && j.LeaseExpiresAt.Value <= now))
                .OrderBy(j => j.CreatedAt)
                .Take(maxCount)
                .ToArray();
            foreach (var job in candidates)
            {
                job.Status = "RUNNING";
                job.LeaseOwner = leaseOwner;
                job.LeaseExpiresAt = now.Add(leaseDuration);
                job.StartedAt ??= now;
                job.UpdatedAt = now;
                claimed.Add(Clone(job));
            }
        }
        return Task.FromResult<IReadOnlyList<InteractiveGenerationJobEntity>>(claimed);
    }

    public Task<InteractiveActivityEntity> SaveActivityAsync(InteractiveActivityEntity activity, CancellationToken ct)
    {
        lock (gate)
        {
            activity.UpdatedAt = DateTime.UtcNow;
            activities[activity.Id] = Clone(activity);
            return Task.FromResult(Clone(activity));
        }
    }

    public Task<InteractiveActivityEntity?> GetActivityAsync(Guid activityId, CancellationToken ct) =>
        Task.FromResult(activities.TryGetValue(activityId, out var a) ? Clone(a) : null);

    public Task<IReadOnlyList<InteractiveActivityEntity>> ListActivitiesAsync(InteractiveActivityFilter? filter, CancellationToken ct)
    {
        IEnumerable<InteractiveActivityEntity> q = activities.Values;
        if (filter is not null)
        {
            if (filter.AcademicOwnerId is Guid owner) q = q.Where(a => a.AcademicOwnerId == owner);
            if (filter.CurriculumVersionId is Guid cid) q = q.Where(a => a.CurriculumVersionId == cid);
            if (filter.LessonContentId is Guid lid) q = q.Where(a => a.LessonContentId == lid);
            if (!string.IsNullOrWhiteSpace(filter.SubjectCode))
                q = q.Where(a => string.Equals(a.SubjectCode, filter.SubjectCode, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(filter.Status))
                q = q.Where(a => string.Equals(a.Status, filter.Status, StringComparison.OrdinalIgnoreCase));
            if (filter.PublishedOnly == true)
                q = q.Where(a => a.Status == "PUBLISHED" && !a.IsStale);
        }
        return Task.FromResult<IReadOnlyList<InteractiveActivityEntity>>(q.OrderByDescending(a => a.UpdatedAt).Select(Clone).ToArray());
    }

    public Task<InteractiveActivityVersionEntity> SaveVersionAsync(InteractiveActivityVersionEntity version, CancellationToken ct)
    {
        lock (gate)
        {
            if (versions.Values.Any(v => v.ActivityId == version.ActivityId && v.VersionNo == version.VersionNo && v.Id != version.Id))
                throw new InteractiveDomainException("Phiên bản hoạt động đã tồn tại.", "VERSION_CONFLICT");
            versions[version.Id] = Clone(version);
            return Task.FromResult(Clone(version));
        }
    }

    public Task<IReadOnlyList<InteractiveActivityVersionEntity>> ListVersionsAsync(Guid activityId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InteractiveActivityVersionEntity>>(
            versions.Values.Where(v => v.ActivityId == activityId).OrderByDescending(v => v.VersionNo).Select(Clone).ToArray());

    public Task<InteractiveActivityVersionEntity?> GetVersionAsync(Guid activityId, int versionNo, CancellationToken ct) =>
        Task.FromResult(versions.Values.FirstOrDefault(v => v.ActivityId == activityId && v.VersionNo == versionNo) is { } v ? Clone(v) : null);

    public Task<InteractiveActivityReviewEntity> AddReviewAsync(InteractiveActivityReviewEntity review, CancellationToken ct)
    {
        reviews[review.Id] = Clone(review);
        return Task.FromResult(Clone(review));
    }

    public Task<IReadOnlyList<InteractiveActivityReviewEntity>> ListReviewsAsync(Guid activityId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InteractiveActivityReviewEntity>>(
            reviews.Values.Where(r => r.ActivityId == activityId).OrderByDescending(r => r.CreatedAt).Select(Clone).ToArray());

    public Task<InteractiveActivityAttemptEntity?> FindAttemptByIdempotencyAsync(Guid studentId, Guid activityId, string idempotencyKey, CancellationToken ct) =>
        Task.FromResult(attempts.Values.FirstOrDefault(a =>
            a.StudentId == studentId && a.ActivityId == activityId && string.Equals(a.IdempotencyKey, idempotencyKey, StringComparison.Ordinal)) is { } found ? Clone(found) : null);

    public Task<InteractiveActivityAttemptEntity> AddAttemptAsync(InteractiveActivityAttemptEntity attempt, CancellationToken ct)
    {
        lock (gate)
        {
            var existing = attempts.Values.FirstOrDefault(a =>
                a.StudentId == attempt.StudentId && a.ActivityId == attempt.ActivityId && string.Equals(a.IdempotencyKey, attempt.IdempotencyKey, StringComparison.Ordinal));
            if (existing is not null) return Task.FromResult(Clone(existing));
            attempts[attempt.Id] = Clone(attempt);
            return Task.FromResult(Clone(attempt));
        }
    }

    public Task<IReadOnlyList<InteractiveActivityAttemptEntity>> ListAttemptsAsync(Guid studentId, Guid? activityId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<InteractiveActivityAttemptEntity>>(
            attempts.Values
                .Where(a => a.StudentId == studentId && (activityId is null || a.ActivityId == activityId.Value))
                .OrderByDescending(a => a.SubmittedAt)
                .Select(Clone)
                .ToArray());

    public Task<int> CountAttemptsAsync(Guid studentId, Guid activityId, CancellationToken ct) =>
        Task.FromResult(attempts.Values.Count(a => a.StudentId == studentId && a.ActivityId == activityId));

    internal static CanonicalLessonSnapshotEntity ToEntity(CanonicalLessonSnapshot s) => new()
    {
        Id = s.SnapshotId,
        FlowId = s.FlowId,
        FlowRevision = s.FlowRevision,
        AcademicOwnerId = s.AcademicOwnerId,
        SchoolId = s.SchoolId,
        ExamTrackId = s.ExamTrackId,
        CurriculumVersionId = s.CurriculumVersionId,
        CurriculumUnitId = s.CurriculumUnitId,
        LessonContentId = s.LessonContentId,
        LessonVersion = s.LessonVersion,
        LessonTitle = s.LessonTitle,
        SubjectId = s.SubjectId,
        SubjectCode = s.SubjectCode,
        SubjectName = s.SubjectName,
        Grade = s.Grade,
        Locale = s.Locale,
        DomainId = s.DomainId,
        DomainName = s.DomainName,
        TopicId = s.TopicId,
        TopicName = s.TopicName,
        SkillIdsJson = JsonSerializer.Serialize(s.Skills.Select(k => k.SkillId).ToArray(), JsonOpts),
        TaxonomyConfidence = s.TaxonomyConfidence,
        RequiresSkillConfirmation = s.RequiresSkillConfirmation,
        SourceFileHash = s.SourceFileHash,
        LessonContentHash = s.LessonContentHash,
        ProvenanceJson = JsonSerializer.Serialize(s.Provenance, JsonOpts),
        SnapshotJson = JsonSerializer.Serialize(s, JsonOpts),
        CreatedAt = s.CapturedAtUtc
    };

    private static T Clone<T>(T obj) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(obj, JsonOpts), JsonOpts)!;
}

/// <summary>SQL Server backed durable repository using InteractiveDbContext (migration 006).</summary>
public sealed class SqlInteractiveActivityRepository(InteractiveDbContext db) : IInteractiveActivityRepository
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<bool> IsSchemaAvailableAsync(CancellationToken ct) =>
        await db.Database.SqlQuery<int>($"SELECT ISNULL(OBJECT_ID(N'dbo.interactive_activities',N'U'),0) AS Value")
            .AnyAsync(x => x != 0, ct);

    public async Task<CanonicalLessonSnapshotEntity> SaveSnapshotAsync(CanonicalLessonSnapshot snapshot, CancellationToken ct)
    {
        var existing = await db.CanonicalLessonSnapshots.AsNoTracking().FirstOrDefaultAsync(x =>
            x.FlowId == snapshot.FlowId && x.LessonContentId == snapshot.LessonContentId && x.LessonContentHash == snapshot.LessonContentHash, ct);
        if (existing is not null) return existing;

        var entity = InMemoryInteractiveActivityRepository.ToEntity(snapshot);
        db.CanonicalLessonSnapshots.Add(entity);
        await db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<CanonicalLessonSnapshot?> GetSnapshotAsync(Guid snapshotId, CancellationToken ct)
    {
        var entity = await db.CanonicalLessonSnapshots.AsNoTracking().FirstOrDefaultAsync(x => x.Id == snapshotId, ct);
        return entity is null ? null : JsonSerializer.Deserialize<CanonicalLessonSnapshot>(entity.SnapshotJson, JsonOpts);
    }

    public Task<InteractiveGenerationJobEntity?> FindJobByDeduplicationKeyAsync(string deduplicationKey, CancellationToken ct) =>
        db.GenerationJobs.AsNoTracking().FirstOrDefaultAsync(j => j.DeduplicationKey == deduplicationKey, ct);

    public async Task<InteractiveGenerationJobEntity> SaveJobAsync(InteractiveGenerationJobEntity job, CancellationToken ct)
    {
        job.UpdatedAt = DateTime.UtcNow;
        var exists = await db.GenerationJobs.AnyAsync(j => j.Id == job.Id, ct);
        if (!exists) db.GenerationJobs.Add(job);
        else db.GenerationJobs.Update(job);
        await db.SaveChangesAsync(ct);
        return job;
    }

    public Task<InteractiveGenerationJobEntity?> GetJobAsync(Guid jobId, CancellationToken ct) =>
        db.GenerationJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);

    public async Task<IReadOnlyList<InteractiveGenerationJobEntity>> ListJobsAsync(Guid? requestedBy, CancellationToken ct)
    {
        IQueryable<InteractiveGenerationJobEntity> q = db.GenerationJobs.AsNoTracking();
        if (requestedBy is Guid owner) q = q.Where(j => j.RequestedBy == owner);
        return await q.OrderByDescending(j => j.CreatedAt).Take(200).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<InteractiveGenerationJobEntity>> ClaimDueJobsAsync(string leaseOwner, int maxCount, TimeSpan leaseDuration, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var due = await db.GenerationJobs
            .Where(j => j.Status == "QUEUED" || (j.Status == "RUNNING" && j.LeaseExpiresAt != null && j.LeaseExpiresAt <= now))
            .OrderBy(j => j.CreatedAt)
            .Take(maxCount)
            .ToListAsync(ct);

        foreach (var job in due)
        {
            job.Status = "RUNNING";
            job.LeaseOwner = leaseOwner;
            job.LeaseExpiresAt = now.Add(leaseDuration);
            job.StartedAt ??= now;
            job.UpdatedAt = now;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return due;
    }

    public async Task<InteractiveActivityEntity> SaveActivityAsync(InteractiveActivityEntity activity, CancellationToken ct)
    {
        activity.UpdatedAt = DateTime.UtcNow;
        var exists = await db.Activities.AnyAsync(a => a.Id == activity.Id, ct);
        if (!exists) db.Activities.Add(activity);
        else db.Activities.Update(activity);
        await db.SaveChangesAsync(ct);
        return activity;
    }

    public Task<InteractiveActivityEntity?> GetActivityAsync(Guid activityId, CancellationToken ct) =>
        db.Activities.AsNoTracking().FirstOrDefaultAsync(a => a.Id == activityId, ct);

    public async Task<IReadOnlyList<InteractiveActivityEntity>> ListActivitiesAsync(InteractiveActivityFilter? filter, CancellationToken ct)
    {
        IQueryable<InteractiveActivityEntity> q = db.Activities.AsNoTracking();
        if (filter is not null)
        {
            if (filter.AcademicOwnerId is Guid owner) q = q.Where(a => a.AcademicOwnerId == owner);
            if (filter.CurriculumVersionId is Guid cid) q = q.Where(a => a.CurriculumVersionId == cid);
            if (filter.LessonContentId is Guid lid) q = q.Where(a => a.LessonContentId == lid);
            if (!string.IsNullOrWhiteSpace(filter.SubjectCode)) q = q.Where(a => a.SubjectCode == filter.SubjectCode);
            if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(a => a.Status == filter.Status);
            if (filter.PublishedOnly == true) q = q.Where(a => a.Status == "PUBLISHED" && !a.IsStale);
        }
        return await q.OrderByDescending(a => a.UpdatedAt).Take(200).ToListAsync(ct);
    }

    public async Task<InteractiveActivityVersionEntity> SaveVersionAsync(InteractiveActivityVersionEntity version, CancellationToken ct)
    {
        db.ActivityVersions.Add(version);
        await db.SaveChangesAsync(ct);
        return version;
    }

    public async Task<IReadOnlyList<InteractiveActivityVersionEntity>> ListVersionsAsync(Guid activityId, CancellationToken ct) =>
        await db.ActivityVersions.AsNoTracking().Where(v => v.ActivityId == activityId).OrderByDescending(v => v.VersionNo).ToListAsync(ct);

    public Task<InteractiveActivityVersionEntity?> GetVersionAsync(Guid activityId, int versionNo, CancellationToken ct) =>
        db.ActivityVersions.AsNoTracking().FirstOrDefaultAsync(v => v.ActivityId == activityId && v.VersionNo == versionNo, ct);

    public async Task<InteractiveActivityReviewEntity> AddReviewAsync(InteractiveActivityReviewEntity review, CancellationToken ct)
    {
        db.ActivityReviews.Add(review);
        await db.SaveChangesAsync(ct);
        return review;
    }

    public async Task<IReadOnlyList<InteractiveActivityReviewEntity>> ListReviewsAsync(Guid activityId, CancellationToken ct) =>
        await db.ActivityReviews.AsNoTracking().Where(r => r.ActivityId == activityId).OrderByDescending(r => r.CreatedAt).ToListAsync(ct);

    public Task<InteractiveActivityAttemptEntity?> FindAttemptByIdempotencyAsync(Guid studentId, Guid activityId, string idempotencyKey, CancellationToken ct) =>
        db.ActivityAttempts.AsNoTracking().FirstOrDefaultAsync(a =>
            a.StudentId == studentId && a.ActivityId == activityId && a.IdempotencyKey == idempotencyKey, ct);

    public async Task<InteractiveActivityAttemptEntity> AddAttemptAsync(InteractiveActivityAttemptEntity attempt, CancellationToken ct)
    {
        db.ActivityAttempts.Add(attempt);
        await db.SaveChangesAsync(ct);
        return attempt;
    }

    public async Task<IReadOnlyList<InteractiveActivityAttemptEntity>> ListAttemptsAsync(Guid studentId, Guid? activityId, CancellationToken ct)
    {
        IQueryable<InteractiveActivityAttemptEntity> q = db.ActivityAttempts.AsNoTracking().Where(a => a.StudentId == studentId);
        if (activityId is Guid aid) q = q.Where(a => a.ActivityId == aid);
        return await q.OrderByDescending(a => a.SubmittedAt).Take(200).ToListAsync(ct);
    }

    public Task<int> CountAttemptsAsync(Guid studentId, Guid activityId, CancellationToken ct) =>
        db.ActivityAttempts.AsNoTracking().CountAsync(a => a.StudentId == studentId && a.ActivityId == activityId, ct);
}

/// <summary>
/// Outbox & job orchestrator for the Interactive Builder.
/// Enforces deduplication, bounded concurrency, retries/backoff, cost ceiling, honest BLOCKED vs fallback DRAFT,
/// and never auto-publishes activities.
/// </summary>
public sealed class InteractiveOutboxService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private readonly IInteractiveActivityRepository repo;
    private readonly IInteractiveSpecProvider provider;
    private readonly InteractiveBuilderOptions options;
    private readonly SemaphoreSlim concurrencyGate;

    public InteractiveOutboxService(
        IInteractiveActivityRepository repo,
        IInteractiveSpecProvider provider,
        InteractiveBuilderOptions options)
    {
        this.repo = repo;
        this.provider = provider;
        this.options = options;
        concurrencyGate = new SemaphoreSlim(Math.Max(1, options.MaxConcurrentJobs));
    }

    public static string ComputeDeduplicationKey(
        Guid flowId, Guid lessonContentId, string lessonHash, string schemaVersion, string generatorVersion, string? manualNonce = null)
    {
        var raw = $"{flowId:N}|{lessonContentId:N}|{lessonHash}|{schemaVersion}|{generatorVersion}|{manualNonce ?? "AUTO"}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))).ToLowerInvariant();
    }

    public async Task<InteractiveGenerationJobEntity> EnqueueAfterApprovalAsync(
        CanonicalLessonSnapshot snapshot, Guid requestedBy, CancellationToken ct)
    {
        var savedSnapshot = await repo.SaveSnapshotAsync(snapshot, ct);
        var dedupKey = ComputeDeduplicationKey(
            snapshot.FlowId,
            snapshot.LessonContentId,
            snapshot.LessonContentHash,
            ActivityTypeCatalog.SchemaVersionV1,
            options.GeneratorVersion);

        var existing = await repo.FindJobByDeduplicationKeyAsync(dedupKey, ct);
        if (existing is not null && existing.Status is "QUEUED" or "RUNNING" or "COMPLETED")
            return existing;

        var now = DateTime.UtcNow;
        var job = new InteractiveGenerationJobEntity
        {
            Id = Guid.NewGuid(),
            DeduplicationKey = dedupKey,
            SnapshotId = savedSnapshot.Id,
            FlowId = snapshot.FlowId,
            LessonContentId = snapshot.LessonContentId,
            SchemaVersion = ActivityTypeCatalog.SchemaVersionV1,
            GeneratorVersion = options.GeneratorVersion,
            TriggerKind = "AUTO_ON_APPROVAL",
            Status = "QUEUED",
            AttemptCount = 0,
            MaxAttempts = Math.Max(1, options.MaxRetryAttempts),
            RequestedBy = requestedBy,
            CreatedAt = now,
            UpdatedAt = now
        };
        return await repo.SaveJobAsync(job, ct);
    }

    public async Task<InteractiveGenerationJobEntity> EnqueueManualRegenerateAsync(
        CanonicalLessonSnapshot snapshot, Guid requestedBy, CancellationToken ct)
    {
        var savedSnapshot = await repo.SaveSnapshotAsync(snapshot, ct);
        var nonce = Guid.NewGuid().ToString("N");
        var dedupKey = ComputeDeduplicationKey(
            snapshot.FlowId,
            snapshot.LessonContentId,
            snapshot.LessonContentHash,
            ActivityTypeCatalog.SchemaVersionV1,
            options.GeneratorVersion,
            nonce);

        var now = DateTime.UtcNow;
        var job = new InteractiveGenerationJobEntity
        {
            Id = Guid.NewGuid(),
            DeduplicationKey = dedupKey,
            SnapshotId = savedSnapshot.Id,
            FlowId = snapshot.FlowId,
            LessonContentId = snapshot.LessonContentId,
            SchemaVersion = ActivityTypeCatalog.SchemaVersionV1,
            GeneratorVersion = options.GeneratorVersion,
            TriggerKind = "MANUAL_REGENERATE",
            Status = "QUEUED",
            AttemptCount = 0,
            MaxAttempts = Math.Max(1, options.MaxRetryAttempts),
            RequestedBy = requestedBy,
            CreatedAt = now,
            UpdatedAt = now
        };
        return await repo.SaveJobAsync(job, ct);
    }

    public async Task<InteractiveGenerationJobEntity> CancelJobAsync(Guid jobId, Guid actorId, CancellationToken ct)
    {
        var job = await repo.GetJobAsync(jobId, ct)
            ?? throw new InteractiveDomainException("Tác vụ sinh hoạt động không tồn tại.", "NOT_FOUND");
        if (job.RequestedBy != actorId)
            throw new InteractiveDomainException("Không có quyền hủy tác vụ của quản lý khác.", "FORBIDDEN");
        if (job.Status is "COMPLETED" or "CANCELLED") return job;
        job.Status = "CANCELLED";
        job.ErrorCode = "CANCELLED_BY_ACADEMIC";
        job.ErrorMessage = "Tác vụ đã được Quản lý học thuật hủy.";
        job.CompletedAt = DateTime.UtcNow;
        job.LeaseOwner = null;
        job.LeaseExpiresAt = null;
        return await repo.SaveJobAsync(job, ct);
    }

    public async Task<InteractiveGenerationJobEntity> ProcessJobAsync(Guid jobId, CancellationToken ct)
    {
        await concurrencyGate.WaitAsync(ct);
        try
        {
            var job = await repo.GetJobAsync(jobId, ct)
                ?? throw new InteractiveDomainException("Tác vụ không tồn tại.", "NOT_FOUND");
            if (job.Status is "COMPLETED" or "CANCELLED") return job;

            var snapshot = await repo.GetSnapshotAsync(job.SnapshotId, ct);
            if (snapshot is null)
            {
                job.Status = "FAILED";
                job.ErrorCode = "SNAPSHOT_MISSING";
                job.ErrorMessage = "Không tìm thấy bản chụp CanonicalLesson đã lưu.";
                job.CompletedAt = DateTime.UtcNow;
                return await repo.SaveJobAsync(job, ct);
            }

            var plan = ActivityPlanner.Plan(snapshot);
            if (!plan.Supported)
            {
                job.Status = "BLOCKED";
                job.ErrorCode = "UNSUPPORTED_LESSON";
                job.ErrorMessage = plan.Reason;
                job.CompletedAt = DateTime.UtcNow;
                return await repo.SaveJobAsync(job, ct);
            }

            InteractiveActivitySpec? producedSpec = null;
            string? usedProvider = null;
            var usedFallback = false;
            int promptTokens = 0, completionTokens = 0;
            decimal estimatedCost = 0m;
            string? lastErrorCode = null;
            string? lastErrorMessage = null;

            var maxAttempts = Math.Max(1, job.MaxAttempts);
            for (var attempt = job.AttemptCount + 1; attempt <= maxAttempts; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                job.Status = "RUNNING";
                job.AttemptCount = attempt;
                job.StartedAt ??= DateTime.UtcNow;
                job.LeaseExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(15, options.LeaseDurationSeconds));
                await repo.SaveJobAsync(job, ct);

                InteractiveProviderResult providerResult;
                try
                {
                    providerResult = await provider.GenerateSpecAsync(snapshot, plan, options, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    providerResult = InteractiveProviderResult.Unavailable(DeepTutorClient.Redact(ex.Message), "PROVIDER_EXCEPTION");
                }

                if (providerResult.IsSuccess && providerResult.Spec is not null)
                {
                    if (providerResult.PromptTokens > options.MaxPromptTokens
                        || providerResult.CompletionTokens > options.MaxCompletionTokens
                        || providerResult.EstimatedCostUsd > options.MaxCostUsdPerJob)
                    {
                        lastErrorCode = "COST_OR_TOKEN_BUDGET_EXCEEDED";
                        lastErrorMessage = "Yêu cầu vượt trần token hoặc chi phí cho phép của Interactive Builder.";
                        break;
                    }
                    producedSpec = providerResult.Spec;
                    usedProvider = providerResult.ProviderName;
                    promptTokens = providerResult.PromptTokens;
                    completionTokens = providerResult.CompletionTokens;
                    estimatedCost = providerResult.EstimatedCostUsd;
                    break;
                }

                lastErrorCode = providerResult.ErrorCode ?? "PROVIDER_UNAVAILABLE";
                lastErrorMessage = DeepTutorClient.Redact(providerResult.ErrorMessage ?? "Nhà cung cấp AI không sẵn sàng.");
                if (!providerResult.IsTransientFailure || attempt >= maxAttempts) break;

                var delayMs = Math.Min(2000, options.RetryBaseDelayMs * (1 << (attempt - 1)));
                if (delayMs > 0) await Task.Delay(delayMs, ct);
            }

            if (producedSpec is null)
            {
                if (!options.FallbackToDeterministicTemplate)
                {
                    job.Status = "BLOCKED";
                    job.ErrorCode = lastErrorCode ?? "PROVIDER_UNAVAILABLE";
                    job.ErrorMessage = lastErrorMessage ?? "Nhà cung cấp AI không khả dụng và chế độ mẫu dự phòng đang tắt.";
                    job.CompletedAt = DateTime.UtcNow;
                    job.LeaseOwner = null;
                    job.LeaseExpiresAt = null;
                    return await repo.SaveJobAsync(job, ct);
                }

                producedSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(
                    snapshot, plan, options.GeneratorVersion, providerName: "deterministic-template-fallback", usedFallback: true);
                usedProvider = "deterministic-template-fallback";
                usedFallback = true;
            }

            // Force DRAFT state & validate strictly before persisting
            producedSpec = producedSpec with { State = "DRAFT" };
            var validation = ActivitySpecValidator.Validate(producedSpec, snapshot);
            if (!validation.IsMechanicallyAcceptable)
            {
                job.Status = "FAILED";
                job.ErrorCode = validation.Errors.FirstOrDefault()?.Code ?? "SPEC_VALIDATION_BLOCKED";
                job.ErrorMessage = string.Join(" | ", validation.Errors.Select(e => $"{e.Code}: {e.Message}").Take(4));
                job.CompletedAt = DateTime.UtcNow;
                job.LeaseOwner = null;
                job.LeaseExpiresAt = null;
                return await repo.SaveJobAsync(job, ct);
            }

            var existingActivities = await repo.ListActivitiesAsync(new InteractiveActivityFilter(
                AcademicOwnerId: snapshot.AcademicOwnerId,
                LessonContentId: snapshot.LessonContentId), ct);
            var existingActivity = existingActivities.FirstOrDefault(a => a.ActivityType == producedSpec.ActivityType);

            var now = DateTime.UtcNow;
            var specJson = JsonSerializer.Serialize(producedSpec, JsonOpts);
            var publicSpecJson = ActivitySpecValidator.StripHiddenAnswers(producedSpec);
            var validationJson = JsonSerializer.Serialize(validation, JsonOpts);

            InteractiveActivityEntity savedActivity;
            int versionNo;
            if (existingActivity is null)
            {
                versionNo = 1;
                savedActivity = await repo.SaveActivityAsync(new InteractiveActivityEntity
                {
                    Id = Guid.NewGuid(),
                    SnapshotId = snapshot.SnapshotId,
                    FlowId = snapshot.FlowId,
                    CurriculumVersionId = snapshot.CurriculumVersionId,
                    LessonContentId = snapshot.LessonContentId,
                    LessonVersion = snapshot.LessonVersion,
                    LessonHash = snapshot.LessonContentHash,
                    SubjectId = snapshot.SubjectId,
                    SubjectCode = snapshot.SubjectCode,
                    SubjectName = snapshot.SubjectName,
                    Grade = snapshot.Grade,
                    ActivityType = producedSpec.ActivityType,
                    SchemaVersion = producedSpec.SchemaVersion,
                    Title = producedSpec.Instructions.Title,
                    Status = "DRAFT",
                    ValidationState = validation.State,
                    CurrentVersionNo = versionNo,
                    IsStale = false,
                    StaleReason = null,
                    SkillIdsJson = JsonSerializer.Serialize(producedSpec.SkillIds, JsonOpts),
                    AcademicOwnerId = snapshot.AcademicOwnerId,
                    SchoolId = snapshot.SchoolId,
                    ExamTrackId = snapshot.ExamTrackId,
                    CreatedAt = now,
                    UpdatedAt = now
                }, ct);
            }
            else
            {
                versionNo = existingActivity.CurrentVersionNo + 1;
                existingActivity.SnapshotId = snapshot.SnapshotId;
                existingActivity.LessonVersion = snapshot.LessonVersion;
                existingActivity.LessonHash = snapshot.LessonContentHash;
                existingActivity.Title = producedSpec.Instructions.Title;
                existingActivity.Status = "DRAFT"; // Tái sinh luôn về DRAFT, không tự xuất bản
                existingActivity.ValidationState = validation.State;
                existingActivity.CurrentVersionNo = versionNo;
                existingActivity.IsStale = false;
                existingActivity.StaleReason = null;
                existingActivity.ApprovedBy = null;
                existingActivity.ApprovedAt = null;
                existingActivity.PublishedBy = null;
                existingActivity.PublishedAt = null;
                savedActivity = await repo.SaveActivityAsync(existingActivity, ct);
            }

            await repo.SaveVersionAsync(new InteractiveActivityVersionEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = savedActivity.Id,
                VersionNo = versionNo,
                SnapshotId = snapshot.SnapshotId,
                JobId = job.Id,
                SpecJson = specJson,
                PublicSpecJson = publicSpecJson,
                ValidationReportJson = validationJson,
                ChangeSummary = usedFallback
                    ? $"Sinh tự động bằng mẫu sư phạm an toàn ({plan.ActivityType}) vì LLM chưa khả dụng."
                    : $"Sinh tự động bởi Interactive Builder ({usedProvider}).",
                CreatedBy = job.RequestedBy,
                CreatedAt = now
            }, ct);

            job.Status = "COMPLETED";
            job.ProviderName = usedProvider;
            job.UsedFallbackTemplate = usedFallback;
            job.PromptTokens = promptTokens;
            job.CompletionTokens = completionTokens;
            job.EstimatedCostUsd = estimatedCost;
            job.ResultActivityId = savedActivity.Id;
            job.ErrorCode = null;
            job.ErrorMessage = null;
            job.CompletedAt = now;
            job.LeaseOwner = null;
            job.LeaseExpiresAt = null;
            return await repo.SaveJobAsync(job, ct);
        }
        finally
        {
            concurrencyGate.Release();
        }
    }

    public async Task<int> MarkActivitiesStaleForLessonAsync(Guid lessonContentId, string reason, CancellationToken ct)
    {
        var list = await repo.ListActivitiesAsync(new InteractiveActivityFilter(LessonContentId: lessonContentId), ct);
        var updated = 0;
        foreach (var act in list)
        {
            if (act.IsStale && act.Status == "STALE" && act.StaleReason == reason) continue;
            act.IsStale = true;
            act.Status = "STALE";
            act.StaleReason = reason;
            await repo.SaveActivityAsync(act, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = act.Id,
                VersionNo = act.CurrentVersionNo,
                ReviewerId = act.AcademicOwnerId,
                Decision = "MARK_STALE",
                Note = reason,
                CreatedAt = DateTime.UtcNow
            }, ct);
            updated++;
        }
        return updated;
    }
}

/// <summary>
/// Safe default LLM provider adapter for Interactive Builder.
/// Shares NineRouter configuration without mixing DeepTutor book-generation state, and degrades honestly to unavailable
/// when no key/endpoint is configured (letting InteractiveOutboxService choose fallback DRAFT or BLOCKED).
/// </summary>
public sealed class NineRouterInteractiveSpecProvider(NineRouterOptions nineRouter) : IInteractiveSpecProvider
{
    public string ProviderName => string.IsNullOrWhiteSpace(nineRouter.ComboModel) ? "ninerouter-unconfigured" : $"ninerouter:{nineRouter.ComboModel}";

    public Task<InteractiveProviderResult> GenerateSpecAsync(
        CanonicalLessonSnapshot snapshot,
        ActivityPlanDecision plan,
        InteractiveBuilderOptions options,
        CancellationToken ct)
    {
        var apiKey = Environment.GetEnvironmentVariable(nineRouter.ApiKeyEnv);
        if (string.IsNullOrWhiteSpace(nineRouter.BaseUrl) || string.IsNullOrWhiteSpace(apiKey))
        {
            return Task.FromResult(InteractiveProviderResult.Unavailable(
                "Chưa cấu hình khóa hoặc địa chỉ nhà cung cấp LLM cho Interactive Builder (môi trường cục bộ/offline).",
                "PROVIDER_NOT_CONFIGURED",
                transient: false));
        }

        // Trong chế độ an toàn mặc định, không tự gọi mạng ngoài nếu chưa được kích hoạt tường minh;
        // trả trạng thái không sẵn sàng để outbox áp dụng mẫu sư phạm xác định hoặc BLOCKED rõ ràng.
        return Task.FromResult(InteractiveProviderResult.Unavailable(
            "Gọi LLM trực tiếp bị khóa mặc định cho đến khi có cấu hình kiểm định QA được phép.",
            "LIVE_LLM_OPT_IN_REQUIRED",
            transient: false));
    }
}

/// <summary>Post-commit hook contract so BlueprintApply.Commit stays decoupled and never rolls back on Interactive Builder failures.</summary>
public interface IInteractiveApprovalHook
{
    Task OnFlowApprovedAsync(IReadOnlyList<ApprovedLessonSqlRecord> approvedLessons, CancellationToken ct);
    Task OnLessonSourceOrCitationsChangedAsync(IReadOnlyList<Guid> lessonContentIds, string reason, CancellationToken ct);
}

public sealed class InteractiveApprovalHook(InteractiveOutboxService outbox) : IInteractiveApprovalHook
{
    public async Task OnFlowApprovedAsync(IReadOnlyList<ApprovedLessonSqlRecord> approvedLessons, CancellationToken ct)
    {
        foreach (var record in approvedLessons)
        {
            try
            {
                var snapshot = CanonicalLessonAdapter.CreateSnapshot(record);
                await outbox.EnqueueAfterApprovalAsync(snapshot, record.AcademicOwnerId, ct);
            }
            catch
            {
                // Tuyệt đối không ném lỗi ngược lại để làm hỏng giao dịch duyệt đã commit của Academic Manager.
            }
        }
    }

    public async Task OnLessonSourceOrCitationsChangedAsync(IReadOnlyList<Guid> lessonContentIds, string reason, CancellationToken ct)
    {
        foreach (var id in lessonContentIds)
        {
            try
            {
                await outbox.MarkActivitiesStaleForLessonAsync(id, reason, ct);
            }
            catch
            {
                // Best-effort post-commit notification.
            }
        }
    }
}

/// <summary>Hosted background worker draining queued outbox jobs with bounded concurrency and restart lease recovery.</summary>
public sealed class InteractiveBuilderBackgroundService(
    IServiceScopeFactory scopeFactory,
    InteractiveBuilderOptions options) : BackgroundService
{
    private readonly string workerId = $"tpai-interactive-worker-{Environment.MachineName}-{Guid.NewGuid():N}"[..48];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var repo = scope.ServiceProvider.GetRequiredService<IInteractiveActivityRepository>();
                if (repo is SqlInteractiveActivityRepository sqlRepo && !await sqlRepo.IsSchemaAvailableAsync(stoppingToken))
                {
                    await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
                    continue;
                }

                var outbox = scope.ServiceProvider.GetRequiredService<InteractiveOutboxService>();
                var claimed = await repo.ClaimDueJobsAsync(
                    workerId,
                    Math.Max(1, options.MaxConcurrentJobs),
                    TimeSpan.FromSeconds(Math.Max(30, options.LeaseDurationSeconds)),
                    stoppingToken);

                if (claimed.Count > 0)
                {
                    var tasks = claimed.Select(job => outbox.ProcessJobAsync(job.Id, stoppingToken));
                    await Task.WhenAll(tasks);
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // Giữ worker sống sót qua lỗi DB/mạng tạm thời; job còn trong outbox sẽ tự phục hồi sau khi hết lease.
            }

            try { await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
