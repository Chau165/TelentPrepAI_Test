namespace TPAI.Module.ExamReadiness.Interactive.Infrastructure;

public sealed class CanonicalLessonSnapshotEntity
{
    public Guid Id { get; set; }
    public Guid FlowId { get; set; }
    public int FlowRevision { get; set; }
    public Guid AcademicOwnerId { get; set; }
    public Guid SchoolId { get; set; }
    public Guid ExamTrackId { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public Guid CurriculumUnitId { get; set; }
    public Guid LessonContentId { get; set; }
    public int LessonVersion { get; set; }
    public string LessonTitle { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public string SubjectCode { get; set; } = null!;
    public string SubjectName { get; set; } = null!;
    public byte Grade { get; set; }
    public string Locale { get; set; } = null!;
    public Guid? DomainId { get; set; }
    public string DomainName { get; set; } = null!;
    public Guid? TopicId { get; set; }
    public string TopicName { get; set; } = null!;
    public string SkillIdsJson { get; set; } = null!;
    public string TaxonomyConfidence { get; set; } = null!;
    public bool RequiresSkillConfirmation { get; set; }
    public string SourceFileHash { get; set; } = null!;
    public string LessonContentHash { get; set; } = null!;
    public string ProvenanceJson { get; set; } = null!;
    public string SnapshotJson { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public sealed class InteractiveGenerationJobEntity
{
    public Guid Id { get; set; }
    public string DeduplicationKey { get; set; } = null!;
    public Guid SnapshotId { get; set; }
    public Guid FlowId { get; set; }
    public Guid LessonContentId { get; set; }
    public string SchemaVersion { get; set; } = null!;
    public string GeneratorVersion { get; set; } = null!;
    public string TriggerKind { get; set; } = null!;
    public string Status { get; set; } = null!;
    public int AttemptCount { get; set; }
    public int MaxAttempts { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTime? LeaseExpiresAt { get; set; }
    public string? ProviderName { get; set; }
    public bool UsedFallbackTemplate { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public Guid? ResultActivityId { get; set; }
    public Guid RequestedBy { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class InteractiveActivityEntity
{
    public Guid Id { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid FlowId { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public Guid LessonContentId { get; set; }
    public int LessonVersion { get; set; }
    public string LessonHash { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public string SubjectCode { get; set; } = null!;
    public string SubjectName { get; set; } = null!;
    public byte Grade { get; set; }
    public string ActivityType { get; set; } = null!;
    public string SchemaVersion { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string ValidationState { get; set; } = null!;
    public int CurrentVersionNo { get; set; }
    public bool IsStale { get; set; }
    public string? StaleReason { get; set; }
    public string SkillIdsJson { get; set; } = null!;
    public Guid AcademicOwnerId { get; set; }
    public Guid SchoolId { get; set; }
    public Guid ExamTrackId { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class InteractiveActivityVersionEntity
{
    public Guid Id { get; set; }
    public Guid ActivityId { get; set; }
    public int VersionNo { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid? JobId { get; set; }
    public string SpecJson { get; set; } = null!;
    public string PublicSpecJson { get; set; } = null!;
    public string ValidationReportJson { get; set; } = null!;
    public string ChangeSummary { get; set; } = null!;
    public Guid CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class InteractiveActivityReviewEntity
{
    public Guid Id { get; set; }
    public Guid ActivityId { get; set; }
    public int VersionNo { get; set; }
    public Guid ReviewerId { get; set; }
    public string Decision { get; set; } = null!;
    public string Note { get; set; } = null!;
    public string? EvidenceJson { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class InteractiveActivityAttemptEntity
{
    public Guid Id { get; set; }
    public string IdempotencyKey { get; set; } = null!;
    public Guid ActivityId { get; set; }
    public int ActivityVersionNo { get; set; }
    public Guid StudentId { get; set; }
    public Guid? LearningSessionId { get; set; }
    public string SkillIdsJson { get; set; } = null!;
    public string SubmittedPayloadJson { get; set; } = null!;
    public string GradingResultJson { get; set; } = null!;
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public bool IsPassed { get; set; }
    public int AttemptNo { get; set; }
    public string? EvidenceRecordIdsJson { get; set; }
    public DateTime SubmittedAt { get; set; }
}
