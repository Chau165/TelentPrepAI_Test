-- =============================================================================
-- Migration 006: AI Interactive Builder & Student Interactive Learning Runtime
-- Scope: Strictly additive, idempotent, transactional SQL Server DDL.
-- Does NOT modify or drop any of the 60 core baseline tables or migrations 003-005.
-- Retention Policy:
--   - canonical_lesson_snapshots & interactive_activity_versions: immutable audit lineage.
--   - interactive_activity_attempts: student-scoped; eligible for opt-out/deletion per minor privacy policy.
-- Rollback Strategy (manual, approved maintenance window only):
--   DROP TABLE IF EXISTS dbo.interactive_activity_attempts;
--   DROP TABLE IF EXISTS dbo.interactive_activity_reviews;
--   DROP TABLE IF EXISTS dbo.interactive_activity_versions;
--   DROP TABLE IF EXISTS dbo.interactive_generation_jobs;
--   DROP TABLE IF EXISTS dbo.interactive_activities;
--   DROP TABLE IF EXISTS dbo.canonical_lesson_snapshots;
-- =============================================================================
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.academic_flows', N'U') IS NULL
   OR OBJECT_ID(N'dbo.curriculum_versions', N'U') IS NULL
   OR OBJECT_ID(N'dbo.lesson_contents', N'U') IS NULL
   OR OBJECT_ID(N'dbo.subjects', N'U') IS NULL
   OR OBJECT_ID(N'dbo.users', N'U') IS NULL
    THROW 51000, 'Baseline tables and migration 004/005 are required before applying migration 006.', 1;

BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.canonical_lesson_snapshots', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.canonical_lesson_snapshots (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_canonical_lesson_snapshots PRIMARY KEY,
        flow_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.academic_flows(Id),
        flow_revision INT NOT NULL CHECK (flow_revision >= 1),
        academic_owner_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        school_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.schools(id),
        exam_track_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.exam_tracks(id),
        curriculum_version_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.curriculum_versions(id),
        curriculum_unit_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.curriculum_units(id),
        lesson_content_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.lesson_contents(id),
        lesson_version INT NOT NULL CHECK (lesson_version >= 1),
        lesson_title NVARCHAR(500) NOT NULL,
        subject_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.subjects(id),
        subject_code VARCHAR(64) NOT NULL,
        subject_name NVARCHAR(150) NOT NULL,
        grade TINYINT NOT NULL CHECK (grade BETWEEN 1 AND 12),
        locale VARCHAR(16) NOT NULL,
        domain_id UNIQUEIDENTIFIER NULL,
        domain_name NVARCHAR(200) NOT NULL,
        topic_id UNIQUEIDENTIFIER NULL,
        topic_name NVARCHAR(200) NOT NULL,
        skill_ids_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(skill_ids_json) = 1),
        taxonomy_confidence VARCHAR(48) NOT NULL CHECK (taxonomy_confidence IN ('EXPLICIT_VERIFIED', 'OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION')),
        requires_skill_confirmation BIT NOT NULL DEFAULT 0,
        source_file_hash VARCHAR(128) NOT NULL,
        lesson_content_hash CHAR(64) NOT NULL,
        provenance_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(provenance_json) = 1),
        snapshot_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(snapshot_json) = 1),
        created_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE UNIQUE INDEX UQ_canonical_snapshot_flow_lesson_hash
        ON dbo.canonical_lesson_snapshots(flow_id, lesson_content_id, lesson_content_hash);
    CREATE INDEX IX_canonical_snapshot_curriculum
        ON dbo.canonical_lesson_snapshots(curriculum_version_id);
END;

