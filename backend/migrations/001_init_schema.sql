-- =============================================================================
-- TalentPrep AI (TPAI) — 001_init_schema.sql
-- PostgreSQL 16 DDL for all 32 Modular Monolith tables, enums, constraints & triggers
-- All timestamps use TIMESTAMPTZ (UTC).
-- =============================================================================

-- Enum types required by Scheduling & Quota Ledger
DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'slot_type') THEN
        CREATE TYPE slot_type AS ENUM (
            'TEACHER_1_1',
            'TEACHER_GROUP',
            'SUPPORTER',
            'HUB_SEAT',
            'ONLINE_ROOM'
        );
    END IF;

    IF NOT EXISTS (SELECT 1 FROM pg_type WHERE typname = 'ledger_entry') THEN
        CREATE TYPE ledger_entry AS ENUM (
            'CREDIT',
            'LOCK',
            'CONSUME',
            'FORFEIT',
            'REFUND',
            'EXPIRE',
            'CONVERT'
        );
    END IF;
END $$;

-- =============================================================================
-- MODULE 4: PLATFORM & WORKSPACES (9 tables)
-- =============================================================================

-- 1. users
CREATE TABLE users (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    email VARCHAR(255) NOT NULL UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    full_name VARCHAR(200) NOT NULL,
    role VARCHAR(32) NOT NULL CHECK (role IN ('STUDENT', 'PARENT', 'SUPPORTER', 'TEACHER', 'ADMIN')),
    phone VARCHAR(32) NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 2. guardian_links
CREATE TABLE guardian_links (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    parent_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    relationship VARCHAR(64) NOT NULL DEFAULT 'PARENT',
    status VARCHAR(32) NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('PENDING', 'ACTIVE', 'REVOKED')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_guardian_link_pair UNIQUE (parent_id, student_id),
    CONSTRAINT chk_guardian_distinct CHECK (parent_id <> student_id)
);

-- 3. guardian_consents
CREATE TABLE guardian_consents (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    parent_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    consent_type VARCHAR(64) NOT NULL,
    is_granted BOOLEAN NOT NULL DEFAULT FALSE,
    granted_at TIMESTAMPTZ NULL,
    revoked_at TIMESTAMPTZ NULL,
    ip_address VARCHAR(64) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 4. staff_assignments
CREATE TABLE staff_assignments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    staff_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    staff_role VARCHAR(32) NOT NULL CHECK (staff_role IN ('SUPPORTER', 'TEACHER')),
    is_primary BOOLEAN NOT NULL DEFAULT TRUE,
    assigned_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    ended_at TIMESTAMPTZ NULL
);

-- =============================================================================
-- MODULE 1: LEARNING & ADAPTIVE (5 core tables first; ai_conversations/ai_usage_logs after questions)
-- =============================================================================

-- 5. skills
CREATE TABLE skills (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(64) NOT NULL UNIQUE,
    name VARCHAR(200) NOT NULL,
    subject VARCHAR(64) NOT NULL,
    grade_level INT NOT NULL DEFAULT 9,
    description TEXT NOT NULL DEFAULT '',
    difficulty_tier INT NOT NULL DEFAULT 1 CHECK (difficulty_tier BETWEEN 1 AND 5),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 6. skill_prerequisites
CREATE TABLE skill_prerequisites (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    skill_id UUID NOT NULL REFERENCES skills(id) ON DELETE CASCADE,
    prerequisite_skill_id UUID NOT NULL REFERENCES skills(id) ON DELETE CASCADE,
    min_mastery_threshold NUMERIC(5,2) NOT NULL DEFAULT 70.00,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_skill_prereq UNIQUE (skill_id, prerequisite_skill_id),
    CONSTRAINT chk_skill_prereq_no_self CHECK (skill_id <> prerequisite_skill_id)
);

-- 7. learning_plans
CREATE TABLE learning_plans (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    target_track_code VARCHAR(64) NOT NULL,
    weekly_goal_minutes INT NOT NULL DEFAULT 180 CHECK (weekly_goal_minutes > 0),
    current_focus_skill_id UUID NULL REFERENCES skills(id),
    status VARCHAR(32) NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE', 'PAUSED', 'COMPLETED')),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 8. mastery_records
CREATE TABLE mastery_records (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    skill_id UUID NOT NULL REFERENCES skills(id) ON DELETE CASCADE,
    mastery_score NUMERIC(5,2) NOT NULL DEFAULT 0.00 CHECK (mastery_score BETWEEN 0 AND 100),
    verification_status VARCHAR(32) NOT NULL DEFAULT 'UNVERIFIED' CHECK (verification_status IN ('UNVERIFIED', 'VERIFIED_MASTERY', 'NEEDS_REVIEW')),
    verified_by_teacher_id UUID NULL REFERENCES users(id),
    verified_at TIMESTAMPTZ NULL,
    consecutive_failures INT NOT NULL DEFAULT 0,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_mastery_student_skill UNIQUE (student_id, skill_id)
);

-- 9. evidence_records
CREATE TABLE evidence_records (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    skill_id UUID NOT NULL REFERENCES skills(id) ON DELETE CASCADE,
    source_type VARCHAR(32) NOT NULL CHECK (source_type IN ('PRACTICE', 'PLACEMENT', 'MOCK_EXAM', 'TEACHER_REVIEW')),
    source_id UUID NULL,
    is_correct BOOLEAN NOT NULL,
    score_delta NUMERIC(5,2) NOT NULL DEFAULT 0.00,
    recorded_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- =============================================================================
-- MODULE 3: EXAM & READINESS (7 tables)
-- =============================================================================

-- 10. admission_rule_sets
CREATE TABLE admission_rule_sets (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(64) NOT NULL UNIQUE,
    name VARCHAR(200) NOT NULL,
    version INT NOT NULL DEFAULT 1,
    academic_year INT NOT NULL,
    is_pilot BOOLEAN NOT NULL DEFAULT TRUE,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    published_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 11. exam_tracks
CREATE TABLE exam_tracks (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    rule_set_id UUID NOT NULL REFERENCES admission_rule_sets(id) ON DELETE CASCADE,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(200) NOT NULL,
    target_school_group VARCHAR(64) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT uq_exam_track_ruleset_code UNIQUE (rule_set_id, code)
);

-- 12. exam_components
CREATE TABLE exam_components (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    exam_track_id UUID NOT NULL REFERENCES exam_tracks(id) ON DELETE CASCADE,
    code VARCHAR(64) NOT NULL,
    name VARCHAR(200) NOT NULL,
    subject VARCHAR(64) NOT NULL,
    weight NUMERIC(6,2) NOT NULL CHECK (weight > 0),
    max_score NUMERIC(6,2) NOT NULL DEFAULT 10.00 CHECK (max_score > 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    display_order INT NOT NULL DEFAULT 1,
    CONSTRAINT uq_exam_component_track_code UNIQUE (exam_track_id, code)
);

-- 13. questions
CREATE TABLE questions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    skill_id UUID NOT NULL REFERENCES skills(id),
    exam_component_id UUID NULL REFERENCES exam_components(id),
    question_type VARCHAR(32) NOT NULL DEFAULT 'SCAFFOLDED' CHECK (question_type IN ('SCAFFOLDED', 'MCQ', 'PROOF_ESSAY')),
    difficulty INT NOT NULL DEFAULT 2 CHECK (difficulty BETWEEN 1 AND 5),
    prompt_latex TEXT NOT NULL,
    steps_jsonb JSONB NOT NULL DEFAULT '[]'::jsonb,
    answer_key JSONB NOT NULL DEFAULT '{}'::jsonb,
    static_hint_latex TEXT NOT NULL DEFAULT '',
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 14. assessments
CREATE TABLE assessments (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    exam_track_id UUID NOT NULL REFERENCES exam_tracks(id),
    assessment_type VARCHAR(32) NOT NULL CHECK (assessment_type IN ('PLACEMENT', 'MOCK_EXAM', 'PRACTICE_SET')),
    status VARCHAR(32) NOT NULL DEFAULT 'IN_PROGRESS' CHECK (status IN ('IN_PROGRESS', 'SUBMITTED', 'GRADED', 'EXPIRED')),
    started_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    submitted_at TIMESTAMPTZ NULL,
    expires_at TIMESTAMPTZ NULL,
    total_score NUMERIC(6,2) NULL
);

-- 15. learner_responses
CREATE TABLE learner_responses (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    assessment_id UUID NULL REFERENCES assessments(id) ON DELETE CASCADE,
    question_id UUID NOT NULL REFERENCES questions(id),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    step_index INT NOT NULL DEFAULT 0,
    submitted_answer_jsonb JSONB NOT NULL DEFAULT '{}'::jsonb,
    is_correct BOOLEAN NULL,
    awarded_score NUMERIC(6,2) NULL,
    graded_by_teacher_id UUID NULL REFERENCES users(id),
    responded_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 16. readiness_snapshots
CREATE TABLE readiness_snapshots (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    exam_track_id UUID NOT NULL REFERENCES exam_tracks(id),
    assessment_id UUID NULL REFERENCES assessments(id),
    readiness_score NUMERIC(5,2) NOT NULL CHECK (readiness_score BETWEEN 0 AND 100),
    active_components_count INT NOT NULL,
    total_components_count INT NOT NULL,
    is_pilot_normalized BOOLEAN NOT NULL DEFAULT TRUE,
    label VARCHAR(128) NOT NULL DEFAULT 'Pilot (2/3 thành phần)',
    breakdown_jsonb JSONB NOT NULL DEFAULT '{}'::jsonb,
    calculated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- =============================================================================
-- Remaining MODULE 1 tables referencing questions/skills
-- =============================================================================

-- 17. ai_conversations
CREATE TABLE ai_conversations (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    question_id UUID NULL REFERENCES questions(id),
    skill_id UUID NULL REFERENCES skills(id),
    current_step_index INT NOT NULL DEFAULT 0,
    messages_jsonb JSONB NOT NULL DEFAULT '[]'::jsonb,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 18. ai_usage_logs
CREATE TABLE ai_usage_logs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    conversation_id UUID NULL REFERENCES ai_conversations(id) ON DELETE SET NULL,
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    provider_model VARCHAR(128) NOT NULL,
    prompt_tokens INT NOT NULL DEFAULT 0,
    completion_tokens INT NOT NULL DEFAULT 0,
    latency_ms INT NOT NULL DEFAULT 0,
    used_fallback BOOLEAN NOT NULL DEFAULT FALSE,
    fallback_reason VARCHAR(255) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- =============================================================================
-- MODULE 2: COMMERCE & SCHEDULING (9 tables)
-- =============================================================================

-- 19. service_packages
CREATE TABLE service_packages (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    code VARCHAR(64) NOT NULL UNIQUE,
    name VARCHAR(200) NOT NULL,
    service_model VARCHAR(16) NOT NULL CHECK (service_model IN ('MODEL_A', 'MODEL_B')),
    description TEXT NOT NULL DEFAULT '',
    price_vnd BIGINT NOT NULL CHECK (price_vnd >= 0),
    duration_days INT NOT NULL CHECK (duration_days > 0),
    included_credits INT NOT NULL CHECK (included_credits >= 0),
    default_slot_type slot_type NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 20. orders
CREATE TABLE orders (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    buyer_id UUID NOT NULL REFERENCES users(id),
    student_id UUID NOT NULL REFERENCES users(id),
    package_id UUID NOT NULL REFERENCES service_packages(id),
    amount_vnd BIGINT NOT NULL CHECK (amount_vnd >= 0),
    status VARCHAR(32) NOT NULL DEFAULT 'PENDING' CHECK (status IN ('PENDING', 'PAID', 'FAILED', 'CANCELLED', 'REFUNDED')),
    payment_provider VARCHAR(64) NOT NULL DEFAULT 'SANDBOX',
    external_transaction_id VARCHAR(128) NULL UNIQUE,
    paid_at TIMESTAMPTZ NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 21. subscriptions
CREATE TABLE subscriptions (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    package_id UUID NOT NULL REFERENCES service_packages(id),
    order_id UUID NOT NULL REFERENCES orders(id),
    status VARCHAR(32) NOT NULL DEFAULT 'ACTIVE' CHECK (status IN ('ACTIVE', 'EXPIRED', 'CANCELLED')),
    starts_at TIMESTAMPTZ NOT NULL,
    expires_at TIMESTAMPTZ NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 22. invoices
CREATE TABLE invoices (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    order_id UUID NOT NULL UNIQUE REFERENCES orders(id),
    buyer_id UUID NOT NULL REFERENCES users(id),
    invoice_number VARCHAR(64) NOT NULL UNIQUE,
    total_vnd BIGINT NOT NULL CHECK (total_vnd >= 0),
    issued_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 23. package_entitlements
CREATE TABLE package_entitlements (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    subscription_id UUID NOT NULL REFERENCES subscriptions(id) ON DELETE CASCADE,
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    allowed_slot_type slot_type NOT NULL,
    total_credits INT NOT NULL CHECK (total_credits >= 0),
    available_credits INT NOT NULL CHECK (available_credits >= 0),
    locked_credits INT NOT NULL DEFAULT 0 CHECK (locked_credits >= 0),
    consumed_credits INT NOT NULL DEFAULT 0 CHECK (consumed_credits >= 0),
    expires_at TIMESTAMPTZ NOT NULL,
    is_expired BOOLEAN NOT NULL DEFAULT FALSE,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 24. availability_templates
CREATE TABLE availability_templates (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    provider_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    day_of_week INT NOT NULL CHECK (day_of_week BETWEEN 0 AND 6),
    start_time_utc TIME NOT NULL,
    end_time_utc TIME NOT NULL,
    slot_type slot_type NOT NULL,
    capacity INT NOT NULL DEFAULT 1 CHECK (capacity > 0),
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 25. slots
CREATE TABLE slots (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    provider_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    template_id UUID NULL REFERENCES availability_templates(id) ON DELETE SET NULL,
    slot_type slot_type NOT NULL,
    starts_at TIMESTAMPTZ NOT NULL,
    ends_at TIMESTAMPTZ NOT NULL,
    capacity INT NOT NULL DEFAULT 1,
    booked_count INT NOT NULL DEFAULT 0,
    status VARCHAR(32) NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN', 'FULL', 'CANCELLED', 'COMPLETED')),
    meeting_url VARCHAR(500) NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_slot_time_order CHECK (ends_at > starts_at),
    CONSTRAINT chk_slot_capacity CHECK (capacity > 0),
    CONSTRAINT chk_slot_booked_bounds CHECK (booked_count >= 0 AND booked_count <= capacity)
);

-- 26. bookings
CREATE TABLE bookings (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    slot_id UUID NOT NULL REFERENCES slots(id) ON DELETE CASCADE,
    entitlement_id UUID NOT NULL REFERENCES package_entitlements(id),
    rescheduled_from_booking_id UUID NULL REFERENCES bookings(id),
    status VARCHAR(32) NOT NULL DEFAULT 'CONFIRMED' CHECK (
        status IN ('CONFIRMED', 'COMPLETED', 'CANCELLED_BY_STUDENT', 'CANCELLED_BY_PROVIDER', 'NO_SHOW', 'RESCHEDULED')
    ),
    booked_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

CREATE UNIQUE INDEX uq_booking_student_slot
    ON bookings (student_id, slot_id)
    WHERE status = 'CONFIRMED';

-- 27. quota_ledgers (Append-Only Immutable Ledger)
CREATE TABLE quota_ledgers (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    entitlement_id UUID NOT NULL REFERENCES package_entitlements(id),
    student_id UUID NOT NULL REFERENCES users(id),
    booking_id UUID NULL REFERENCES bookings(id),
    entry_type ledger_entry NOT NULL,
    delta INT NOT NULL,
    reason VARCHAR(255) NOT NULL DEFAULT '',
    created_by UUID NULL REFERENCES users(id),
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    CONSTRAINT chk_ledger_delta_by_type CHECK (
        (entry_type = 'CREDIT' AND delta > 0) OR
        (entry_type = 'REFUND' AND delta > 0) OR
        (entry_type = 'LOCK' AND delta < 0) OR
        (entry_type = 'EXPIRE' AND delta <= 0) OR
        (entry_type = 'CONSUME' AND delta = 0) OR
        (entry_type = 'FORFEIT' AND delta = 0) OR
        (entry_type = 'CONVERT' AND delta <> 0)
    ),
    CONSTRAINT chk_ledger_booking_required CHECK (
        entry_type NOT IN ('LOCK', 'CONSUME', 'FORFEIT', 'REFUND')
        OR booking_id IS NOT NULL
    )
);

CREATE UNIQUE INDEX uq_ledger_one_lock
    ON quota_ledgers (booking_id)
    WHERE entry_type = 'LOCK';

CREATE UNIQUE INDEX uq_ledger_one_terminal
    ON quota_ledgers (booking_id)
    WHERE entry_type IN ('CONSUME', 'FORFEIT', 'REFUND');

CREATE OR REPLACE FUNCTION forbid_ledger_mutation()
RETURNS TRIGGER AS $$
BEGIN
    RAISE EXCEPTION 'quota_ledgers is append-only: % operation is forbidden', TG_OP
        USING ERRCODE = 'restrict_violation';
END;
$$ LANGUAGE plpgsql;

CREATE TRIGGER trg_forbid_ledger_mutation
    BEFORE UPDATE OR DELETE ON quota_ledgers
    FOR EACH ROW
    EXECUTE FUNCTION forbid_ledger_mutation();

-- =============================================================================
-- Remaining MODULE 4 tables (5 tables)
-- =============================================================================

-- 28. handoff_alerts
CREATE TABLE handoff_alerts (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    student_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    assigned_staff_id UUID NULL REFERENCES users(id),
    alert_type VARCHAR(64) NOT NULL,
    severity VARCHAR(16) NOT NULL DEFAULT 'MEDIUM' CHECK (severity IN ('LOW', 'MEDIUM', 'HIGH', 'CRITICAL')),
    status VARCHAR(32) NOT NULL DEFAULT 'OPEN' CHECK (status IN ('OPEN', 'ACKNOWLEDGED', 'RESOLVED', 'DISMISSED')),
    summary TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    resolved_at TIMESTAMPTZ NULL
);

-- 29. handoff_decision_logs
CREATE TABLE handoff_decision_logs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    alert_id UUID NOT NULL REFERENCES handoff_alerts(id) ON DELETE CASCADE,
    actor_id UUID NOT NULL REFERENCES users(id),
    decision VARCHAR(64) NOT NULL,
    notes TEXT NOT NULL DEFAULT '',
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 30. session_notes
CREATE TABLE session_notes (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    booking_id UUID NOT NULL REFERENCES bookings(id) ON DELETE CASCADE,
    author_id UUID NOT NULL REFERENCES users(id),
    student_id UUID NOT NULL REFERENCES users(id),
    note_type VARCHAR(32) NOT NULL DEFAULT 'PROGRESS' CHECK (note_type IN ('PROGRESS', 'HOMEWORK', 'BEHAVIOR', 'TEACHER_FEEDBACK')),
    content TEXT NOT NULL,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 31. notifications
CREATE TABLE notifications (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    recipient_id UUID NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    channel VARCHAR(32) NOT NULL DEFAULT 'IN_APP' CHECK (channel IN ('IN_APP', 'EMAIL', 'ZALO_MOCK')),
    title VARCHAR(200) NOT NULL,
    body TEXT NOT NULL,
    is_read BOOLEAN NOT NULL DEFAULT FALSE,
    sent_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- 32. audit_logs
CREATE TABLE audit_logs (
    id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    actor_id UUID NULL REFERENCES users(id),
    action VARCHAR(128) NOT NULL,
    entity_type VARCHAR(64) NOT NULL,
    entity_id UUID NULL,
    metadata_jsonb JSONB NOT NULL DEFAULT '{}'::jsonb,
    created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Performance indexes for hot queries
CREATE INDEX idx_assessments_student_status ON assessments (student_id, assessment_type, status);
CREATE INDEX idx_bookings_status_slot ON bookings (status, slot_id);
CREATE INDEX idx_slots_starts_at_status ON slots (starts_at, status);
CREATE INDEX idx_entitlements_student_expires ON package_entitlements (student_id, expires_at, is_expired);
CREATE INDEX idx_quota_ledgers_student_created ON quota_ledgers (student_id, created_at DESC);
CREATE INDEX idx_notifications_recipient_unread ON notifications (recipient_id, is_read, sent_at DESC);
