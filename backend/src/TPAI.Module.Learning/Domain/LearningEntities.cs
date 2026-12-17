namespace TPAI.Module.Learning.Domain;

public sealed class Subject
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public bool IsActive { get; set; }
}

public sealed class KnowledgeDomain
{
    public Guid Id { get; set; }
    public Guid SubjectId { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
}

public sealed class KnowledgeTopic
{
    public Guid Id { get; set; }
    public Guid DomainId { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
}

public sealed class Skill
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public Guid TopicId { get; set; }
    public string? LearningObjective { get; set; }
    public byte GradeLevel { get; set; }
    public string? Description { get; set; }
    public byte DifficultyTier { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class SkillPrerequisite
{
    public Guid Id { get; set; }
    public Guid SkillId { get; set; }
    public Guid PrerequisiteSkillId { get; set; }
    public decimal MinMasteryThreshold { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class LearningPlan
{
    public Guid Id { get; set; }
    public Guid StudentTargetId { get; set; }
    public Guid? CurriculumVersionId { get; set; }
    public int VersionNo { get; set; }
    public int WeeklyGoalMinutes { get; set; }
    public Guid? CurrentFocusSkillId { get; set; }
    public string ApprovalStatus { get; set; } = null!;
    public Guid? ApprovedByTeacherId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string Status { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class LearningPlanItem
{
    public Guid Id { get; set; }
    public Guid LearningPlanId { get; set; }
    public Guid? CurriculumUnitId { get; set; }
    public Guid SkillId { get; set; }
    public string? TitleOverride { get; set; }
    public int SequenceNo { get; set; }
    public byte Priority { get; set; }
    public DateOnly? ScheduledDate { get; set; }
    public int? EstimatedMinutes { get; set; }
    public string Status { get; set; } = null!;
    public DateTime? CompletedAt { get; set; }
}

public sealed class LearningSession
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid? LearningPlanItemId { get; set; }
    public string LearningMode { get; set; } = null!;
    public string Status { get; set; } = null!;
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

public sealed class MasteryRecord
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid SkillId { get; set; }
    public decimal MasteryScore { get; set; }
    public string VerificationStatus { get; set; } = null!;
    public Guid? VerifiedByTeacherId { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public int ConsecutiveFailures { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class EvidenceRecord
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid SkillId { get; set; }
    public Guid? LearnerResponseId { get; set; }
    public Guid? LearningSessionId { get; set; }
    public string EvidenceKind { get; set; } = null!;
    public decimal ScoreDelta { get; set; }
    public decimal? ConfidencePercent { get; set; }
    public DateTime RecordedAt { get; set; }
}

public sealed class AiConversation
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid? QuestionId { get; set; }
    public Guid? SkillId { get; set; }
    public Guid? LearningSessionId { get; set; }
    public int CurrentStepIndex { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class AiMessage
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public int SequenceNo { get; set; }
    public string Sender { get; set; } = null!;
    public string Content { get; set; } = null!;
    public string? AttachmentMetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class AiUsageLog
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public string ProviderModel { get; set; } = null!;
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int LatencyMs { get; set; }
    public long? EstimatedCostVnd { get; set; }
    public bool UsedFallback { get; set; }
    public string? FallbackReason { get; set; }
    public DateTime CreatedAt { get; set; }
}
