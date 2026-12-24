-- REVIEW-ONLY MIGRATION DRAFT (DO NOT EXECUTE WITHOUT EXPLICIT OWNER APPROVAL)
-- Purpose: Append-only academic verification records and content-hash-scoped human overrides.
-- Target: SQL Server (TalentPrepAI baseline schema).
-- Safety: Additive only; no destructive ALTER/DROP statements.

CREATE TABLE dbo.academic_verification_records (
    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    ItemId UNIQUEIDENTIFIER NOT NULL,
    ItemType VARCHAR(64) NOT NULL,
    Subject NVARCHAR(120) NOT NULL,
    ProvenanceType VARCHAR(64) NOT NULL,
    SourceId NVARCHAR(200) NULL,
    SourceDocumentSha256 CHAR(64) NULL,
    EvidenceReference NVARCHAR(2000) NULL,
    Method VARCHAR(64) NOT NULL,
    VerifierVersion VARCHAR(80) NOT NULL,
    MachineVerdict VARCHAR(32) NOT NULL,
    SourceEvidenceVerdict VARCHAR(32) NOT NULL DEFAULT 'UNVERIFIED',
    Severity VARCHAR(16) NOT NULL,
    Confidence FLOAT NOT NULL,
    ContentHash CHAR(64) NOT NULL,
    Evidence NVARCHAR(MAX) NOT NULL,
    VerifiedAt DATETIME2(7) NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_avr_machine_verdict CHECK (MachineVerdict IN ('VERIFIED','INCORRECT','UNSUPPORTED','INCONCLUSIVE','NEEDS_HUMAN_REVIEW','NOT_APPLICABLE','NOT_RUN')),
    CONSTRAINT CK_avr_source_verdict CHECK (SourceEvidenceVerdict IN ('VERIFIED_EXACT','APPROXIMATE_MATCH','AMBIGUOUS_MATCH','LEGACY_UNBOUNDED_END_ZERO','INVALID_SPAN','WRONG_DOCUMENT_HASH','WRONG_EXTRACTION_VERSION','TEXT_MISMATCH','MISSING_ANCHOR','UNVERIFIED'))
);

CREATE INDEX IX_avr_item_hash ON dbo.academic_verification_records (ItemId, ContentHash, VerifiedAt DESC);

CREATE TABLE dbo.academic_human_overrides (
    Id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    VerificationRecordId UNIQUEIDENTIFIER NULL FOREIGN KEY REFERENCES dbo.academic_verification_records(Id),
    ItemId UNIQUEIDENTIFIER NOT NULL,
    ContentHash CHAR(64) NOT NULL,
    ReviewerId UNIQUEIDENTIFIER NOT NULL,
    HumanDecision VARCHAR(32) NOT NULL,
    OverrideStatus VARCHAR(32) NOT NULL,
    Reason NVARCHAR(2000) NOT NULL,
    SourceReference NVARCHAR(1000) NOT NULL,
    SourcePage NVARCHAR(200) NOT NULL,
    SourceExcerpt NVARCHAR(MAX) NOT NULL,
    CreatedAt DATETIME2(7) NOT NULL DEFAULT SYSUTCDATETIME(),
    CONSTRAINT CK_aho_human_decision CHECK (HumanDecision IN ('SUPPORTED','CONTRADICTED','INSUFFICIENT','NOT_VERIFIABLE')),
    CONSTRAINT CK_aho_override_status CHECK (OverrideStatus IN ('HUMAN_EXCEPTION','NEEDS_REVIEW','REJECTED'))
);

CREATE INDEX IX_aho_item_hash ON dbo.academic_human_overrides (ItemId, ContentHash, CreatedAt DESC);
-- Note: Enforce append-only semantics at application/repository layer and restrict UPDATE/DELETE permissions for app role.
