namespace TPAI.Module.ExamReadiness.Domain;

public sealed class AdmissionRuleSet
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public int VersionNo { get; set; }
    public short AcademicYear { get; set; }
    public string ScopeType { get; set; } = null!;
    public string? ProvinceCode { get; set; }
    public string? TargetSchoolName { get; set; }
    public string? SourceReference { get; set; }
    public string BlueprintSourceType { get; set; } = "UNSPECIFIED";
    public string? BlueprintSourceEvidence { get; set; }
    public string BlueprintSourceDecision { get; set; } = "UNVERIFIED";
    public Guid? BlueprintSourceReviewedBy { get; set; }
    public DateTime? BlueprintSourceReviewedAt { get; set; }
    public string? BlueprintSourceReviewNote { get; set; }
    public string? ReadinessLevelsJson { get; set; }
    public string Status { get; set; } = null!;
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public bool IsPilot { get; set; }
    public DateTime? PublishedAt { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ExamTrack
{
    public Guid Id { get; set; }
    public Guid RuleSetId { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string? TargetSchoolGroup { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    // Kept only so older test fixtures can be compiled while the V3 contract
    // removes the physical column. EF intentionally ignores this compatibility
    // member.
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public Guid? CurriculumVersionId { get; set; }
}

public sealed class ExamComponent
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public Guid SubjectId { get; set; }
    public string AuthorityScope { get; set; } = "UNSPECIFIED";
    public string AuthorityName { get; set; } = "UNSPECIFIED";
    public string ExamType { get; set; } = "COMMON";
    public string ExamVersion { get; set; } = "1";
    public decimal MaxScore { get; set; }
    public short? DurationMinutes { get; set; }
    public int? QuestionCount { get; set; }
    public string? ExamFormatJson { get; set; }
    public bool IsActive { get; set; }

    // Legacy fixture compatibility; track-specific values now belong to
    // ExamTrackComponent and these members are not part of the EF model.
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public Guid? ExamTrackId { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal Weight { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public int DisplayOrder { get; set; }
}

public sealed class ExamTrackComponent
{
    public Guid Id { get; set; }
    public Guid ExamTrackId { get; set; }
    public Guid ExamComponentId { get; set; }
    public decimal Weight { get; set; }
    public bool IsRequired { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ExamComponentCurriculum
{
    public Guid Id { get; set; }
    public Guid ExamComponentId { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class PastExamPaper
{
    public Guid Id { get; set; }
    public Guid ComponentId { get; set; }
    public short ExamYear { get; set; }
    public string? SessionCode { get; set; }
    public string? PaperCode { get; set; }
    public string? AuthorityName { get; set; }
    public string? ExamVersion { get; set; }
    public Guid? SourceMaterialId { get; set; }
    public string? SourceCitation { get; set; }
    public string? ProvenanceJson { get; set; }
    public string ApprovalStatus { get; set; } = "DRAFT";
    public DateTime CreatedAt { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public Guid? OfferingId { get; set; }
}

public sealed class LearnerAdmissionTarget
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid ExamTrackId { get; set; }
    public string? SchoolName { get; set; }
    public DateOnly? PlannedExamDate { get; set; }
    public bool IsCurrent { get; set; }
    public DateTime ChosenAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

public sealed class ExamComponentSkill
{
    public Guid Id { get; set; }
    public Guid ExamComponentId { get; set; }
    public Guid SkillId { get; set; }
    public decimal PriorityWeight { get; set; }
    public bool IsRequired { get; set; }
}

public sealed class CurriculumVersion
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Name { get; set; } = null!;
    public int VersionNo { get; set; }
    public string Status { get; set; } = null!;
    public Guid? CreatedBy { get; set; }
    public Guid? PublishedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class CurriculumUnit
{
    public Guid Id { get; set; }
    public Guid CurriculumVersionId { get; set; }
    public Guid? ParentUnitId { get; set; }
    public Guid? SkillId { get; set; }
    public string UnitType { get; set; } = null!;
    public string Title { get; set; } = null!;
    public int SortOrder { get; set; }
    public int? EstimatedMinutes { get; set; }
    public bool IsActive { get; set; }
}

public sealed class LearningMaterial
{
    public Guid Id { get; set; }
    public Guid? CurriculumUnitId { get; set; }
    public Guid? SkillId { get; set; }
    public Guid UploadedBy { get; set; }
    public string Title { get; set; } = null!;
    public string MaterialType { get; set; } = null!;
    public string StorageUri { get; set; } = null!;
    public string? SourceCitation { get; set; }
    public string ApprovalStatus { get; set; } = null!;
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class LessonContent
{
    public Guid Id { get; set; }
    public Guid CurriculumUnitId { get; set; }
    public Guid? SourceMaterialId { get; set; }
    public string ContentType { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string? ContentJson { get; set; }
    public string? MediaUri { get; set; }
    public int VersionNo { get; set; }
    public string ApprovalStatus { get; set; } = null!;
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Question
{
    public Guid Id { get; set; }
    public Guid SkillId { get; set; }
    public Guid? SourceMaterialId { get; set; }
    public string? QuestionCode { get; set; }
    public string OriginType { get; set; } = null!;
    public string QuestionType { get; set; } = null!;
    public byte Difficulty { get; set; }
    public string PromptLatex { get; set; } = null!;
    public string AnswerKeyJson { get; set; } = null!;
    public string? RubricJson { get; set; }
    public string? StaticHintLatex { get; set; }
    public int VersionNo { get; set; }
    public string ApprovalStatus { get; set; } = null!;
    public Guid? CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class QuestionStep
{
    public Guid Id { get; set; }
    public Guid QuestionId { get; set; }
    public int StepNo { get; set; }
    public string PromptLatex { get; set; } = null!;
    public string AnswerKeyJson { get; set; } = null!;
    public decimal MaxPoints { get; set; }
}

public sealed class AssessmentTemplate
{
    public Guid Id { get; set; }
    public Guid ExamTrackId { get; set; }
    public string Title { get; set; } = null!;
    public string AssessmentType { get; set; } = null!;
    public short? DurationMinutes { get; set; }
    public string? BlueprintJson { get; set; }
    public int VersionNo { get; set; }
    public string Status { get; set; } = null!;
    public Guid? ApprovedBy { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class Assessment
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid TemplateId { get; set; }
    public string Status { get; set; } = null!;
    public DateTime StartedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? GradedAt { get; set; }
    public decimal? TotalScore { get; set; }
}

public sealed class AssessmentItem
{
    public Guid Id { get; set; }
    public Guid AssessmentId { get; set; }
    public Guid QuestionId { get; set; }
    public int QuestionOrder { get; set; }
    public decimal MaxPoints { get; set; }
}

public sealed class LearnerResponse
{
    public Guid Id { get; set; }
    public Guid? AssessmentItemId { get; set; }
    public Guid? LearningSessionId { get; set; }
    public Guid? PracticeQuestionId { get; set; }
    public Guid? QuestionStepId { get; set; }
    public int AttemptNo { get; set; }
    public string SubmittedAnswerJson { get; set; } = null!;
    public string? AttachmentsJson { get; set; }
    public bool? IsCorrect { get; set; }
    public decimal? AwardedScore { get; set; }
    public string GradingStatus { get; set; } = null!;
    public string? GradingFeedbackJson { get; set; }
    public bool AiHintUsed { get; set; }
    public Guid? GradedByTeacherId { get; set; }
    public DateTime RespondedAt { get; set; }
    public DateTime? GradedAt { get; set; }
}

public sealed class ReadinessSnapshot
{
    public Guid Id { get; set; }
    public Guid StudentTargetId { get; set; }
    public Guid? AssessmentId { get; set; }
    public decimal ReadinessScore { get; set; }
    public decimal? ConfidencePercent { get; set; }
    public int ActiveComponentsCount { get; set; }
    public int TotalComponentsCount { get; set; }
    public bool IsPilotNormalized { get; set; }
    public string Label { get; set; } = null!;
    public string BreakdownJson { get; set; } = null!;
    public string FormulaVersion { get; set; } = null!;
    public DateTime CalculatedAt { get; set; }
}
