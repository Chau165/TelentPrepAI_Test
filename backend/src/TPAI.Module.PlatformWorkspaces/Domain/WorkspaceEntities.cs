namespace TPAI.Module.PlatformWorkspaces.Domain;

public sealed class User
{
    public Guid Id { get; set; }
    public string? Email { get; set; }
    public string? Username { get; set; }
    public string? PasswordHash { get; set; }
    public string FullName { get; set; } = null!;
    public string? Phone { get; set; }
    public string AccountStatus { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class Role
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public bool IsActive { get; set; }
}

public sealed class UserRole
{
    public Guid UserId { get; set; }
    public Guid RoleId { get; set; }
    public Guid? AssignedBy { get; set; }
    public DateTime AssignedAt { get; set; }
}

public sealed class Permission
{
    public Guid Id { get; set; }
    public string Code { get; set; } = null!;
    public string Description { get; set; } = null!;
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
}

public sealed class GuardianLink
{
    public Guid Id { get; set; }
    public Guid ParentId { get; set; }
    public Guid StudentId { get; set; }
    public Guid? InitiatedBy { get; set; }
    public string Relationship { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string? InvitationCodeHash { get; set; }
    public DateTime? InvitationExpiresAt { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class GuardianConsent
{
    public Guid Id { get; set; }
    public Guid GuardianLinkId { get; set; }
    public string ConsentType { get; set; } = null!;
    public string PolicyVersion { get; set; } = null!;
    public bool IsGranted { get; set; }
    public DateTime? GrantedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class StaffAssignment
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid StaffId { get; set; }
    public string StaffRole { get; set; } = null!;
    public Guid? ExamComponentId { get; set; }
    public bool IsPrimary { get; set; }
    public DateTime AssignedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}

public sealed class HandoffAlert
{
    public Guid Id { get; set; }
    public Guid StudentId { get; set; }
    public Guid? AssignedStaffId { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public Guid? SkillId { get; set; }
    public Guid? EvidenceRecordId { get; set; }
    public string AlertType { get; set; } = null!;
    public string Severity { get; set; } = null!;
    public string Status { get; set; } = null!;
    public string Summary { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
}

public sealed class HandoffDecisionLog
{
    public Guid Id { get; set; }
    public Guid AlertId { get; set; }
    public Guid ActorId { get; set; }
    public string Decision { get; set; } = null!;
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class SessionNote
{
    public Guid Id { get; set; }
    public Guid? BookingId { get; set; }
    public Guid? LearningSessionId { get; set; }
    public Guid? AlertId { get; set; }
    public Guid AuthorId { get; set; }
    public Guid StudentId { get; set; }
    public string NoteType { get; set; } = null!;
    public string Content { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public sealed class WeeklyReport
{
    public Guid Id { get; set; }
    public Guid GuardianLinkId { get; set; }
    public Guid? StudentTargetId { get; set; }
    public DateOnly ReportWeekStart { get; set; }
    public DateOnly ReportWeekEnd { get; set; }
    public string ReportJson { get; set; } = null!;
    public DateTime GeneratedAt { get; set; }
    public DateTime? SentAt { get; set; }
}

public sealed class Notification
{
    public Guid Id { get; set; }
    public Guid RecipientId { get; set; }
    public string Channel { get; set; } = null!;
    public string Title { get; set; } = null!;
    public string Body { get; set; } = null!;
    public bool IsRead { get; set; }
    public DateTime SentAt { get; set; }
}

public sealed class AuditLog
{
    public Guid Id { get; set; }
    public Guid? ActorId { get; set; }
    public string Action { get; set; } = null!;
    public string EntityType { get; set; } = null!;
    public Guid? EntityId { get; set; }
    public string MetadataJson { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public sealed class SystemSetting
{
    public string SettingKey { get; set; } = null!;
    public string ValueJson { get; set; } = null!;
    public Guid? UpdatedBy { get; set; }
    public DateTime UpdatedAt { get; set; }
}
