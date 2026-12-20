using Microsoft.EntityFrameworkCore;

namespace TPAI.Module.ExamReadiness.Interactive.Infrastructure;

/// <summary>
/// Dedicated EF Core DbContext for additive migration 006 (Interactive Builder & Student Interactive Runtime).
/// Kept separate from the 4 core 60-table DbContexts so existing schema parity tests stay unaffected.
/// </summary>
public sealed class InteractiveDbContext(DbContextOptions<InteractiveDbContext> options) : DbContext(options)
{
    public DbSet<CanonicalLessonSnapshotEntity> CanonicalLessonSnapshots => Set<CanonicalLessonSnapshotEntity>();
    public DbSet<InteractiveGenerationJobEntity> GenerationJobs => Set<InteractiveGenerationJobEntity>();
    public DbSet<InteractiveActivityEntity> Activities => Set<InteractiveActivityEntity>();
    public DbSet<InteractiveActivityVersionEntity> ActivityVersions => Set<InteractiveActivityVersionEntity>();
    public DbSet<InteractiveActivityReviewEntity> ActivityReviews => Set<InteractiveActivityReviewEntity>();
    public DbSet<InteractiveActivityAttemptEntity> ActivityAttempts => Set<InteractiveActivityAttemptEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CanonicalLessonSnapshotEntity>(b =>
        {
            b.ToTable("canonical_lesson_snapshots", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_canonical_lesson_snapshots");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.FlowId).HasColumnName("flow_id");
            b.Property(x => x.FlowRevision).HasColumnName("flow_revision");
            b.Property(x => x.AcademicOwnerId).HasColumnName("academic_owner_id");
            b.Property(x => x.SchoolId).HasColumnName("school_id");
            b.Property(x => x.ExamTrackId).HasColumnName("exam_track_id");
            b.Property(x => x.CurriculumVersionId).HasColumnName("curriculum_version_id");
            b.Property(x => x.CurriculumUnitId).HasColumnName("curriculum_unit_id");
            b.Property(x => x.LessonContentId).HasColumnName("lesson_content_id");
            b.Property(x => x.LessonVersion).HasColumnName("lesson_version");
            b.Property(x => x.LessonTitle).HasColumnName("lesson_title").HasMaxLength(500);
            b.Property(x => x.SubjectId).HasColumnName("subject_id");
            b.Property(x => x.SubjectCode).HasColumnName("subject_code").HasMaxLength(64);
            b.Property(x => x.SubjectName).HasColumnName("subject_name").HasMaxLength(150);
            b.Property(x => x.Grade).HasColumnName("grade");
            b.Property(x => x.Locale).HasColumnName("locale").HasMaxLength(16);
            b.Property(x => x.DomainId).HasColumnName("domain_id");
            b.Property(x => x.DomainName).HasColumnName("domain_name").HasMaxLength(200);
            b.Property(x => x.TopicId).HasColumnName("topic_id");
            b.Property(x => x.TopicName).HasColumnName("topic_name").HasMaxLength(200);
            b.Property(x => x.SkillIdsJson).HasColumnName("skill_ids_json");
            b.Property(x => x.TaxonomyConfidence).HasColumnName("taxonomy_confidence").HasMaxLength(48);
            b.Property(x => x.RequiresSkillConfirmation).HasColumnName("requires_skill_confirmation");
            b.Property(x => x.SourceFileHash).HasColumnName("source_file_hash").HasMaxLength(128);
            b.Property(x => x.LessonContentHash).HasColumnName("lesson_content_hash").HasMaxLength(64);
            b.Property(x => x.ProvenanceJson).HasColumnName("provenance_json");
            b.Property(x => x.SnapshotJson).HasColumnName("snapshot_json");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasIndex(x => new { x.FlowId, x.LessonContentId, x.LessonContentHash })
                .IsUnique()
                .HasDatabaseName("UQ_canonical_snapshot_flow_lesson_hash");
            b.HasIndex(x => x.CurriculumVersionId).HasDatabaseName("IX_canonical_snapshot_curriculum");
        });

        modelBuilder.Entity<InteractiveGenerationJobEntity>(b =>
        {
            b.ToTable("interactive_generation_jobs", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_interactive_generation_jobs");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.DeduplicationKey).HasColumnName("deduplication_key").HasMaxLength(128);
            b.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
            b.Property(x => x.FlowId).HasColumnName("flow_id");
            b.Property(x => x.LessonContentId).HasColumnName("lesson_content_id");
            b.Property(x => x.SchemaVersion).HasColumnName("schema_version").HasMaxLength(16);
            b.Property(x => x.GeneratorVersion).HasColumnName("generator_version").HasMaxLength(32);
            b.Property(x => x.TriggerKind).HasColumnName("trigger_kind").HasMaxLength(32);
            b.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            b.Property(x => x.AttemptCount).HasColumnName("attempt_count");
            b.Property(x => x.MaxAttempts).HasColumnName("max_attempts");
            b.Property(x => x.LeaseOwner).HasColumnName("lease_owner").HasMaxLength(128);
            b.Property(x => x.LeaseExpiresAt).HasColumnName("lease_expires_at");
            b.Property(x => x.ProviderName).HasColumnName("provider_name").HasMaxLength(64);
            b.Property(x => x.UsedFallbackTemplate).HasColumnName("used_fallback_template");
            b.Property(x => x.PromptTokens).HasColumnName("prompt_tokens");
            b.Property(x => x.CompletionTokens).HasColumnName("completion_tokens");
            b.Property(x => x.EstimatedCostUsd).HasColumnName("estimated_cost_usd").HasPrecision(10, 6);
            b.Property(x => x.ErrorCode).HasColumnName("error_code").HasMaxLength(64);
            b.Property(x => x.ErrorMessage).HasColumnName("error_message").HasMaxLength(1000);
            b.Property(x => x.ResultActivityId).HasColumnName("result_activity_id");
            b.Property(x => x.RequestedBy).HasColumnName("requested_by");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.StartedAt).HasColumnName("started_at");
            b.Property(x => x.CompletedAt).HasColumnName("completed_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.HasIndex(x => x.DeduplicationKey).IsUnique().HasDatabaseName("UQ_interactive_jobs_dedup_key");
            b.HasIndex(x => new { x.Status, x.LeaseExpiresAt }).HasDatabaseName("IX_interactive_jobs_status_lease");
            b.HasOne<CanonicalLessonSnapshotEntity>().WithMany().HasForeignKey(x => x.SnapshotId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<InteractiveActivityEntity>(b =>
        {
            b.ToTable("interactive_activities", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_interactive_activities");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
            b.Property(x => x.FlowId).HasColumnName("flow_id");
            b.Property(x => x.CurriculumVersionId).HasColumnName("curriculum_version_id");
            b.Property(x => x.LessonContentId).HasColumnName("lesson_content_id");
            b.Property(x => x.LessonVersion).HasColumnName("lesson_version");
            b.Property(x => x.LessonHash).HasColumnName("lesson_hash").HasMaxLength(64);
            b.Property(x => x.SubjectId).HasColumnName("subject_id");
            b.Property(x => x.SubjectCode).HasColumnName("subject_code").HasMaxLength(64);
            b.Property(x => x.SubjectName).HasColumnName("subject_name").HasMaxLength(150);
            b.Property(x => x.Grade).HasColumnName("grade");
            b.Property(x => x.ActivityType).HasColumnName("activity_type").HasMaxLength(64);
            b.Property(x => x.SchemaVersion).HasColumnName("schema_version").HasMaxLength(16);
            b.Property(x => x.Title).HasColumnName("title").HasMaxLength(300);
            b.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            b.Property(x => x.ValidationState).HasColumnName("validation_state").HasMaxLength(32);
            b.Property(x => x.CurrentVersionNo).HasColumnName("current_version_no");
            b.Property(x => x.IsStale).HasColumnName("is_stale");
            b.Property(x => x.StaleReason).HasColumnName("stale_reason").HasMaxLength(500);
            b.Property(x => x.SkillIdsJson).HasColumnName("skill_ids_json");
            b.Property(x => x.AcademicOwnerId).HasColumnName("academic_owner_id");
            b.Property(x => x.SchoolId).HasColumnName("school_id");
            b.Property(x => x.ExamTrackId).HasColumnName("exam_track_id");
            b.Property(x => x.ApprovedBy).HasColumnName("approved_by");
            b.Property(x => x.ApprovedAt).HasColumnName("approved_at");
            b.Property(x => x.PublishedBy).HasColumnName("published_by");
            b.Property(x => x.PublishedAt).HasColumnName("published_at");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            b.HasIndex(x => new { x.Status, x.SubjectCode, x.CurriculumVersionId }).HasDatabaseName("IX_interactive_activities_status_subject");
            b.HasIndex(x => x.LessonContentId).HasDatabaseName("IX_interactive_activities_lesson");
            b.HasOne<CanonicalLessonSnapshotEntity>().WithMany().HasForeignKey(x => x.SnapshotId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<InteractiveActivityVersionEntity>(b =>
        {
            b.ToTable("interactive_activity_versions", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_interactive_activity_versions");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActivityId).HasColumnName("activity_id");
            b.Property(x => x.VersionNo).HasColumnName("version_no");
            b.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
            b.Property(x => x.JobId).HasColumnName("job_id");
            b.Property(x => x.SpecJson).HasColumnName("spec_json");
            b.Property(x => x.PublicSpecJson).HasColumnName("public_spec_json");
            b.Property(x => x.ValidationReportJson).HasColumnName("validation_report_json");
            b.Property(x => x.ChangeSummary).HasColumnName("change_summary").HasMaxLength(500);
            b.Property(x => x.CreatedBy).HasColumnName("created_by");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasIndex(x => new { x.ActivityId, x.VersionNo }).IsUnique().HasDatabaseName("UQ_interactive_activity_version");
            b.HasOne<InteractiveActivityEntity>().WithMany().HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<InteractiveActivityReviewEntity>(b =>
        {
            b.ToTable("interactive_activity_reviews", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_interactive_activity_reviews");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.ActivityId).HasColumnName("activity_id");
            b.Property(x => x.VersionNo).HasColumnName("version_no");
            b.Property(x => x.ReviewerId).HasColumnName("reviewer_id");
            b.Property(x => x.Decision).HasColumnName("decision").HasMaxLength(32);
            b.Property(x => x.Note).HasColumnName("note").HasMaxLength(2000);
            b.Property(x => x.EvidenceJson).HasColumnName("evidence_json");
            b.Property(x => x.CreatedAt).HasColumnName("created_at");
            b.HasIndex(x => new { x.ActivityId, x.CreatedAt }).HasDatabaseName("IX_interactive_activity_reviews_activity");
            b.HasOne<InteractiveActivityEntity>().WithMany().HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<InteractiveActivityAttemptEntity>(b =>
        {
            b.ToTable("interactive_activity_attempts", "dbo", t => t.ExcludeFromMigrations());
            b.HasKey(x => x.Id).HasName("PK_interactive_activity_attempts");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(128);
            b.Property(x => x.ActivityId).HasColumnName("activity_id");
            b.Property(x => x.ActivityVersionNo).HasColumnName("activity_version_no");
            b.Property(x => x.StudentId).HasColumnName("student_id");
            b.Property(x => x.LearningSessionId).HasColumnName("learning_session_id");
            b.Property(x => x.SkillIdsJson).HasColumnName("skill_ids_json");
            b.Property(x => x.SubmittedPayloadJson).HasColumnName("submitted_payload_json");
            b.Property(x => x.GradingResultJson).HasColumnName("grading_result_json");
            b.Property(x => x.Score).HasColumnName("score").HasPrecision(6, 2);
            b.Property(x => x.MaxScore).HasColumnName("max_score").HasPrecision(6, 2);
            b.Property(x => x.IsPassed).HasColumnName("is_passed");
            b.Property(x => x.AttemptNo).HasColumnName("attempt_no");
            b.Property(x => x.EvidenceRecordIdsJson).HasColumnName("evidence_record_ids_json");
            b.Property(x => x.SubmittedAt).HasColumnName("submitted_at");
            b.HasIndex(x => new { x.StudentId, x.ActivityId, x.IdempotencyKey }).IsUnique().HasDatabaseName("UQ_interactive_attempts_idempotency");
            b.HasIndex(x => new { x.StudentId, x.SubmittedAt }).HasDatabaseName("IX_interactive_attempts_student_time");
            b.HasOne<InteractiveActivityEntity>().WithMany().HasForeignKey(x => x.ActivityId).OnDelete(DeleteBehavior.NoAction);
        });
    }
}
