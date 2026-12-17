using Microsoft.EntityFrameworkCore;
using TPAI.Module.PlatformWorkspaces.Domain;

namespace TPAI.Module.PlatformWorkspaces.Infrastructure;

/// <summary>Read-only schema synchronization context. SQL Server DDL remains authoritative.</summary>
public sealed class PlatformWorkspacesDbContext(DbContextOptions<PlatformWorkspacesDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Conventions.Remove(typeof(Microsoft.EntityFrameworkCore.Metadata.Conventions.ForeignKeyIndexConvention));

    private static readonly IReadOnlyDictionary<string, HashSet<string>> IndexNames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["users"] = new(StringComparer.Ordinal) { "UX_users_email", "UX_users_username" },
        ["roles"] = new(StringComparer.Ordinal) { "UQ_roles_code" },
        ["user_roles"] = new(StringComparer.Ordinal) { "IX_user_roles_role" },
        ["permissions"] = new(StringComparer.Ordinal) { "UQ_permissions_code" },
        ["role_permissions"] = new(StringComparer.Ordinal) { "IX_role_permissions_permission" },
        ["guardian_links"] = new(StringComparer.Ordinal) { "IX_guardian_links_parent_status", "IX_guardian_links_student_status", "UQ_guardian_links_pair" },
        ["guardian_consents"] = new(StringComparer.Ordinal) { "IX_guardian_consents_link", "UQ_guardian_consent_version" },
        ["staff_assignments"] = new(StringComparer.Ordinal) { "UX_primary_supporter_student", "UX_primary_teacher_student_component" },
        ["handoff_alerts"] = new(StringComparer.Ordinal) { "IX_alerts_staff_status" },
        ["weekly_reports"] = new(StringComparer.Ordinal) { "UQ_report_guardian_week" },
        ["notifications"] = new(StringComparer.Ordinal) { "IX_notifications_unread" },
        ["audit_logs"] = new(StringComparer.Ordinal) { "IX_audit_entity_time" }
    };

    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<GuardianLink> GuardianLinks => Set<GuardianLink>();
    public DbSet<GuardianConsent> GuardianConsents => Set<GuardianConsent>();
    public DbSet<StaffAssignment> StaffAssignments => Set<StaffAssignment>();
    public DbSet<HandoffAlert> HandoffAlerts => Set<HandoffAlert>();
    public DbSet<HandoffDecisionLog> HandoffDecisionLogs => Set<HandoffDecisionLog>();
    public DbSet<SessionNote> SessionNotes => Set<SessionNote>();
    public DbSet<WeeklyReport> WeeklyReports => Set<WeeklyReport>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PlatformWorkspacesDbContext).Assembly);
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            var allowed = table is not null && IndexNames.TryGetValue(table, out var names) ? names : [];
            foreach (var index in entity.GetIndexes().Where(index => !allowed.Contains(index.GetDatabaseName() ?? string.Empty)).ToArray())
                entity.RemoveIndex(index);
        }
    }
}
