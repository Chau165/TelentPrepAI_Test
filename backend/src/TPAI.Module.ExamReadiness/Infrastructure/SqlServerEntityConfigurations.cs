using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TPAI.Module.ExamReadiness.Domain;

namespace TPAI.Module.ExamReadiness.Infrastructure;

internal sealed class AdmissionRuleSetConfiguration : IEntityTypeConfiguration<AdmissionRuleSet>
{
    public void Configure(EntityTypeBuilder<AdmissionRuleSet> builder)
    {
        builder.ToTable("admission_rule_sets", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_ruleset_effective", @"([effective_to] IS NULL OR [effective_from] IS NULL OR [effective_to]>=[effective_from])");
            table.HasCheckConstraint("CK_ruleset_year", @"([academic_year]>=(2020) AND [academic_year]<=(2100))");
            table.HasCheckConstraint("CK_ruleset_readiness_json", @"([readiness_levels_json] IS NULL OR isjson([readiness_levels_json])=(1))");
            table.HasCheckConstraint("CK_ruleset_scope", @"([scope_type]='SCHOOL' OR [scope_type]='PROVINCE' OR [scope_type]='NATIONAL')");
            table.HasCheckConstraint("CK_ruleset_status", @"([status]='RETIRED' OR [status]='PUBLISHED' OR [status]='DRAFT')");
            table.HasCheckConstraint("CK_ruleset_version", @"([version_no]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_rulesets");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.AcademicYear).HasColumnName("academic_year").HasColumnType("smallint").IsRequired(true);
        builder.Property(x => x.ScopeType).HasColumnName("scope_type").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ScopeType).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ScopeType).HasDefaultValueSql(@"('NATIONAL')");
        builder.Property(x => x.ProvinceCode).HasColumnName("province_code").HasColumnType("varchar(32)").IsRequired(false);
        builder.Property(x => x.ProvinceCode).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.TargetSchoolName).HasColumnName("target_school_name").HasColumnType("nvarchar(250)").IsRequired(false);
        builder.Property(x => x.TargetSchoolName).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.SourceReference).HasColumnName("source_reference").HasColumnType("nvarchar(1000)").IsRequired(false);
        builder.Property(x => x.SourceReference).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.BlueprintSourceType).HasColumnName("blueprint_source_type").HasColumnType("varchar(32)").HasMaxLength(32).IsUnicode(false).HasDefaultValue("UNSPECIFIED");
        builder.Property(x => x.BlueprintSourceEvidence).HasColumnName("blueprint_source_evidence").HasColumnType("nvarchar(2000)").HasMaxLength(2000).IsUnicode(true);
        builder.Property(x => x.BlueprintSourceDecision).HasColumnName("blueprint_source_decision").HasColumnType("varchar(24)").HasMaxLength(24).IsUnicode(false).HasDefaultValue("UNVERIFIED");
        builder.Property(x => x.BlueprintSourceReviewedBy).HasColumnName("blueprint_source_reviewed_by").HasColumnType("uniqueidentifier");
        builder.Property(x => x.BlueprintSourceReviewedAt).HasColumnName("blueprint_source_reviewed_at").HasColumnType("datetime2(3)").HasPrecision(3);
        builder.Property(x => x.BlueprintSourceReviewNote).HasColumnName("blueprint_source_review_note").HasColumnType("nvarchar(2000)").HasMaxLength(2000).IsUnicode(true);
        builder.Property(x => x.ReadinessLevelsJson).HasColumnName("readiness_levels_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.EffectiveFrom).HasColumnName("effective_from").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.EffectiveTo).HasColumnName("effective_to").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.IsPilot).HasColumnName("is_pilot").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsPilot).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.PublishedAt).HasPrecision(3);
        builder.Property(x => x.PublishedBy).HasColumnName("published_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "AcademicYear", "Status" }).HasDatabaseName("IX_ruleset_year_status");
        builder.HasIndex(new[] { "Code", "VersionNo" }).HasDatabaseName("UQ_ruleset_code_version").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_ruleset_year_status", "UQ_ruleset_code_version" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ExamTrackConfiguration : IEntityTypeConfiguration<ExamTrack>
{
    public void Configure(EntityTypeBuilder<ExamTrack> builder)
    {
        builder.ToTable("exam_tracks", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_exam_tracks");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.RuleSetId).HasColumnName("rule_set_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.TargetSchoolGroup).HasColumnName("target_school_group").HasColumnType("nvarchar(120)").IsRequired(false);
        builder.Property(x => x.TargetSchoolGroup).HasMaxLength(120).IsUnicode(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "RuleSetId", "Code" }).HasDatabaseName("UQ_exam_track_ruleset_code").IsUnique();
        builder.HasOne<AdmissionRuleSet>().WithMany().HasForeignKey(x => x.RuleSetId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__exam_trac__rule___71D1E811").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_exam_track_ruleset_code" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ExamComponentConfiguration : IEntityTypeConfiguration<ExamComponent>
{
    public void Configure(EntityTypeBuilder<ExamComponent> builder)
    {
        builder.ToTable("exam_components", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_component_duration", @"([duration_minutes] IS NULL OR [duration_minutes]>(0))");
            table.HasCheckConstraint("CK_component_authority_scope", @"([authority_scope]='UNSPECIFIED' OR [authority_scope]='NATIONAL' OR [authority_scope]='PROVINCE' OR [authority_scope]='SCHOOL' OR [authority_scope]='OTHER')");
            table.HasCheckConstraint("CK_component_exam_type", @"([exam_type]='COMMON' OR [exam_type]='SPECIALIZED' OR [exam_type]='SCHOOL_SPECIFIC' OR [exam_type]='OTHER')");
            table.HasCheckConstraint("CK_component_format_json", @"([exam_format_json] IS NULL OR isjson([exam_format_json])=(1))");
            table.HasCheckConstraint("CK_component_max_score", @"([max_score]>(0))");
            table.HasCheckConstraint("CK_component_question_count", @"([question_count] IS NULL OR [question_count]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_exam_components");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.SubjectId).HasColumnName("subject_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AuthorityScope).HasColumnName("authority_scope").HasColumnType("varchar(16)").HasMaxLength(16).IsUnicode(false).IsRequired(true).HasDefaultValue("UNSPECIFIED");
        builder.Property(x => x.AuthorityName).HasColumnName("authority_name").HasColumnType("nvarchar(200)").HasMaxLength(200).IsUnicode(true).IsRequired(true).HasDefaultValue("UNSPECIFIED");
        builder.Property(x => x.ExamType).HasColumnName("exam_type").HasColumnType("varchar(20)").HasMaxLength(20).IsUnicode(false).IsRequired(true).HasDefaultValue("COMMON");
        builder.Property(x => x.ExamVersion).HasColumnName("exam_version").HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false).IsRequired(true).HasDefaultValue("1");
        builder.Property(x => x.MaxScore).HasColumnName("max_score").HasColumnType("decimal(6,2)").IsRequired(true);
        builder.Property(x => x.MaxScore).HasPrecision(6, 2);
        builder.Property(x => x.MaxScore).HasDefaultValueSql(@"((10))");
        builder.Property(x => x.DurationMinutes).HasColumnName("duration_minutes").HasColumnType("smallint").IsRequired(false);
        builder.Property(x => x.QuestionCount).HasColumnName("question_count").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.ExamFormatJson).HasColumnName("exam_format_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "SubjectId", "IsActive" }).HasDatabaseName("IX_components_subject_active").IncludeProperties("Code", "Name");
        builder.HasIndex(new[] { "SubjectId", "Code", "AuthorityScope", "AuthorityName", "ExamType", "ExamVersion" }).HasDatabaseName("UQ_component_identity").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_components_subject_active", "UQ_component_identity" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ExamTrackComponentConfiguration : IEntityTypeConfiguration<ExamTrackComponent>
{
    public void Configure(EntityTypeBuilder<ExamTrackComponent> builder)
    {
        builder.ToTable("exam_track_components", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_track_component_weight", @"([weight]>(0))");
            table.HasCheckConstraint("CK_track_component_order", @"([display_order]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_exam_track_components");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ExamTrackId).HasColumnName("exam_track_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ExamComponentId).HasColumnName("exam_component_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Weight).HasColumnName("weight").HasColumnType("decimal(6,2)").HasPrecision(6, 2).IsRequired(true);
        builder.Property(x => x.Weight).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsRequired).HasColumnName("is_required").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsRequired).HasDefaultValueSql(@"((1))").ValueGeneratedNever();
        builder.Property(x => x.DisplayOrder).HasColumnName("display_order").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.DisplayOrder).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").HasPrecision(3).IsRequired(true);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ExamTrackId", "ExamComponentId" }).HasDatabaseName("UQ_track_component").IsUnique();
        builder.HasIndex(new[] { "ExamTrackId", "DisplayOrder" }).HasDatabaseName("IX_track_components_track_order");
        builder.HasIndex(new[] { "ExamComponentId", "IsActive" }).HasDatabaseName("IX_track_components_component_active").IncludeProperties("ExamTrackId");
        builder.HasOne<ExamTrack>().WithMany().HasForeignKey(x => x.ExamTrackId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_track_components_track").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<ExamComponent>().WithMany().HasForeignKey(x => x.ExamComponentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_track_components_component").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_track_component", "IX_track_components_track_order", "IX_track_components_component_active" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ExamComponentCurriculumConfiguration : IEntityTypeConfiguration<ExamComponentCurriculum>
{
    public void Configure(EntityTypeBuilder<ExamComponentCurriculum> builder)
    {
        builder.ToTable("exam_component_curricula", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_exam_component_curricula");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ExamComponentId).HasColumnName("exam_component_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.CurriculumVersionId).HasColumnName("curriculum_version_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.IsPrimary).HasColumnName("is_primary").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsPrimary).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").HasPrecision(3).IsRequired(true);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ExamComponentId", "CurriculumVersionId" }).HasDatabaseName("UQ_component_curriculum").IsUnique();
        builder.HasIndex(new[] { "ExamComponentId", "IsPrimary" }).HasDatabaseName("UX_component_curricula_primary").IsUnique().HasFilter(@"([is_primary]=(1) AND [is_active]=(1))");
        builder.HasIndex(new[] { "CurriculumVersionId", "IsActive" }).HasDatabaseName("IX_component_curricula_version_active").IncludeProperties("ExamComponentId");
        builder.HasOne<ExamComponent>().WithMany().HasForeignKey(x => x.ExamComponentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_component_curricula_component").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<CurriculumVersion>().WithMany().HasForeignKey(x => x.CurriculumVersionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_component_curricula_curriculum").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_component_curriculum", "UX_component_curricula_primary", "IX_component_curricula_version_active" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class PastExamPaperConfiguration : IEntityTypeConfiguration<PastExamPaper>
{
    public void Configure(EntityTypeBuilder<PastExamPaper> builder)
    {
        builder.ToTable("past_exam_papers", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_past_paper_year", @"([exam_year]>=(2000) AND [exam_year]<=(2100))");
            table.HasCheckConstraint("CK_past_paper_provenance_json", @"([provenance_json] IS NULL OR isjson([provenance_json])=(1))");
            table.HasCheckConstraint("CK_past_paper_status", @"([approval_status]='DRAFT' OR [approval_status]='IN_REVIEW' OR [approval_status]='APPROVED' OR [approval_status]='ARCHIVED')");
        });
        builder.HasKey(x => x.Id).HasName("PK_past_exam_papers");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ComponentId).HasColumnName("component_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ExamYear).HasColumnName("exam_year").HasColumnType("smallint").IsRequired(true);
        builder.Property(x => x.SessionCode).HasColumnName("session_code").HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.PaperCode).HasColumnName("paper_code").HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.AuthorityName).HasColumnName("authority_name").HasColumnType("nvarchar(200)").HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.ExamVersion).HasColumnName("exam_version").HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.SourceMaterialId).HasColumnName("source_material_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SourceCitation).HasColumnName("source_citation").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.ProvenanceJson).HasColumnName("provenance_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.ApprovalStatus).HasColumnName("approval_status").HasColumnType("varchar(16)").HasMaxLength(16).IsUnicode(false).IsRequired(true).HasDefaultValue("DRAFT");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").HasPrecision(3).IsRequired(true).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ComponentId", "ExamYear" }).HasDatabaseName("IX_past_papers_component_year");
        builder.HasIndex(new[] { "ComponentId", "ExamYear", "SessionCode", "PaperCode" }).HasDatabaseName("UQ_past_paper_identity").IsUnique();
        builder.HasOne<ExamComponent>().WithMany().HasForeignKey(x => x.ComponentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_past_papers_component").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<LearningMaterial>().WithMany().HasForeignKey(x => x.SourceMaterialId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_past_papers_material").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_past_papers_component_year", "UQ_past_paper_identity" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearnerAdmissionTargetConfiguration : IEntityTypeConfiguration<LearnerAdmissionTarget>
{
    public void Configure(EntityTypeBuilder<LearnerAdmissionTarget> builder)
    {
        builder.ToTable("learner_admission_targets", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_learner_targets");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ExamTrackId).HasColumnName("exam_track_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SchoolName).HasColumnName("school_name").HasColumnType("nvarchar(250)").IsRequired(false);
        builder.Property(x => x.SchoolName).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.PlannedExamDate).HasColumnName("planned_exam_date").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.IsCurrent).HasColumnName("is_current").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsCurrent).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.ChosenAt).HasColumnName("chosen_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.ChosenAt).HasPrecision(3);
        builder.Property(x => x.ChosenAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.EndedAt).HasColumnName("ended_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.EndedAt).HasPrecision(3);
        builder.HasIndex(new[] { "StudentId" }).HasDatabaseName("UX_student_current_target").IsUnique().HasFilter(@"([is_current]=(1))");
        builder.HasOne<ExamTrack>().WithMany().HasForeignKey(x => x.ExamTrackId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learner_a__exam___19DFD96B").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UX_student_current_target" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ExamComponentSkillConfiguration : IEntityTypeConfiguration<ExamComponentSkill>
{
    public void Configure(EntityTypeBuilder<ExamComponentSkill> builder)
    {
        builder.ToTable("exam_component_skills", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_component_skill_weight", @"([priority_weight]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_component_skills");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ExamComponentId).HasColumnName("exam_component_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.PriorityWeight).HasColumnName("priority_weight").HasColumnType("decimal(7,3)").IsRequired(true);
        builder.Property(x => x.PriorityWeight).HasPrecision(7, 3);
        builder.Property(x => x.PriorityWeight).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.IsRequired).HasColumnName("is_required").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsRequired).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "ExamComponentId", "SkillId" }).HasDatabaseName("UQ_component_skill").IsUnique();
        builder.HasOne<ExamComponent>().WithMany().HasForeignKey(x => x.ExamComponentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__exam_comp__exam___208CD6FA").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_component_skill" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class CurriculumVersionConfiguration : IEntityTypeConfiguration<CurriculumVersion>
{
    public void Configure(EntityTypeBuilder<CurriculumVersion> builder)
    {
        builder.ToTable("curriculum_versions", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_curriculum_status", @"([status]='ARCHIVED' OR [status]='PUBLISHED' OR [status]='DRAFT')");
            table.HasCheckConstraint("CK_curriculum_version", @"([version_no]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_curriculum_versions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(200)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(200).IsUnicode(true);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.PublishedBy).HasColumnName("published_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.PublishedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "Code", "VersionNo" }).HasDatabaseName("UQ_curriculum_version").IsUnique();
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_curriculum_version" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class CurriculumUnitConfiguration : IEntityTypeConfiguration<CurriculumUnit>
{
    public void Configure(EntityTypeBuilder<CurriculumUnit> builder)
    {
        builder.ToTable("curriculum_units", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_unit_no_self_parent", @"([parent_unit_id] IS NULL OR [parent_unit_id]<>[id])");
            table.HasCheckConstraint("CK_unit_minutes", @"([estimated_minutes] IS NULL OR [estimated_minutes]>(0))");
            table.HasCheckConstraint("CK_unit_type", @"([unit_type]='LESSON' OR [unit_type]='TOPIC' OR [unit_type]='CHAPTER')");
        });
        builder.HasKey(x => x.Id).HasName("PK_curriculum_units");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.CurriculumVersionId).HasColumnName("curriculum_version_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ParentUnitId).HasColumnName("parent_unit_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.UnitType).HasColumnName("unit_type").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.UnitType).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.UnitType).HasDefaultValueSql(@"('LESSON')");
        builder.Property(x => x.Title).HasColumnName("title").HasColumnType("nvarchar(250)").IsRequired(true);
        builder.Property(x => x.Title).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.SortOrder).HasColumnName("sort_order").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.SortOrder).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.EstimatedMinutes).HasColumnName("estimated_minutes").HasColumnType("int").IsRequired(false);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "CurriculumVersionId", "SortOrder" }).HasDatabaseName("IX_curriculum_units_version_order");
        builder.HasOne<CurriculumVersion>().WithMany().HasForeignKey(x => x.CurriculumVersionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__curriculu__curri__339FAB6E").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<CurriculumUnit>().WithMany().HasForeignKey(x => x.ParentUnitId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__curriculu__paren__3493CFA7").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_curriculum_units_version_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearningMaterialConfiguration : IEntityTypeConfiguration<LearningMaterial>
{
    public void Configure(EntityTypeBuilder<LearningMaterial> builder)
    {
        builder.ToTable("learning_materials", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_material_scope", @"([curriculum_unit_id] IS NOT NULL OR [skill_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_material_approval", @"([approval_status]='ARCHIVED' OR [approval_status]='REJECTED' OR [approval_status]='APPROVED' OR [approval_status]='IN_REVIEW' OR [approval_status]='DRAFT')");
            table.HasCheckConstraint("CK_material_type", @"([material_type]='OTHER' OR [material_type]='WEB_LINK' OR [material_type]='IMAGE' OR [material_type]='SLIDES' OR [material_type]='DOCX' OR [material_type]='PDF')");
        });
        builder.HasKey(x => x.Id).HasName("PK_learning_materials");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.CurriculumUnitId).HasColumnName("curriculum_unit_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.UploadedBy).HasColumnName("uploaded_by").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Title).HasColumnName("title").HasColumnType("nvarchar(250)").IsRequired(true);
        builder.Property(x => x.Title).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.MaterialType).HasColumnName("material_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.MaterialType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.StorageUri).HasColumnName("storage_uri").HasColumnType("nvarchar(1000)").IsRequired(true);
        builder.Property(x => x.StorageUri).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.SourceCitation).HasColumnName("source_citation").HasColumnType("nvarchar(1000)").IsRequired(false);
        builder.Property(x => x.SourceCitation).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.ApprovalStatus).HasColumnName("approval_status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ApprovalStatus).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ApprovalStatus).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.ApprovedBy).HasColumnName("approved_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasColumnName("approved_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "SkillId", "ApprovalStatus" }).HasDatabaseName("IX_material_skill_approved");
        builder.HasOne<CurriculumUnit>().WithMany().HasForeignKey(x => x.CurriculumUnitId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learning___curri__3F115E1A").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_material_skill_approved" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LessonContentConfiguration : IEntityTypeConfiguration<LessonContent>
{
    public void Configure(EntityTypeBuilder<LessonContent> builder)
    {
        builder.ToTable("lesson_contents", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_lesson_payload", @"([content_json] IS NOT NULL OR [media_uri] IS NOT NULL)");
            table.HasCheckConstraint("CK_lesson_approval", @"([approval_status]='ARCHIVED' OR [approval_status]='REJECTED' OR [approval_status]='APPROVED' OR [approval_status]='IN_REVIEW' OR [approval_status]='DRAFT')");
            table.HasCheckConstraint("CK_lesson_json", @"([content_json] IS NULL OR isjson([content_json])=(1))");
            table.HasCheckConstraint("CK_lesson_type", @"([content_type]='TEXT' OR [content_type]='VIDEO' OR [content_type]='TTS_AUDIO' OR [content_type]='SLIDES' OR [content_type]='INTERACTIVE')");
            table.HasCheckConstraint("CK_lesson_version", @"([version_no]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_lesson_contents");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.CurriculumUnitId).HasColumnName("curriculum_unit_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SourceMaterialId).HasColumnName("source_material_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ContentType).HasColumnName("content_type").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ContentType).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Title).HasColumnName("title").HasColumnType("nvarchar(250)").IsRequired(true);
        builder.Property(x => x.Title).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.ContentJson).HasColumnName("content_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.MediaUri).HasColumnName("media_uri").HasColumnType("nvarchar(1000)").IsRequired(false);
        builder.Property(x => x.MediaUri).HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.ApprovalStatus).HasColumnName("approval_status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ApprovalStatus).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ApprovalStatus).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.ApprovedBy).HasColumnName("approved_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasColumnName("approved_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "CurriculumUnitId", "ApprovalStatus" }).HasDatabaseName("IX_lessons_unit_status");
        builder.HasOne<CurriculumUnit>().WithMany().HasForeignKey(x => x.CurriculumUnitId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__lesson_co__curri__4A8310C6").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<LearningMaterial>().WithMany().HasForeignKey(x => x.SourceMaterialId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__lesson_co__sourc__4B7734FF").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_lessons_unit_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class QuestionConfiguration : IEntityTypeConfiguration<Question>
{
    public void Configure(EntityTypeBuilder<Question> builder)
    {
        builder.ToTable("questions", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_question_answer_json", @"(isjson([answer_key_json])=(1))");
            table.HasCheckConstraint("CK_question_approval", @"([approval_status]='ARCHIVED' OR [approval_status]='REJECTED' OR [approval_status]='APPROVED' OR [approval_status]='IN_REVIEW' OR [approval_status]='DRAFT')");
            table.HasCheckConstraint("CK_question_difficulty", @"([difficulty]>=(1) AND [difficulty]<=(5))");
            table.HasCheckConstraint("CK_question_origin", @"([origin_type]='IMPORT' OR [origin_type]='AI' OR [origin_type]='HUMAN')");
            table.HasCheckConstraint("CK_question_type", @"([question_type]='PROOF_ESSAY' OR [question_type]='SHORT_ANSWER' OR [question_type]='MCQ' OR [question_type]='SCAFFOLDED')");
            table.HasCheckConstraint("CK_question_rubric_json", @"([rubric_json] IS NULL OR isjson([rubric_json])=(1))");
            table.HasCheckConstraint("CK_question_version", @"([version_no]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_questions");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SkillId).HasColumnName("skill_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.SourceMaterialId).HasColumnName("source_material_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.QuestionCode).HasColumnName("question_code").HasColumnType("varchar(64)").IsRequired(false);
        builder.Property(x => x.QuestionCode).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.OriginType).HasColumnName("origin_type").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.OriginType).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.OriginType).HasDefaultValueSql(@"('HUMAN')");
        builder.Property(x => x.QuestionType).HasColumnName("question_type").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.QuestionType).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.QuestionType).HasDefaultValueSql(@"('SCAFFOLDED')");
        builder.Property(x => x.Difficulty).HasColumnName("difficulty").HasColumnType("tinyint").IsRequired(true);
        builder.Property(x => x.Difficulty).HasDefaultValueSql(@"((2))");
        builder.Property(x => x.PromptLatex).HasColumnName("prompt_latex").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.AnswerKeyJson).HasColumnName("answer_key_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.AnswerKeyJson).HasDefaultValueSql(@"(N'{}')");
        builder.Property(x => x.RubricJson).HasColumnName("rubric_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.StaticHintLatex).HasColumnName("static_hint_latex").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.ApprovalStatus).HasColumnName("approval_status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.ApprovalStatus).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ApprovalStatus).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovedBy).HasColumnName("approved_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasColumnName("approved_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ApprovedAt).HasPrecision(3);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "SkillId", "ApprovalStatus", "Difficulty" }).HasDatabaseName("IX_questions_skill_status_diff");
        builder.HasIndex(new[] { "QuestionCode", "VersionNo" }).HasDatabaseName("UX_question_code_version").IsUnique().HasFilter(@"([question_code] IS NOT NULL)");
        builder.HasOne<LearningMaterial>().WithMany().HasForeignKey(x => x.SourceMaterialId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__questions__sourc__58D1301D").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_questions_skill_status_diff", "UX_question_code_version" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class QuestionStepConfiguration : IEntityTypeConfiguration<QuestionStep>
{
    public void Configure(EntityTypeBuilder<QuestionStep> builder)
    {
        builder.ToTable("question_steps", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_qstep_answer", @"(isjson([answer_key_json])=(1))");
            table.HasCheckConstraint("CK_qstep_points", @"([max_points]>(0))");
            table.HasCheckConstraint("CK_qstep_order", @"([step_no]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_question_steps");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.QuestionId).HasColumnName("question_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.StepNo).HasColumnName("step_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.PromptLatex).HasColumnName("prompt_latex").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.AnswerKeyJson).HasColumnName("answer_key_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.AnswerKeyJson).HasDefaultValueSql(@"(N'{}')");
        builder.Property(x => x.MaxPoints).HasColumnName("max_points").HasColumnType("decimal(8,2)").IsRequired(true);
        builder.Property(x => x.MaxPoints).HasPrecision(8, 2);
        builder.Property(x => x.MaxPoints).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "QuestionId", "StepNo" }, "UQ_question_steps_order").IsUnique();
        builder.HasIndex(new[] { "QuestionId", "StepNo" }, "IX_qsteps_question_order");
        builder.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__question___quest__6DCC4D03").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_qsteps_question_order", "UQ_question_steps_order" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AssessmentTemplateConfiguration : IEntityTypeConfiguration<AssessmentTemplate>
{
    public void Configure(EntityTypeBuilder<AssessmentTemplate> builder)
    {
        builder.ToTable("assessment_templates", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_assessment_template_type", @"([assessment_type]='PRACTICE_SET' OR [assessment_type]='MOCK_EXAM' OR [assessment_type]='PLACEMENT')");
            table.HasCheckConstraint("CK_assessment_template_blueprint", @"([blueprint_json] IS NULL OR isjson([blueprint_json])=(1))");
            table.HasCheckConstraint("CK_assessment_template_duration", @"([duration_minutes] IS NULL OR [duration_minutes]>(0))");
            table.HasCheckConstraint("CK_assessment_template_status", @"([status]='ARCHIVED' OR [status]='PUBLISHED' OR [status]='DRAFT')");
            table.HasCheckConstraint("CK_assessment_template_version", @"([version_no]>(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_assessment_templates");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.ExamTrackId).HasColumnName("exam_track_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Title).HasColumnName("title").HasColumnType("nvarchar(250)").IsRequired(true);
        builder.Property(x => x.Title).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.AssessmentType).HasColumnName("assessment_type").HasColumnType("varchar(20)").IsRequired(true);
        builder.Property(x => x.AssessmentType).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.DurationMinutes).HasColumnName("duration_minutes").HasColumnType("smallint").IsRequired(false);
        builder.Property(x => x.BlueprintJson).HasColumnName("blueprint_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.VersionNo).HasColumnName("version_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.VersionNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(16)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('DRAFT')");
        builder.Property(x => x.ApprovedBy).HasColumnName("approved_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.PublishedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ExamTrackId", "Status" }).HasDatabaseName("IX_assessment_templates_track_status");
        builder.HasOne<ExamTrack>().WithMany().HasForeignKey(x => x.ExamTrackId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__assessmen__exam___76619304").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_assessment_templates_track_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AssessmentConfiguration : IEntityTypeConfiguration<Assessment>
{
    public void Configure(EntityTypeBuilder<Assessment> builder)
    {
        builder.ToTable("assessments", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_assessment_dates", @"([expires_at] IS NULL OR [expires_at]>[started_at])");
            table.HasCheckConstraint("CK_assessment_status", @"([status]='EXPIRED' OR [status]='GRADED' OR [status]='PARTIALLY_GRADED' OR [status]='SUBMITTED' OR [status]='IN_PROGRESS')");
            table.HasCheckConstraint("CK_assessment_score", @"([total_score] IS NULL OR [total_score]>=(0))");
        });
        builder.HasKey(x => x.Id).HasName("PK_assessments");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentId).HasColumnName("student_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.TemplateId).HasColumnName("template_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Status).HasColumnName("status").HasColumnType("varchar(20)").IsRequired(true);
        builder.Property(x => x.Status).HasMaxLength(20).IsUnicode(false);
        builder.Property(x => x.Status).HasDefaultValueSql(@"('IN_PROGRESS')");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.StartedAt).HasPrecision(3);
        builder.Property(x => x.StartedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.SubmittedAt).HasColumnName("submitted_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.SubmittedAt).HasPrecision(3);
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.ExpiresAt).HasPrecision(3);
        builder.Property(x => x.GradedAt).HasColumnName("graded_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.GradedAt).HasPrecision(3);
        builder.Property(x => x.TotalScore).HasColumnName("total_score").HasColumnType("decimal(8,2)").IsRequired(false);
        builder.Property(x => x.TotalScore).HasPrecision(8, 2);
        builder.HasIndex(new[] { "StudentId", "Status" }).HasDatabaseName("IX_assessments_student_status");
        builder.HasOne<AssessmentTemplate>().WithMany().HasForeignKey(x => x.TemplateId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__assessmen__templ__03BB8E22").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_assessments_student_status" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class AssessmentItemConfiguration : IEntityTypeConfiguration<AssessmentItem>
{
    public void Configure(EntityTypeBuilder<AssessmentItem> builder)
    {
        builder.ToTable("assessment_items", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_assessment_item_points", @"([max_points]>(0))");
            table.HasCheckConstraint("CK_assessment_item_order", @"([question_order]>=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_assessment_items");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.AssessmentId).HasColumnName("assessment_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.QuestionId).HasColumnName("question_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.QuestionOrder).HasColumnName("question_order").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.MaxPoints).HasColumnName("max_points").HasColumnType("decimal(8,2)").IsRequired(true);
        builder.Property(x => x.MaxPoints).HasPrecision(8, 2);
        builder.Property(x => x.MaxPoints).HasDefaultValueSql(@"((1))");
        builder.HasIndex(new[] { "AssessmentId", "QuestionOrder" }).HasDatabaseName("UQ_assessment_item_order").IsUnique();
        builder.HasIndex(new[] { "AssessmentId", "QuestionId" }).HasDatabaseName("UQ_assessment_item_question").IsUnique();
        builder.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__assessmen__asses__0E391C95").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Question>().WithMany().HasForeignKey(x => x.QuestionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__assessmen__quest__0F2D40CE").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "UQ_assessment_item_order", "UQ_assessment_item_question" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class LearnerResponseConfiguration : IEntityTypeConfiguration<LearnerResponse>
{
    public void Configure(EntityTypeBuilder<LearnerResponse> builder)
    {
        builder.ToTable("learner_responses", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_response_xor_source", @"([assessment_item_id] IS NOT NULL AND [learning_session_id] IS NULL AND [practice_question_id] IS NULL OR [assessment_item_id] IS NULL AND [learning_session_id] IS NOT NULL AND [practice_question_id] IS NOT NULL)");
            table.HasCheckConstraint("CK_response_attachments_json", @"([attachments_json] IS NULL OR isjson([attachments_json])=(1))");
            table.HasCheckConstraint("CK_response_attempt", @"([attempt_no]>=(1))");
            table.HasCheckConstraint("CK_response_score", @"([awarded_score] IS NULL OR [awarded_score]>=(0))");
            table.HasCheckConstraint("CK_response_feedback_json", @"([grading_feedback_json] IS NULL OR isjson([grading_feedback_json])=(1))");
            table.HasCheckConstraint("CK_response_grading", @"([grading_status]='TEACHER_VERIFIED' OR [grading_status]='AI_UNVERIFIED' OR [grading_status]='AUTO_GRADED' OR [grading_status]='PENDING')");
            table.HasCheckConstraint("CK_response_answer_json", @"(isjson([submitted_answer_json])=(1))");
        });
        builder.HasKey(x => x.Id).HasName("PK_learner_responses");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.AssessmentItemId).HasColumnName("assessment_item_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.LearningSessionId).HasColumnName("learning_session_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.PracticeQuestionId).HasColumnName("practice_question_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.QuestionStepId).HasColumnName("question_step_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.AttemptNo).HasColumnName("attempt_no").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.AttemptNo).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.SubmittedAnswerJson).HasColumnName("submitted_answer_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.SubmittedAnswerJson).HasDefaultValueSql(@"(N'{}')");
        builder.Property(x => x.AttachmentsJson).HasColumnName("attachments_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.IsCorrect).HasColumnName("is_correct").HasColumnType("bit").IsRequired(false);
        builder.Property(x => x.AwardedScore).HasColumnName("awarded_score").HasColumnType("decimal(8,2)").IsRequired(false);
        builder.Property(x => x.AwardedScore).HasPrecision(8, 2);
        builder.Property(x => x.GradingStatus).HasColumnName("grading_status").HasColumnType("varchar(24)").IsRequired(true);
        builder.Property(x => x.GradingStatus).HasMaxLength(24).IsUnicode(false);
        builder.Property(x => x.GradingStatus).HasDefaultValueSql(@"('PENDING')");
        builder.Property(x => x.GradingFeedbackJson).HasColumnName("grading_feedback_json").HasColumnType("nvarchar(max)").IsRequired(false);
        builder.Property(x => x.AiHintUsed).HasColumnName("ai_hint_used").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.AiHintUsed).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.GradedByTeacherId).HasColumnName("graded_by_teacher_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.RespondedAt).HasColumnName("responded_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.RespondedAt).HasPrecision(3);
        builder.Property(x => x.RespondedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.GradedAt).HasColumnName("graded_at").HasColumnType("datetime2(3)").IsRequired(false);
        builder.Property(x => x.GradedAt).HasPrecision(3);
        builder.HasIndex(new[] { "AssessmentItemId", "QuestionStepId", "AttemptNo" }).HasDatabaseName("UX_response_assessment_step_attempt").IsUnique().HasFilter(@"([assessment_item_id] IS NOT NULL)");
        builder.HasIndex(new[] { "LearningSessionId", "PracticeQuestionId" }).HasDatabaseName("IX_response_practice").HasFilter(@"([learning_session_id] IS NOT NULL)");
        builder.HasOne<AssessmentItem>().WithMany().HasForeignKey(x => x.AssessmentItemId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learner_r__asses__15DA3E5D").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Question>().WithMany().HasForeignKey(x => x.PracticeQuestionId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learner_r__pract__16CE6296").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<QuestionStep>().WithMany().HasForeignKey(x => x.QuestionStepId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__learner_r__quest__17C286CF").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_response_practice", "UX_response_assessment_step_attempt" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class ReadinessSnapshotConfiguration : IEntityTypeConfiguration<ReadinessSnapshot>
{
    public void Configure(EntityTypeBuilder<ReadinessSnapshot> builder)
    {
        builder.ToTable("readiness_snapshots", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_readiness_components", @"([active_components_count]>=(0) AND [total_components_count]>=[active_components_count])");
            table.HasCheckConstraint("CK_readiness_json", @"(isjson([breakdown_json])=(1))");
            table.HasCheckConstraint("CK_readiness_confidence", @"([confidence_percent] IS NULL OR [confidence_percent]>=(0) AND [confidence_percent]<=(100))");
            table.HasCheckConstraint("CK_readiness_score", @"([readiness_score]>=(0) AND [readiness_score]<=(100))");
        });
        builder.HasKey(x => x.Id).HasName("PK_readiness_snapshots");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.StudentTargetId).HasColumnName("student_target_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.AssessmentId).HasColumnName("assessment_id").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.ReadinessScore).HasColumnName("readiness_score").HasColumnType("decimal(5,2)").IsRequired(true);
        builder.Property(x => x.ReadinessScore).HasPrecision(5, 2);
        builder.Property(x => x.ConfidencePercent).HasColumnName("confidence_percent").HasColumnType("decimal(5,2)").IsRequired(false);
        builder.Property(x => x.ConfidencePercent).HasPrecision(5, 2);
        builder.Property(x => x.ActiveComponentsCount).HasColumnName("active_components_count").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.TotalComponentsCount).HasColumnName("total_components_count").HasColumnType("int").IsRequired(true);
        builder.Property(x => x.IsPilotNormalized).HasColumnName("is_pilot_normalized").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsPilotNormalized).HasDefaultValueSql(@"((0))");
        builder.Property(x => x.Label).HasColumnName("label").HasColumnType("nvarchar(128)").IsRequired(true);
        builder.Property(x => x.Label).HasMaxLength(128).IsUnicode(true);
        builder.Property(x => x.BreakdownJson).HasColumnName("breakdown_json").HasColumnType("nvarchar(max)").IsRequired(true);
        builder.Property(x => x.BreakdownJson).HasDefaultValueSql(@"(N'{}')");
        builder.Property(x => x.FormulaVersion).HasColumnName("formula_version").HasColumnType("varchar(32)").IsRequired(true);
        builder.Property(x => x.FormulaVersion).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.FormulaVersion).HasDefaultValueSql(@"('v1')");
        builder.Property(x => x.CalculatedAt).HasColumnName("calculated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CalculatedAt).HasPrecision(3);
        builder.Property(x => x.CalculatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "StudentTargetId", "CalculatedAt" }).HasDatabaseName("IX_readiness_target_time").IsDescending(new[] { false, true });
        builder.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__readiness__asses__6BAEFA67").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<LearnerAdmissionTarget>().WithMany().HasForeignKey(x => x.StudentTargetId).HasPrincipalKey(x => x.Id).HasConstraintName("FK__readiness__stude__6ABAD62E").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_readiness_target_time" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SchoolConfiguration : IEntityTypeConfiguration<School>
{
    public void Configure(EntityTypeBuilder<School> builder)
    {
        builder.ToTable("schools", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.HasCheckConstraint("CK_schools_code_nonempty", @"(len(ltrim(rtrim([code])))>(0))");
            table.HasCheckConstraint("CK_schools_name_nonempty", @"(len(ltrim(rtrim([name])))>(0))");
            table.HasCheckConstraint("CK_schools_school_type", @"([school_type] IS NULL OR ([school_type]='UNKNOWN' OR [school_type]='OTHER' OR [school_type]='GENERAL' OR [school_type]='SPECIALIZED'))");
            table.HasCheckConstraint("CK_schools_verification", @"([verification]='UNVERIFIED' OR [verification]='VERIFIED' OR [verification]='ACCEPTED_UNRESOLVED')");
        });
        builder.HasKey(x => x.Id).HasName("PK_schools");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("varchar(64)").IsRequired(true);
        builder.Property(x => x.Code).HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("nvarchar(250)").IsRequired(true);
        builder.Property(x => x.Name).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.ProvinceCode).HasColumnName("province_code").HasColumnType("varchar(32)").IsRequired(false);
        builder.Property(x => x.ProvinceCode).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.Address).HasColumnName("address").HasColumnType("nvarchar(500)").IsRequired(false);
        builder.Property(x => x.Address).HasMaxLength(500).IsUnicode(true);
        builder.Property(x => x.SchoolType).HasColumnName("school_type").HasColumnType("varchar(32)").IsRequired(false);
        builder.Property(x => x.SchoolType).HasMaxLength(32).IsUnicode(false);
        builder.Property(x => x.ManagingAuthority).HasColumnName("managing_authority").HasColumnType("nvarchar(250)").IsRequired(false);
        builder.Property(x => x.ManagingAuthority).HasMaxLength(250).IsUnicode(true);
        builder.Property(x => x.LevelCode).HasColumnName("level_code").HasColumnType("varchar(10)").HasMaxLength(10).IsUnicode(false).IsRequired(true).HasDefaultValue("OTHER");
        builder.Property(x => x.Verification).HasColumnName("verification").HasColumnType("varchar(16)").HasMaxLength(16).IsUnicode(false).IsRequired(true).HasDefaultValue("UNVERIFIED");
        builder.Property(x => x.SourceId).HasColumnName("source_id").HasColumnType("varchar(256)").HasMaxLength(256).IsUnicode(false);
        builder.Property(x => x.SourceProvider).HasColumnName("source_provider").HasColumnType("varchar(80)").HasMaxLength(80).IsUnicode(false);
        builder.Property(x => x.SourceUrl).HasColumnName("source_url").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.SourceUpdatedAt).HasColumnName("source_updated_at").HasColumnType("date").IsRequired(false);
        builder.Property(x => x.SourceVersion).HasColumnName("source_version").HasColumnType("varchar(64)").HasMaxLength(64).IsUnicode(false);
        builder.Property(x => x.WardCode).HasColumnName("ward_code").HasColumnType("char(5)").HasMaxLength(5).IsUnicode(false);
        builder.Property(x => x.VerifiedBy).HasColumnName("verified_by").HasColumnType("uniqueidentifier").IsRequired(false);
        builder.Property(x => x.VerifiedAt).HasColumnName("verified_at").HasColumnType("datetime2(3)").HasPrecision(3).IsRequired(false);
        builder.Property(x => x.VerificationNote).HasColumnName("verification_note").HasColumnType("nvarchar(1000)").HasMaxLength(1000).IsUnicode(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.UpdatedAt).HasPrecision(3);
        builder.Property(x => x.UpdatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ProvinceCode", "IsActive" }).HasDatabaseName("IX_schools_province_active").IncludeProperties("Code", "Name");
        builder.HasIndex(new[] { "Code" }).HasDatabaseName("UQ_schools_code").IsUnique();
        builder.HasIndex(new[] { "SourceProvider", "SourceId" }).HasDatabaseName("UX_schools_provider_source").IsUnique().HasFilter(@"[source_id] IS NOT NULL");
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_schools_province_active", "UQ_schools_code", "UX_schools_provider_source" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}

internal sealed class SchoolExamOfferingConfiguration : IEntityTypeConfiguration<SchoolExamOffering>
{
    public void Configure(EntityTypeBuilder<SchoolExamOffering> builder)
    {
        builder.ToTable("school_exam_offerings", "dbo", table => table.ExcludeFromMigrations());
        builder.HasKey(x => x.Id).HasName("PK_school_exam_offerings");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.Id).HasDefaultValueSql(@"(newsequentialid())");
        builder.Property(x => x.SchoolId).HasColumnName("school_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.ExamTrackId).HasColumnName("exam_track_id").HasColumnType("uniqueidentifier").IsRequired(true);
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnType("bit").IsRequired(true);
        builder.Property(x => x.IsActive).HasDefaultValueSql(@"((1))");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("datetime2(3)").IsRequired(true);
        builder.Property(x => x.CreatedAt).HasPrecision(3);
        builder.Property(x => x.CreatedAt).HasDefaultValueSql(@"(sysutcdatetime())");
        builder.HasIndex(new[] { "ExamTrackId", "IsActive" }).HasDatabaseName("IX_school_exam_offerings_track_active").IncludeProperties("SchoolId");
        builder.HasIndex(new[] { "SchoolId", "ExamTrackId" }).HasDatabaseName("UQ_school_exam_offerings_school_track").IsUnique();
        builder.HasOne<ExamTrack>().WithMany().HasForeignKey(x => x.ExamTrackId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_school_exam_offerings_exam_track").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<School>().WithMany().HasForeignKey(x => x.SchoolId).HasPrincipalKey(x => x.Id).HasConstraintName("FK_school_exam_offerings_school").OnDelete(DeleteBehavior.NoAction);
        var databaseIndexes = new HashSet<string>(StringComparer.Ordinal) { "IX_school_exam_offerings_track_active", "UQ_school_exam_offerings_school_track" };
        foreach (var index in builder.Metadata.GetIndexes().Where(index => index.GetDatabaseName() is null || !databaseIndexes.Contains(index.GetDatabaseName()!)).ToArray())
            builder.Metadata.RemoveIndex(index);
    }
}
