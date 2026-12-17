using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TPAI.Module.Learning.Domain;

namespace TPAI.Module.Learning.Infrastructure;

internal sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("subjects", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_subjects");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(150)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(150).IsUnicode(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_subjects_code").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_subjects_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class KnowledgeDomainConfiguration : IEntityTypeConfiguration<KnowledgeDomain>
{
    public void Configure(EntityTypeBuilder<KnowledgeDomain> builder)
    {
        builder.ToTable("knowledge_domains", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_knowledge_domains");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SubjectId).HasColumnName("subject_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(150)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(150).IsUnicode(true);
        builder.HasIndex(new[] { "SubjectId", "Code" }).HasDatabaseName("UQ_domain_subject_code").IsUnique();
        builder.HasIndex(new[] { "SubjectId" }).HasDatabaseName("IX_domain_subject");
        builder.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__knowledge__subje__59063A47").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_domain_subject", "UQ_domain_subject_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class KnowledgeTopicConfiguration : IEntityTypeConfiguration<KnowledgeTopic>
{
    public void Configure(EntityTypeBuilder<KnowledgeTopic> builder)
    {
        builder.ToTable("knowledge_topics", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_knowledge_topics");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.DomainId).HasColumnName("domain_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(150)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(150).IsUnicode(true);
        builder.HasIndex(new[] { "DomainId", "Code" }).HasDatabaseName("UQ_topic_domain_code").IsUnique();
        builder.HasIndex(new[] { "DomainId" }).HasDatabaseName("IX_topic_domain");
        builder.HasOne<KnowledgeDomain>().WithMany().HasForeignKey(x => x.DomainId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__knowledge__domai__5DCAEF64").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_topic_domain", "UQ_topic_domain_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SkillConfiguration : IEntityTypeConfiguration<Skill>
{
    public void Configure(EntityTypeBuilder<Skill> builder)
    {
        builder.ToTable("skills", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_skills_difficulty", @"([difficulty_tier]>=(1) AND [difficulty_tier]<=(5))");
            table.HasCheckConstraint("CK_skills_grade", @"([grade_level]>=(1) AND [grade_level]<=(12))");
        });
        builder.HasKey(x => x.Id).HasName("PK_skills");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.TopicId).HasColumnName("topic_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.LearningObjective).HasColumnName("learning_objective").HasColumnType("nvarchar(1000)").IsRequired(false);
        builder.Property(x => x.LearningObjective).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.GradeLevel).HasColumnName("grade_level").HasColumnType("tinyint").IsRequired(true);
        builder.Property(x => x.GradeLevel).HasDefaultValueSql(@"((9))");
        builder.Property(x => x.Description).HasColumnName("description").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.DifficultyTier).HasColumnName("difficulty_tier").HasColumnType("tinyint").IsRequired(true);
        builder.Property(x => x.DifficultyTier).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_skills_code").IsUnique();
        builder.HasIndex(new[] { "TopicId" }).HasDatabaseName("IX_skills_topic");
        builder.HasOne<KnowledgeTopic>().WithMany().HasForeignKey(x => x.TopicId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__skills__topic_id__05D8E0BE").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_skills_topic", "UQ_skills_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SkillPrerequisiteConfiguration : IEntityTypeConfiguration<SkillPrerequisite>
{
    public void Configure(EntityTypeBuilder<SkillPrerequisite> builder)
    {
        builder.ToTable("skill_prerequisites", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_prereq_no_self", @"([skill_id]<>[prerequisite_skill_id])");
            table.HasCheckConstraint("CK_prereq_threshold", @"([min_mastery_threshold]>=(0) AND [min_mastery_threshold]<=(100))");
        });
        builder.HasKey(x => x.Id).HasName("PK_skill_prerequisites");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.PrerequisiteSkillId).HasColumnName("prerequisite_skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.MinMasteryThreshold).HasColumnName("min_mastery_threshold").HasColumnType("decimal(5,2)").IsRequired(true);
        builder.Property(x => x.MinMasteryThreshold).HasPrecision(5, 2);
        builder.Property(x => x.MinMasteryThreshold).HasDefaultValueSql(@"((70))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "SkillId", "PrerequisiteSkillId" }).HasDatabaseName("UQ_skill_prerequisite").IsUnique();
        builder.HasIndex(new[] { "SkillId" }).HasDatabaseName("IX_skill_prereq_skill");
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.PrerequisiteSkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__skill_pre__prere__114A936A").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__skill_pre__skill__10566F31").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_skill_prereq_skill", "UQ_skill_prerequisite" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearningPlanConfiguration : IEntityTypeConfiguration<LearningPlan>
{
    public void Configure(EntityTypeBuilder<LearningPlan> builder)
    {
        builder.ToTable("learning_plans", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_plan_approval", @"([approval_status]='REVISION_REQUIRED' OR [approval_status]='APPROVED' OR [approval_status]='PROPOSED')");
            table.HasCheckConstraint("CK_plan_status", @"([status]='SUPERSEDED' OR [status]='COMPLETED' OR [status]='PAUSED' OR [status]='ACTIVE')");
            table.HasCheckConstraint("CK_plan_version", @"([version_no]>=(1))");
            table.HasCheckConstraint("CK_plan_goal", @"([weekly_goal_minutes]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_learning_plans");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentTargetId).HasColumnName("student_target_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.CurriculumVersionId).HasColumnName("curriculum_version_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.WeeklyGoalMinutes).HasColumnName("weekly_goal_minutes").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.WeeklyGoalMinutes).HasDefaultValueSql(@"((180))");
        builder.Property(x => x.CurrentFocusSkillId).HasColumnName("current_focus_skill_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovalStatus).HasColumnName("approval_status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ApprovalStatus).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ApprovalStatus).HasDefaultValueSql(@"('PROPOSED')");
        builder.Property(x => x.ApprovedByTeacherId).HasColumnName("approved_by_teacher_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasColumnName("approved_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasPrecision(3);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('ACTIVE')");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentTargetId", "VersionNo" }).HasDatabaseName("UQ_plan_target_version").IsUnique();
        builder.HasIndex(new[] { "StudentTargetId" }).HasDatabaseName("UX_target_active_learning_plan").IsUnique().HasFilter(@"([status]='ACTIVE')");
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.CurrentFocusSkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learning___curre__2CBDA3B5").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_plan_target_version", "UX_target_active_learning_plan" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearningPlanItemConfiguration : IEntityTypeConfiguration<LearningPlanItem>
{
    public void Configure(EntityTypeBuilder<LearningPlanItem> builder)
    {
        builder.ToTable("learning_plan_items", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_plan_item_estimate", @"([estimated_minutes] IS NULL OR [estimated_minutes]>(0))");
            table.HasCheckConstraint("CK_plan_item_priority", @"([priority]>=(1) AND [priority]<=(5))");
            table.HasCheckConstraint("CK_plan_item_order", @"([sequence_no]>=(1))");
            table.HasCheckConstraint("CK_plan_item_status", @"([status]='SKIPPED' OR [status]='COMPLETED' OR [status]='IN_PROGRESS' OR [status]='PENDING')");
        });
        builder.HasKey(x => x.Id).HasName("PK_learning_plan_items");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.LearningPlanId).HasColumnName("learning_plan_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.CurriculumUnitId).HasColumnName("curriculum_unit_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.TitleOverride).HasColumnName("title_override").HasColumnType("nvarchar(250)").IsRequired(false);
        builder.Property(x => x.TitleOverride).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.SequenceNo).HasColumnName("sequence_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.Priority).HasColumnName("priority").HasColumnType("tinyint").IsRequired(true);
        builder.Property(x => x.Priority).HasDefaultValueSql(@"((3))");
        builder.Property(x => x.ScheduledDate).HasColumnName("scheduled_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.EstimatedMinutes).HasColumnName("estimated_minutes").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(20)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('PENDING')");
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.CompletedAt).HasPrecision(3);
        builder.HasIndex(new[] { "LearningPlanId", "SequenceNo" }).HasDatabaseName("UQ_plan_item_order").IsUnique();
        builder.HasIndex(new[] { "LearningPlanId", "Status", "SequenceNo" }).HasDatabaseName("IX_plan_items_status");
        builder.HasOne<LearningPlan>().WithMany().HasForeignKey(x => x.LearningPlanId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learning___learn__3A179ED3").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learning___skill__3BFFE745").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_plan_items_status", "UQ_plan_item_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearningSessionConfiguration : IEntityTypeConfiguration<LearningSession>
{
    public void Configure(EntityTypeBuilder<LearningSession> builder)
    {
        builder.ToTable("learning_sessions", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_learning_session_dates", @"([ended_at] IS NULL OR [ended_at]>=[started_at])");
            table.HasCheckConstraint("CK_learning_mode", @"([learning_mode]='ONLINE' OR [learning_mode]='HUB' OR [learning_mode]='HOME')");
            table.HasCheckConstraint("CK_learning_session_status", @"([status]='ABANDONED' OR [status]='COMPLETED' OR [status]='ACTIVE')");
        });
        builder.HasKey(x => x.Id).HasName("PK_learning_sessions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.LearningPlanItemId).HasColumnName("learning_plan_item_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.LearningMode).HasColumnName("learning_mode").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.LearningMode).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.LearningMode).HasDefaultValueSql(@"('HOME')");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('ACTIVE')");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.StartedAt).HasPrecision(3);
        builder.Property(x => x.StartedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.EndedAt).HasColumnName("ended_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.EndedAt).HasPrecision(3);
        builder.HasIndex(new[] { "StudentId", "StartedAt" }).HasDatabaseName("IX_learning_sessions_student_started").IsDescending(new[] { false, true });
        builder.HasOne<LearningPlanItem>().WithMany().HasForeignKey(x => x.LearningPlanItemId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learning___learn__467D75B8").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_learning_sessions_student_started" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class MasteryRecordConfiguration : IEntityTypeConfiguration<MasteryRecord>
{
    public void Configure(EntityTypeBuilder<MasteryRecord> builder)
    {
        builder.ToTable("mastery_records", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_mastery_verified", @"([verification_status]<>'VERIFIED_MASTERY' OR [verified_by_teacher_id] IS NOT NULL AND [verified_at] IS NOT NULL)");
            table.HasCheckConstraint("CK_mastery_failures", @"([consecutive_failures]>=(0))");
            table.HasCheckConstraint("CK_mastery_score", @"([mastery_score]>=(0) AND [mastery_score]<=(100))");
            table.HasCheckConstraint("CK_mastery_status", @"([verification_status]='NEEDS_REVIEW' OR [verification_status]='VERIFIED_MASTERY' OR [verification_status]='UNVERIFIED')");
        });
        builder.HasKey(x => x.Id).HasName("PK_mastery_records");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.MasteryScore).HasColumnName("mastery_score").HasColumnType("decimal(5,2)").IsRequired(true);
        builder.Property(x => x.MasteryScore).HasPrecision(5, 2);
        builder.Property(x => x.MasteryScore).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.VerificationStatus).HasColumnName("verification_status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.VerificationStatus).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.VerificationStatus).HasDefaultValueSql(@"('UNVERIFIED')");
        builder.Property(x => x.VerifiedByTeacherId).HasColumnName("verified_by_teacher_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasPrecision(3);
        builder.Property(x => x.ConsecutiveFailures).HasColumnName("consecutive_failures").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.ConsecutiveFailures).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentId", "SkillId" }).HasDatabaseName("UQ_mastery_student_skill").IsUnique();
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__mastery_r__skill__52E34C9D").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_mastery_student_skill" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class EvidenceRecordConfiguration : IEntityTypeConfiguration<EvidenceRecord>
{
    public void Configure(EntityTypeBuilder<EvidenceRecord> builder)
    {
        builder.ToTable("evidence_records", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_evidence_origin", @"([learner_response_id] IS NOT NULL OR [learning_session_id] IS NOT NULL OR [evidence_kind]='TEACHER_REVIEW')");
            table.HasCheckConstraint("CK_evidence_confidence", @"([confidence_percent] IS NULL OR [confidence_percent]>=(0) AND [confidence_percent]<=(100))");
            table.HasCheckConstraint("CK_evidence_kind", @"([evidence_kind]='AI_SESSION' OR [evidence_kind]='TEACHER_REVIEW' OR [evidence_kind]='MOCK_EXAM' OR [evidence_kind]='PLACEMENT' OR [evidence_kind]='PRACTICE')");
        });
        builder.HasKey(x => x.Id).HasName("PK_evidence_records");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.LearnerResponseId).HasColumnName("learner_response_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.LearningSessionId).HasColumnName("learning_session_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.EvidenceKind).HasColumnName("evidence_kind").HasColumnType("varchar(20)").IsRequired(true);
        builder.Property(x => x.EvidenceKind).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.ScoreDelta).HasColumnName("score_delta").HasColumnType("decimal(6,2)").IsRequired(true);
        builder.Property(x => x.ScoreDelta).HasPrecision(6, 2);
        builder.Property(x => x.ScoreDelta).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.ConfidencePercent).HasColumnName("confidence_percent").HasColumnType("decimal(5,2)").IsRequired(false);
        builder.Property(x => x.ConfidencePercent).HasPrecision(5, 2);
        builder.Property(x => x.RecordedAt).HasColumnName("recorded_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.RecordedAt).HasPrecision(3);
        builder.Property(x => x.RecordedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentId", "SkillId", "RecordedAt" }).HasDatabaseName("IX_evidence_student_skill_time").IsDescending(new[] { false, false, true });
        builder.HasOne<LearningSession>().WithMany().HasForeignKey(x => x.LearningSessionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__evidence___learn__6225902D").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__evidence___skill__603D47BB").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_evidence_student_skill_time" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AiConversationConfiguration : IEntityTypeConfiguration<AiConversation>
{
    public void Configure(EntityTypeBuilder<AiConversation> builder)
    {
        builder.ToTable("ai_conversations", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_ai_conversation_step", @"([current_step_index]>=(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_ai_conversations");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.QuestionId).HasColumnName("question_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.LearningSessionId).HasColumnName("learning_session_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.CurrentStepIndex).HasColumnName("current_step_index").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.CurrentStepIndex).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentId", "CreatedAt" }).HasDatabaseName("IX_ai_conversations_student_time").IsDescending(new[] { false, true });
        builder.HasOne<LearningSession>().WithMany().HasForeignKey(x => x.LearningSessionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__ai_conver__learn__79FD19BE").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__ai_conver__skill__7908F585").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_ai_conversations_student_time" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AiMessageConfiguration : IEntityTypeConfiguration<AiMessage>
{
    public void Configure(EntityTypeBuilder<AiMessage> builder)
    {
        builder.ToTable("ai_messages", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_ai_message_attachments", @"([attachment_metadata_json] IS NULL OR isjson([attachment_metadata_json])=(1))");
            table.HasCheckConstraint("CK_ai_sender", @"([sender]='TOOL' OR [sender]='SYSTEM' OR [sender]='ASSISTANT' OR [sender]='STUDENT')");
            table.HasCheckConstraint("CK_ai_message_seq", @"([sequence_no]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_ai_messages");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ConversationId).HasColumnName("conversation_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SequenceNo).HasColumnName("sequence_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.Sender).HasColumnName("sender").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Sender).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Content).HasColumnName("content").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.AttachmentMetadataJson).HasColumnName("attachment_metadata_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ConversationId", "CreatedAt" }).HasDatabaseName("IX_ai_messages_conversation_time");
        builder.HasIndex(new[] { "ConversationId", "SequenceNo" }).HasDatabaseName("UQ_ai_message_order").IsUnique();
        builder.HasOne<AiConversation>().WithMany().HasForeignKey(x => x.ConversationId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__ai_messag__conve__02925FBF").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_ai_messages_conversation_time", "UQ_ai_message_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AiUsageLogConfiguration : IEntityTypeConfiguration<AiUsageLog>
{
    public void Configure(EntityTypeBuilder<AiUsageLog> builder)
    {
        builder.ToTable("ai_usage_logs", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_ai_nonnegative", @"([prompt_tokens]>=(0) AND [completion_tokens]>=(0) AND [latency_ms]>=(0))");
            table.HasCheckConstraint("CK_ai_cost_nonnegative", @"([estimated_cost_vnd] IS NULL OR [estimated_cost_vnd]>=(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_ai_usage_logs");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ConversationId).HasColumnName("conversation_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ProviderModel).HasColumnName("provider_model").HasColumnType("nvarchar(128)").IsRequired(true);
        builder.Property(x => x.ProviderModel).HasMaxLength(128).IsUnicode(true);
        builder.Property(x => x.PromptTokens).HasColumnName("prompt_tokens").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.PromptTokens).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.CompletionTokens).HasColumnName("completion_tokens").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.CompletionTokens).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.LatencyMs).HasColumnName("latency_ms").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.LatencyMs).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.EstimatedCostVnd).HasColumnName("estimated_cost_vnd").HasColumnType("bigint").IsRequired(false);
        builder.Property(x => x.UsedFallback).HasColumnName("used_fallback").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.UsedFallback).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.FallbackReason).HasColumnName("fallback_reason").HasColumnType("nvarchar(255)").IsRequired(false);
        builder.Property(x => x.FallbackReason).HasMaxLength(255).IsUnicode(true);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ConversationId", "CreatedAt" }).HasDatabaseName("IX_ai_usage_conversation_time").IsDescending(new[] { false, true });
        builder.HasOne<AiConversation>().WithMany().HasForeignKey(x => x.ConversationId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__ai_usage___conve__0A338187").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_ai_usage_conversation_time" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}
