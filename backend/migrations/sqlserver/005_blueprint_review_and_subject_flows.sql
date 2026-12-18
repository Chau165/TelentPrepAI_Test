SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;

IF OBJECT_ID(N'dbo.academic_flows', N'U') IS NULL
    THROW 51000, 'Migration 004 is required before blueprint review and subject-flow changes.', 1;
IF OBJECT_ID(N'dbo.admission_rule_sets', N'U') IS NULL OR OBJECT_ID(N'dbo.users', N'U') IS NULL
   OR OBJECT_ID(N'dbo.school_directory_profiles', N'U') IS NULL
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

IF COL_LENGTH(N'dbo.academic_flows', N'AcademicYear') IS NULL
    ALTER TABLE dbo.academic_flows ADD AcademicYear SMALLINT NULL;
EXEC sys.sp_executesql N'UPDATE f SET AcademicYear = r.academic_year
FROM dbo.academic_flows f
JOIN dbo.exam_tracks t ON t.id = f.TrackId
JOIN dbo.admission_rule_sets r ON r.id = t.rule_set_id
WHERE f.AcademicYear IS NULL;';
DECLARE @missingFlowYear BIT = 0;
EXEC sys.sp_executesql N'SELECT @missing = CASE WHEN EXISTS (SELECT 1 FROM dbo.academic_flows WHERE AcademicYear IS NULL) THEN 1 ELSE 0 END;',
    N'@missing BIT OUTPUT', @missing = @missingFlowYear OUTPUT;
IF @missingFlowYear = 1
    THROW 51000, 'Cannot backfill academic flow year from its linked admission rule set.', 1;
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.academic_flows') AND name = N'AcademicYear' AND is_nullable = 1)
    EXEC sys.sp_executesql N'ALTER TABLE dbo.academic_flows ALTER COLUMN AcademicYear SMALLINT NOT NULL;';
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_academic_flows_year')
    EXEC sys.sp_executesql N'ALTER TABLE dbo.academic_flows ADD CONSTRAINT CK_academic_flows_year CHECK (AcademicYear BETWEEN 2020 AND 2100);';

IF COL_LENGTH(N'dbo.school_directory_profiles', N'SourceProvider') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD SourceProvider VARCHAR(80) NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'SourceUrl') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD SourceUrl NVARCHAR(1000) NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'SourceUpdatedAt') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD SourceUpdatedAt DATE NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'SourceVersion') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD SourceVersion VARCHAR(64) NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'VerifiedBy') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD VerifiedBy UNIQUEIDENTIFIER NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'VerifiedAt') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD VerifiedAt DATETIME2(3) NULL;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'VerificationNote') IS NULL
    ALTER TABLE dbo.school_directory_profiles ADD VerificationNote NVARCHAR(1000) NULL;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.school_directory_profiles') AND name = N'UX_school_directory_source')
    DROP INDEX UX_school_directory_source ON dbo.school_directory_profiles;
IF COL_LENGTH(N'dbo.school_directory_profiles', N'SourceId') IS NOT NULL
   AND EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.school_directory_profiles') AND name = N'SourceId' AND max_length < 256)
    ALTER TABLE dbo.school_directory_profiles ALTER COLUMN SourceId VARCHAR(256) NULL;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_school_directory_verified_by')
    EXEC sys.sp_executesql N'ALTER TABLE dbo.school_directory_profiles ADD CONSTRAINT FK_school_directory_verified_by
        FOREIGN KEY (VerifiedBy) REFERENCES dbo.users(id);';

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_rulesets_blueprint_source_reviewer')
    EXEC sys.sp_executesql N'ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT FK_rulesets_blueprint_source_reviewer
        FOREIGN KEY (blueprint_source_reviewed_by) REFERENCES dbo.users(id);';
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_rulesets_blueprint_source_type')
    EXEC sys.sp_executesql N'ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT CK_rulesets_blueprint_source_type
        CHECK (blueprint_source_type IN (''UNSPECIFIED'', ''OFFICIAL_DOCUMENT'', ''OFFICIAL_URL'', ''OTHER''));';
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_rulesets_blueprint_source_decision')
    EXEC sys.sp_executesql N'ALTER TABLE dbo.admission_rule_sets ADD CONSTRAINT CK_rulesets_blueprint_source_decision CHECK
    ((blueprint_source_decision = ''UNVERIFIED'' AND blueprint_source_reviewed_by IS NULL AND blueprint_source_reviewed_at IS NULL AND blueprint_source_review_note IS NULL)
     OR (blueprint_source_decision IN (''VERIFIED'', ''ACCEPTED_UNRESOLVED'') AND blueprint_source_reviewed_by IS NOT NULL AND blueprint_source_reviewed_at IS NOT NULL AND LEN(LTRIM(RTRIM(blueprint_source_review_note))) > 0));';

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

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.school_directory_profiles') AND name = N'UX_school_directory_provider_source')
    EXEC sys.sp_executesql N'CREATE UNIQUE INDEX UX_school_directory_provider_source
        ON dbo.school_directory_profiles(SourceProvider, SourceId) WHERE SourceId IS NOT NULL;';

COMMIT TRANSACTION;
