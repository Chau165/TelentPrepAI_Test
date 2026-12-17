using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TPAI.Module.PlatformWorkspaces.Domain;

namespace TPAI.Module.PlatformWorkspaces.Infrastructure;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_users_contact", @"([email] IS NOT NULL OR [username] IS NOT NULL)");
            table.HasCheckConstraint("CK_users_credentials", @"([account_status]='INVITED' OR [password_hash] IS NOT NULL)");
            table.HasCheckConstraint("CK_users_status", @"([account_status]='DISABLED' OR [account_status]='SUSPENDED' OR [account_status]='ACTIVE' OR [account_status]='INVITED')");
        });
        builder.HasKey(x => x.Id).HasName("PK_users");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Email).HasColumnName("email").HasColumnType("nvarchar(255)").IsRequired(false);
        builder.Property(x => x.Email).HasMaxLength(255).IsUnicode(true);
        builder.Property(x => x.Username).HasColumnName("username").HasColumnType("nvarchar(100)").IsRequired(false);
        builder.Property(x => x.Username).HasMaxLength(100).IsUnicode(true);
        builder.Property(x => x.PasswordHash).HasColumnName("password_hash").HasColumnType("nvarchar(400)").IsRequired(false);
        builder.Property(x => x.PasswordHash).HasMaxLength(400).IsUnicode(true);
        builder.Property(x => x.FullName).HasColumnName("full_name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.FullName).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.Phone).HasColumnName("phone").HasColumnType("nvarchar(32)").IsRequired(false);
        builder.Property(x => x.Phone).HasMaxLength(32).IsUnicode(true);
        builder.Property(x => x.AccountStatus).HasColumnName("account_status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.AccountStatus).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.AccountStatus).HasDefaultValueSql(@"('ACTIVE')");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "Email" }).HasDatabaseName("UX_users_email").IsUnique().HasFilter(@"([email] IS NOT NULL)");
        builder.HasIndex(new[] { "Username" }).HasDatabaseName("UX_users_username").IsUnique().HasFilter(@"([username] IS NOT NULL)");
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UX_users_email", "UX_users_username" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("roles", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_roles");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(40)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(40).IsUnicode(false);
        builder.Property(x => x.DisplayName).HasColumnName("display_name").HasColumnType("nvarchar(150)").IsRequired(true);
        builder.Property(x => x.DisplayName).HasMaxLength(150).IsUnicode(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_roles_code").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_roles_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => new { x.UserId, x.RoleId }).HasName("PK_user_roles");
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.RoleId).HasColumnName("role_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AssignedBy).HasColumnName("assigned_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.AssignedAt).HasColumnName("assigned_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.AssignedAt).HasPrecision(3);
        builder.Property(x => x.AssignedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "RoleId", "UserId" }).HasDatabaseName("IX_user_roles_role");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedBy).HasPrincipalKey(x => x.Id).HasConstraintName("FK__user_role__assig__33D4B598").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__user_role__role___32E0915F").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__user_role__user___31EC6D26").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_user_roles_role" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("permissions", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_permissions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(100)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(100).IsUnicode(false);
        builder.Property(x => x.Description).HasColumnName("description").HasColumnType("nvarchar(300)").IsRequired(true);
        builder.Property(x => x.Description).HasMaxLength(300).IsUnicode(true);
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_permissions_code").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_permissions_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("role_permissions", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => new { x.RoleId, x.PermissionId }).HasName("PK_role_permissions");
        builder.Property(x => x.RoleId).HasColumnName("role_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.PermissionId).HasColumnName("permission_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.HasIndex(new[] { "PermissionId", "RoleId" }).HasDatabaseName("IX_role_permissions_permission");
        builder.HasOne<Permission>().WithMany().HasForeignKey(x => x.PermissionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__role_perm__permi__3C69FB99").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Role>().WithMany().HasForeignKey(x => x.RoleId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__role_perm__role___3B75D760").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_role_permissions_permission" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class GuardianLinkConfiguration : IEntityTypeConfiguration<GuardianLink>
{
    public void Configure(EntityTypeBuilder<GuardianLink> builder)
    {
        builder.ToTable("guardian_links", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_guardian_links_distinct", @"([parent_id]<>[student_id])");
            table.HasCheckConstraint("CK_guardian_links_status", @"([status]='REVOKED' OR [status]='ACTIVE' OR [status]='PENDING')");
        });
        builder.HasKey(x => x.Id).HasName("PK_guardian_links");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ParentId).HasColumnName("parent_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.InitiatedBy).HasColumnName("initiated_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.Relationship).HasColumnName("relationship").HasColumnType("nvarchar(64)").IsRequired(true);
        builder.Property(x => x.Relationship).HasMaxLength(64).IsUnicode(true);
        builder.Property(x => x.Relationship).HasDefaultValueSql(@"(N'PARENT')");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('PENDING')");
        builder.Property(x => x.InvitationCodeHash).HasColumnName("invitation_code_hash").HasColumnType("nvarchar(200)").IsRequired(false);
        builder.Property(x => x.InvitationCodeHash).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.InvitationExpiresAt).HasColumnName("invitation_expires_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.InvitationExpiresAt).HasPrecision(3);
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasPrecision(3);
        builder.Property(x => x.RevokedAt).HasColumnName("revoked_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.RevokedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ParentId", "StudentId" }).HasDatabaseName("UQ_guardian_links_pair").IsUnique();
        builder.HasIndex(new[] { "ParentId", "Status" }).HasDatabaseName("IX_guardian_links_parent_status");
        builder.HasIndex(new[] { "StudentId", "Status" }).HasDatabaseName("IX_guardian_links_student_status");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.InitiatedBy).HasPrincipalKey(x => x.Id).HasConstraintName("FK__guardian___initi__4316F928").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ParentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__guardian___paren__412EB0B6").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StudentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__guardian___stude__4222D4EF").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_guardian_links_parent_status", "IX_guardian_links_student_status", "UQ_guardian_links_pair" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class GuardianConsentConfiguration : IEntityTypeConfiguration<GuardianConsent>
{
    public void Configure(EntityTypeBuilder<GuardianConsent> builder)
    {
        builder.ToTable("guardian_consents", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_guardian_consents");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.GuardianLinkId).HasColumnName("guardian_link_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ConsentType).HasColumnName("consent_type").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.ConsentType).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.PolicyVersion).HasColumnName("policy_version").HasColumnType("varchar(32)").IsRequired(true);
        builder.Property(x => x.PolicyVersion).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.PolicyVersion).HasDefaultValueSql(@"('v1')");
        builder.Property(x => x.IsGranted).HasColumnName("is_granted").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsGranted).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.GrantedAt).HasColumnName("granted_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.GrantedAt).HasPrecision(3);
        builder.Property(x => x.RevokedAt).HasColumnName("revoked_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.RevokedAt).HasPrecision(3);
        builder.Property(x => x.IpAddress).HasColumnName("ip_address").HasColumnType("varchar(64)").IsRequired(false);
        builder.Property(x => x.IpAddress).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "GuardianLinkId", "ConsentType", "PolicyVersion" }).HasDatabaseName("UQ_guardian_consent_version").IsUnique();
        builder.HasIndex(new[] { "GuardianLinkId", "ConsentType" }).HasDatabaseName("IX_guardian_consents_link");
        builder.HasOne<GuardianLink>().WithMany().HasForeignKey(x => x.GuardianLinkId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__guardian___guard__4CA06362").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_guardian_consents_link", "UQ_guardian_consent_version" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class StaffAssignmentConfiguration : IEntityTypeConfiguration<StaffAssignment>
{
    public void Configure(EntityTypeBuilder<StaffAssignment> builder)
    {
        builder.ToTable("staff_assignments", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_staff_dates", @"([ended_at] IS NULL OR [ended_at]>=[assigned_at])");
            table.HasCheckConstraint("CK_staff_component", @"([staff_role]='SUPPORTER' AND [exam_component_id] IS NULL OR [staff_role]='TEACHER' AND [exam_component_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_staff_role", @"([staff_role]='TEACHER' OR [staff_role]='SUPPORTER')");
        });
        builder.HasKey(x => x.Id).HasName("PK_staff_assignments");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StaffId).HasColumnName("staff_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StaffRole).HasColumnName("staff_role").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.StaffRole).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ExamComponentId).HasColumnName("exam_component_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.IsPrimary).HasColumnName("is_primary").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsPrimary).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.AssignedAt).HasColumnName("assigned_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.AssignedAt).HasPrecision(3);
        builder.Property(x => x.AssignedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.EndedAt).HasColumnName("ended_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.EndedAt).HasPrecision(3);
        builder.HasIndex(new[] { "StudentId", "ExamComponentId" }).HasDatabaseName("UX_primary_teacher_student_component").IsUnique().HasFilter(@"([staff_role]='TEACHER' AND [is_primary]=(1) AND [ended_at] IS NULL)");
        builder.HasIndex(new[] { "StudentId" }).HasDatabaseName("UX_primary_supporter_student").IsUnique().HasFilter(@"([staff_role]='SUPPORTER' AND [is_primary]=(1) AND [ended_at] IS NULL)");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StaffId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__staff_ass__staff__1D114BD1").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StudentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__staff_ass__stude__1C1D2798").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UX_primary_supporter_student", "UX_primary_teacher_student_component" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class HandoffAlertConfiguration : IEntityTypeConfiguration<HandoffAlert>
{
    public void Configure(EntityTypeBuilder<HandoffAlert> builder)
    {
        builder.ToTable("handoff_alerts", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_alert_severity", @"([severity]='CRITICAL' OR [severity]='HIGH' OR [severity]='MEDIUM' OR [severity]='LOW')");
            table.HasCheckConstraint("CK_alert_status", @"([status]='DISMISSED' OR [status]='RESOLVED' OR [status]='ACKNOWLEDGED' OR [status]='OPEN')");
        });
        builder.HasKey(x => x.Id).HasName("PK_handoff_alerts");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AssignedStaffId).HasColumnName("assigned_staff_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.RequestedByUserId).HasColumnName("requested_by_user_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.EvidenceRecordId).HasColumnName("evidence_record_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.AlertType).HasColumnName("alert_type").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.AlertType).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Severity).HasColumnName("severity").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Severity).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Severity).HasDefaultValueSql(@"('MEDIUM')");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('OPEN')");
        builder.Property(x => x.Summary).HasColumnName("summary").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.ResolvedAt).HasColumnName("resolved_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ResolvedAt).HasPrecision(3);
        builder.HasIndex(new[] { "AssignedStaffId", "Status", "CreatedAt" }).HasDatabaseName("IX_alerts_staff_status").IsDescending(new[] { false, false, true });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AssignedStaffId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__handoff_a__assig__278EDA44").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RequestedByUserId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__handoff_a__reque__2882FE7D").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StudentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__handoff_a__stude__269AB60B").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_alerts_staff_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class HandoffDecisionLogConfiguration : IEntityTypeConfiguration<HandoffDecisionLog>
{
    public void Configure(EntityTypeBuilder<HandoffDecisionLog> builder)
    {
        builder.ToTable("handoff_decision_logs", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_decision_type", @"([decision]='ESCALATE' OR [decision]='RESOLVE' OR [decision]='REJECT' OR [decision]='REVISE' OR [decision]='ACCEPT' OR [decision]='ACKNOWLEDGE')");
        });
        builder.HasKey(x => x.Id).HasName("PK_handoff_decisions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.AlertId).HasColumnName("alert_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ActorId).HasColumnName("actor_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Decision).HasColumnName("decision").HasColumnType("varchar(32)").IsRequired(true);
        builder.Property(x => x.Decision).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.Notes).HasColumnName("notes").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__handoff_d__actor__33F4B129").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<HandoffAlert>().WithMany().HasForeignKey(x => x.AlertId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__handoff_d__alert__33008CF0").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) {  };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SessionNoteConfiguration : IEntityTypeConfiguration<SessionNote>
{
    public void Configure(EntityTypeBuilder<SessionNote> builder)
    {
        builder.ToTable("session_notes", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_notes_context", @"([booking_id] IS NOT NULL OR [learning_session_id] IS NOT NULL OR [alert_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_notes_type", @"([note_type]='TEACHER_FEEDBACK' OR [note_type]='BEHAVIOR' OR [note_type]='HOMEWORK' OR [note_type]='PROGRESS')");
        });
        builder.HasKey(x => x.Id).HasName("PK_session_notes");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.BookingId).HasColumnName("booking_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.LearningSessionId).HasColumnName("learning_session_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.AlertId).HasColumnName("alert_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.AuthorId).HasColumnName("author_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.NoteType).HasColumnName("note_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.NoteType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.NoteType).HasDefaultValueSql(@"('PROGRESS')");
        builder.Property(x => x.Content).HasColumnName("content").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasOne<HandoffAlert>().WithMany().HasForeignKey(x => x.AlertId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__session_n__alert__3B95D2F1").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__session_n__autho__3C89F72A").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.StudentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__session_n__stude__3D7E1B63").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) {  };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class WeeklyReportConfiguration : IEntityTypeConfiguration<WeeklyReport>
{
    public void Configure(EntityTypeBuilder<WeeklyReport> builder)
    {
        builder.ToTable("weekly_reports", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_report_date", @"([report_week_end]>=[report_week_start])");
            table.HasCheckConstraint("CK_report_json", @"(isjson([report_json])=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_weekly_reports");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.GuardianLinkId).HasColumnName("guardian_link_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StudentTargetId).HasColumnName("student_target_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ReportWeekStart).HasColumnName("report_week_start").HasColumnType("date").IsRequired(true);
        builder.Property(x => x.ReportWeekEnd).HasColumnName("report_week_end").HasColumnType("date").IsRequired(true);
        builder.Property(x => x.ReportJson).HasColumnName("report_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.GeneratedAt).HasColumnName("generated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.GeneratedAt).HasPrecision(3);
        builder.Property(x => x.GeneratedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.SentAt).HasColumnName("sent_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.SentAt).HasPrecision(3);
        builder.HasIndex(new[] { "GuardianLinkId", "ReportWeekStart" }).HasDatabaseName("UQ_report_guardian_week").IsUnique();
        builder.HasOne<GuardianLink>().WithMany().HasForeignKey(x => x.GuardianLinkId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__weekly_re__guard__46136164").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_report_guardian_week" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> builder)
    {
        builder.ToTable("notifications", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_notification_channel", @"([channel]='ZALO_MOCK' OR [channel]='EMAIL' OR [channel]='IN_APP')");
        });
        builder.HasKey(x => x.Id).HasName("PK_notifications");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.RecipientId).HasColumnName("recipient_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Channel).HasColumnName("channel").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Channel).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Channel).HasDefaultValueSql(@"('IN_APP')");
        builder.Property(x => x.Title).HasColumnName("title").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Title).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.Body).HasColumnName("body").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.IsRead).HasColumnName("is_read").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsRead).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.SentAt).HasColumnName("sent_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.SentAt).HasPrecision(3);
        builder.Property(x => x.SentAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "RecipientId", "IsRead", "SentAt" }).HasDatabaseName("IX_notifications_unread").IsDescending(new[] { false, false, true });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__notificat__recip__4DB4832C").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_notifications_unread" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("audit_logs", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_audit_json", @"(isjson([metadata_json])=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_audit_logs");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ActorId).HasColumnName("actor_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.Action).HasColumnName("action").HasColumnType("varchar(128)").IsRequired(true);
        builder.Property(x => x.Action).HasMaxLength(128).IsUnicode(false);
        builder.Property(x => x.EntityType).HasColumnName("entity_type").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.EntityType).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.EntityId).HasColumnName("entity_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.MetadataJson).HasColumnName("metadata_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.MetadataJson).HasDefaultValueSql(@"(N'{}')");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "EntityType", "EntityId", "CreatedAt" }).HasDatabaseName("IX_audit_entity_time").IsDescending(new[] { false, false, true });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__audit_log__actor__5555A4F4").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_audit_entity_time" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SystemSettingConfiguration : IEntityTypeConfiguration<SystemSetting>
{
    public void Configure(EntityTypeBuilder<SystemSetting> builder)
    {
        builder.ToTable("system_settings", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_settings_json", @"(isjson([value_json])=(1))");
        });
        builder.HasKey(x => x.SettingKey).HasName("PK_system_settings");
        builder.Property(x => x.SettingKey).HasColumnName("setting_key").HasColumnType("varchar(100)").IsRequired(true);
        builder.Property(x => x.SettingKey).HasMaxLength(100).IsUnicode(false);
        builder.Property(x => x.ValueJson).HasColumnName("value_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.UpdatedBy).HasColumnName("updated_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedBy).HasPrincipalKey(x => x.Id).HasConstraintName("FK__system_se__updat__5B0E7E4A").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) {  };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}