IF OBJECT_ID(N'dbo.interactive_activities', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.interactive_activities (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_interactive_activities PRIMARY KEY,
        snapshot_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.canonical_lesson_snapshots(id),
        flow_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.academic_flows(Id),
        curriculum_version_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.curriculum_versions(id),
        lesson_content_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.lesson_contents(id),
        lesson_version INT NOT NULL CHECK (lesson_version >= 1),
        lesson_hash CHAR(64) NOT NULL,
        subject_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.subjects(id),
        subject_code VARCHAR(64) NOT NULL,
        subject_name NVARCHAR(150) NOT NULL,
        grade TINYINT NOT NULL CHECK (grade BETWEEN 1 AND 12),
        activity_type VARCHAR(64) NOT NULL,
        schema_version VARCHAR(16) NOT NULL,
        title NVARCHAR(300) NOT NULL,
        status VARCHAR(24) NOT NULL CHECK (status IN ('DRAFT', 'IN_REVIEW', 'APPROVED', 'PUBLISHED', 'UNPUBLISHED', 'STALE', 'BLOCKED', 'REJECTED')),
        validation_state VARCHAR(32) NOT NULL CHECK (validation_state IN ('MECHANICALLY_VALID', 'ACADEMICALLY_VERIFIED', 'UNSUPPORTED', 'BLOCKED', 'REQUIRES_MANUAL_REVIEW')),
        current_version_no INT NOT NULL CHECK (current_version_no >= 1),
        is_stale BIT NOT NULL DEFAULT 0,
        stale_reason NVARCHAR(500) NULL,
        skill_ids_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(skill_ids_json) = 1),
        academic_owner_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        school_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.schools(id),
        exam_track_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.exam_tracks(id),
        approved_by UNIQUEIDENTIFIER NULL REFERENCES dbo.users(id),
        approved_at DATETIME2(3) NULL,
        published_by UNIQUEIDENTIFIER NULL REFERENCES dbo.users(id),
        published_at DATETIME2(3) NULL,
        created_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        updated_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_interactive_activities_status_subject
        ON dbo.interactive_activities(status, subject_code, curriculum_version_id);
    CREATE INDEX IX_interactive_activities_lesson
        ON dbo.interactive_activities(lesson_content_id);
END;

IF OBJECT_ID(N'dbo.interactive_generation_jobs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.interactive_generation_jobs (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_interactive_generation_jobs PRIMARY KEY,
        deduplication_key VARCHAR(128) NOT NULL,
        snapshot_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.canonical_lesson_snapshots(id),
        flow_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.academic_flows(Id),
        lesson_content_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.lesson_contents(id),
        schema_version VARCHAR(16) NOT NULL,
        generator_version VARCHAR(32) NOT NULL,
        trigger_kind VARCHAR(32) NOT NULL CHECK (trigger_kind IN ('AUTO_ON_APPROVAL', 'MANUAL_REGENERATE')),
        status VARCHAR(24) NOT NULL CHECK (status IN ('QUEUED', 'RUNNING', 'COMPLETED', 'FAILED', 'BLOCKED', 'CANCELLED')),
        attempt_count INT NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
        max_attempts INT NOT NULL DEFAULT 3 CHECK (max_attempts >= 1),
        lease_owner VARCHAR(128) NULL,
        lease_expires_at DATETIME2(3) NULL,
        provider_name VARCHAR(64) NULL,
        used_fallback_template BIT NOT NULL DEFAULT 0,
        prompt_tokens INT NOT NULL DEFAULT 0 CHECK (prompt_tokens >= 0),
        completion_tokens INT NOT NULL DEFAULT 0 CHECK (completion_tokens >= 0),
        estimated_cost_usd DECIMAL(10, 6) NOT NULL DEFAULT 0 CHECK (estimated_cost_usd >= 0),
        error_code VARCHAR(64) NULL,
        error_message NVARCHAR(1000) NULL,
        result_activity_id UNIQUEIDENTIFIER NULL REFERENCES dbo.interactive_activities(id),
        requested_by UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        created_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME(),
        started_at DATETIME2(3) NULL,
        completed_at DATETIME2(3) NULL,
        updated_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE UNIQUE INDEX UQ_interactive_jobs_dedup_key
        ON dbo.interactive_generation_jobs(deduplication_key);
    CREATE INDEX IX_interactive_jobs_status_lease
        ON dbo.interactive_generation_jobs(status, lease_expires_at);
END;

IF OBJECT_ID(N'dbo.interactive_activity_versions', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.interactive_activity_versions (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_interactive_activity_versions PRIMARY KEY,
        activity_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.interactive_activities(id),
        version_no INT NOT NULL CHECK (version_no >= 1),
        snapshot_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.canonical_lesson_snapshots(id),
        job_id UNIQUEIDENTIFIER NULL REFERENCES dbo.interactive_generation_jobs(id),
        spec_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(spec_json) = 1),
        public_spec_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(public_spec_json) = 1),
        validation_report_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(validation_report_json) = 1),
        change_summary NVARCHAR(500) NOT NULL,
        created_by UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        created_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE UNIQUE INDEX UQ_interactive_activity_version
        ON dbo.interactive_activity_versions(activity_id, version_no);
END;

IF OBJECT_ID(N'dbo.interactive_activity_reviews', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.interactive_activity_reviews (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_interactive_activity_reviews PRIMARY KEY,
        activity_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.interactive_activities(id),
        version_no INT NOT NULL CHECK (version_no >= 1),
        reviewer_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        decision VARCHAR(32) NOT NULL CHECK (decision IN ('APPROVE', 'REJECT', 'REQUEST_CHANGES', 'PUBLISH', 'UNPUBLISH', 'MARK_STALE')),
        note NVARCHAR(2000) NOT NULL,
        evidence_json NVARCHAR(MAX) NULL CHECK (evidence_json IS NULL OR ISJSON(evidence_json) = 1),
        created_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE INDEX IX_interactive_activity_reviews_activity
        ON dbo.interactive_activity_reviews(activity_id, created_at);
END;

IF OBJECT_ID(N'dbo.interactive_activity_attempts', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.interactive_activity_attempts (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_interactive_activity_attempts PRIMARY KEY,
        idempotency_key VARCHAR(128) NOT NULL,
        activity_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.interactive_activities(id),
        activity_version_no INT NOT NULL CHECK (activity_version_no >= 1),
        student_id UNIQUEIDENTIFIER NOT NULL REFERENCES dbo.users(id),
        learning_session_id UNIQUEIDENTIFIER NULL REFERENCES dbo.learning_sessions(id),
        skill_ids_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(skill_ids_json) = 1),
        submitted_payload_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(submitted_payload_json) = 1),
        grading_result_json NVARCHAR(MAX) NOT NULL CHECK (ISJSON(grading_result_json) = 1),
        score DECIMAL(6, 2) NOT NULL CHECK (score >= 0),
        max_score DECIMAL(6, 2) NOT NULL CHECK (max_score > 0),
        is_passed BIT NOT NULL,
        attempt_no INT NOT NULL CHECK (attempt_no >= 1),
        evidence_record_ids_json NVARCHAR(MAX) NULL CHECK (evidence_record_ids_json IS NULL OR ISJSON(evidence_record_ids_json) = 1),
        submitted_at DATETIME2(3) NOT NULL DEFAULT SYSUTCDATETIME()
    );
    CREATE UNIQUE INDEX UQ_interactive_attempts_idempotency
        ON dbo.interactive_activity_attempts(student_id, activity_id, idempotency_key);
    CREATE INDEX IX_interactive_attempts_student_time
        ON dbo.interactive_activity_attempts(student_id, submitted_at);
END;

COMMIT TRANSACTION;
