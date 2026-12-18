SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.academic_flows', N'U') IS NULL
    THROW 51000, 'Migration 004 is required before blueprint review and subject-flow changes.', 1;
IF OBJECT_ID(N'dbo.admission_rule_sets', N'U') IS NULL OR OBJECT_ID(N'dbo.users', N'U') IS NULL
    THROW 51000, 'The academic baseline is incomplete; refusing blueprint review migration.', 1;

BEGIN TRANSACTION;

IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_type') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_type VARCHAR(32) NOT NULL
        CONSTRAINT DF_rulesets_blueprint_source_type DEFAULT ('UNSPECIFIED');
IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_evidence') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_evidence NVARCHAR(2000) NULL;
IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_decision') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_decision VARCHAR(24) NOT NULL
        CONSTRAINT DF_rulesets_blueprint_source_decision DEFAULT ('UNVERIFIED');
IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_reviewed_by') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_reviewed_by UNIQUEIDENTIFIER NULL;
IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_reviewed_at') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_reviewed_at DATETIME2(3) NULL;
IF COL_LENGTH(N'dbo.admission_rule_sets', N'blueprint_source_review_note') IS NULL
    ALTER TABLE dbo.admission_rule_sets ADD blueprint_source_review_note NVARCHAR(2000) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_rulesets_blueprint_source_reviewer')
    ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT FK_rulesets_blueprint_source_reviewer
        FOREIGN KEY (blueprint_source_reviewed_by) REFERENCES dbo.users(id);
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_rulesets_blueprint_source_type')
    ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT CK_rulesets_blueprint_source_type
        CHECK (blueprint_source_type IN ('UNSPECIFIED', 'OFFICIAL_DOCUMENT', 'OFFICIAL_URL', 'OTHER'));
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_rulesets_blueprint_source_decision')
    ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT CK_rulesets_blueprint_source_decision CHECK
    ((blueprint_source_decision = 'UNVERIFIED' AND blueprint_source_reviewed_by IS NULL AND blueprint_source_reviewed_at IS NULL AND blueprint_source_review_note IS NULL)
     OR (blueprint_source_decision IN ('VERIFIED', 'ACCEPTED_UNRESOLVED') AND blueprint_source_reviewed_by IS NOT NULL AND blueprint_source_reviewed_at IS NOT NULL AND LEN(LTRIM(RTRIM(blueprint_source_review_note))) > 0));

DECLARE @trackUniqueConstraint SYSNAME;
SELECT TOP (1) @trackUniqueConstraint = kc.name
FROM sys.key_constraints kc
JOIN sys.index_columns ic ON ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id AND ic.key_ordinal = 1
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE kc.parent_object_id = OBJECT_ID(N'dbo.academic_flows') AND kc.type = N'UQ' AND c.name = N'TrackId'
  AND (SELECT COUNT(*) FROM sys.index_columns x WHERE x.object_id = ic.object_id AND x.index_id = ic.index_id AND x.key_ordinal > 0) = 1;
IF @trackUniqueConstraint IS NOT NULL
BEGIN
    DECLARE @dropTrackConstraint NVARCHAR(512) = N'ALTER TABLE dbo.academic_flows DROP CONSTRAINT ' + QUOTENAME(@trackUniqueConstraint);
    EXEC sys.sp_executesql @dropTrackConstraint;
END;

DECLARE @trackUniqueIndex SYSNAME;
SELECT TOP (1) @trackUniqueIndex = i.name
FROM sys.indexes i
JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.key_ordinal = 1
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE i.object_id = OBJECT_ID(N'dbo.academic_flows') AND i.is_unique = 1 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0
  AND c.name = N'TrackId'
  AND (SELECT COUNT(*) FROM sys.index_columns x WHERE x.object_id = ic.object_id AND x.index_id = ic.index_id AND x.key_ordinal > 0) = 1;
IF @trackUniqueIndex IS NOT NULL
BEGIN
    DECLARE @dropTrackIndex NVARCHAR(512) = N'DROP INDEX ' + QUOTENAME(@trackUniqueIndex) + N' ON dbo.academic_flows';
    EXEC sys.sp_executesql @dropTrackIndex;
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.academic_flows') AND name = N'UX_academic_flows_subject_identity')
    CREATE UNIQUE INDEX UX_academic_flows_subject_identity
        ON dbo.academic_flows(SchoolId, TrackId, Subject, Grade);

COMMIT TRANSACTION;
