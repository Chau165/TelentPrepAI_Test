SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

IF OBJECT_ID(N'dbo.schools', N'U') IS NULL
    THROW 51000, 'Migration 003 is required before Admission Architecture V3.', 1;
IF OBJECT_ID(N'dbo.admission_rule_sets', N'U') IS NULL
    THROW 51000, 'The admission baseline is missing; refusing Admission Architecture V3.', 1;
IF OBJECT_ID(N'dbo.exam_tracks', N'U') IS NULL
    THROW 51000, 'The exam-track baseline is missing; refusing Admission Architecture V3.', 1;
IF OBJECT_ID(N'dbo.exam_components', N'U') IS NULL
    THROW 51000, 'The exam-component baseline is missing; refusing Admission Architecture V3.', 1;
IF OBJECT_ID(N'dbo.curriculum_versions', N'U') IS NULL
    THROW 51000, 'The curriculum baseline is missing; refusing Admission Architecture V3.', 1;

BEGIN TRANSACTION;
DECLARE @dynamicSql NVARCHAR(4000);

/* ------------------------------------------------------------------------- */
/* 1. Move directory provenance onto the canonical school row.               */
/* ------------------------------------------------------------------------- */
IF COL_LENGTH(N'dbo.schools', N'level_code') IS NULL
    ALTER TABLE dbo.schools ADD level_code VARCHAR(10) NULL;
IF COL_LENGTH(N'dbo.schools', N'verification') IS NULL
    ALTER TABLE dbo.schools ADD verification VARCHAR(16) NULL;
IF COL_LENGTH(N'dbo.schools', N'source_id') IS NULL
    ALTER TABLE dbo.schools ADD source_id VARCHAR(256) NULL;
IF COL_LENGTH(N'dbo.schools', N'source_provider') IS NULL
    ALTER TABLE dbo.schools ADD source_provider VARCHAR(80) NULL;
IF COL_LENGTH(N'dbo.schools', N'source_url') IS NULL
    ALTER TABLE dbo.schools ADD source_url NVARCHAR(1000) NULL;
IF COL_LENGTH(N'dbo.schools', N'source_updated_at') IS NULL
    ALTER TABLE dbo.schools ADD source_updated_at DATE NULL;
IF COL_LENGTH(N'dbo.schools', N'source_version') IS NULL
    ALTER TABLE dbo.schools ADD source_version VARCHAR(64) NULL;
IF COL_LENGTH(N'dbo.schools', N'ward_code') IS NULL
    ALTER TABLE dbo.schools ADD ward_code CHAR(5) NULL;
IF COL_LENGTH(N'dbo.schools', N'verified_by') IS NULL
    ALTER TABLE dbo.schools ADD verified_by UNIQUEIDENTIFIER NULL;
IF COL_LENGTH(N'dbo.schools', N'verified_at') IS NULL
    ALTER TABLE dbo.schools ADD verified_at DATETIME2(3) NULL;
IF COL_LENGTH(N'dbo.schools', N'verification_note') IS NULL
    ALTER TABLE dbo.schools ADD verification_note NVARCHAR(1000) NULL;

IF OBJECT_ID(N'dbo.school_directory_profiles', N'U') IS NOT NULL
BEGIN
    SET @dynamicSql = N'
        UPDATE school
           SET level_code = COALESCE(NULLIF(LTRIM(RTRIM(profile.LevelCode)), N''''), school.level_code),
               verification = COALESCE(NULLIF(LTRIM(RTRIM(profile.Verification)), N''''), school.verification),
               source_id = COALESCE(profile.SourceId, school.source_id),
               source_provider = COALESCE(profile.SourceProvider, school.source_provider),
               source_url = COALESCE(profile.SourceUrl, school.source_url),
               source_updated_at = COALESCE(profile.SourceUpdatedAt, school.source_updated_at),
               source_version = COALESCE(profile.SourceVersion, school.source_version),
               ward_code = COALESCE(profile.WardCode, school.ward_code),
               verified_by = COALESCE(profile.VerifiedBy, school.verified_by),
               verified_at = COALESCE(profile.VerifiedAt, school.verified_at),
               verification_note = COALESCE(profile.VerificationNote, school.verification_note)
        FROM dbo.schools school
        JOIN dbo.school_directory_profiles profile ON profile.SchoolId = school.id;';
    EXEC(@dynamicSql);
END;

SET @dynamicSql = N'
    UPDATE dbo.schools
       SET level_code = COALESCE(NULLIF(LTRIM(RTRIM(level_code)), ''''), ''OTHER''),
           verification = CASE
               WHEN verification IN (''UNVERIFIED'', ''VERIFIED'', ''ACCEPTED_UNRESOLVED'') THEN verification
               ELSE ''UNVERIFIED''
           END;';
EXEC(@dynamicSql);

DECLARE @invalidSchoolProvenance BIT = 0;
EXEC sys.sp_executesql
    N'SELECT @invalid = CASE WHEN EXISTS (SELECT 1 FROM dbo.schools WHERE level_code IS NULL OR verification IS NULL) THEN 1 ELSE 0 END;',
    N'@invalid BIT OUTPUT', @invalid = @invalidSchoolProvenance OUTPUT;
IF @invalidSchoolProvenance = 1
    THROW 51000, 'School provenance backfill left a required value NULL.', 1;

SET @invalidSchoolProvenance = 0;
EXEC sys.sp_executesql
    N'SELECT @invalid = CASE WHEN EXISTS (SELECT 1 FROM dbo.schools WHERE LEN(level_code) > 10 OR LEN(verification) > 16) THEN 1 ELSE 0 END;',
    N'@invalid BIT OUTPUT', @invalid = @invalidSchoolProvenance OUTPUT;
IF @invalidSchoolProvenance = 1
    THROW 51000, 'School provenance data exceeds the V3 contract.', 1;

SET @dynamicSql = N'ALTER TABLE dbo.schools ALTER COLUMN level_code VARCHAR(10) NOT NULL;';
EXEC(@dynamicSql);
SET @dynamicSql = N'ALTER TABLE dbo.schools ALTER COLUMN verification VARCHAR(16) NOT NULL;';
EXEC(@dynamicSql);

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_schools_level_code')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.schools ADD CONSTRAINT DF_schools_level_code DEFAULT (''OTHER'') FOR level_code;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_schools_verification')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.schools ADD CONSTRAINT DF_schools_verification DEFAULT (''UNVERIFIED'') FOR verification;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_schools_verification')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.schools ADD CONSTRAINT CK_schools_verification
        CHECK (verification IN (''UNVERIFIED'', ''VERIFIED'', ''ACCEPTED_UNRESOLVED''));';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_schools_verified_by')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.schools ADD CONSTRAINT FK_schools_verified_by
        FOREIGN KEY (verified_by) REFERENCES dbo.users(id);';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.schools') AND name = N'UX_schools_provider_source')
BEGIN
    SET @dynamicSql = N'CREATE UNIQUE INDEX UX_schools_provider_source
        ON dbo.schools(source_provider, source_id) WHERE source_id IS NOT NULL;';
    EXEC(@dynamicSql);
END;

/* ------------------------------------------------------------------------- */
/* 2. Add the selected component to a blueprint flow and relax the old       */
/*    pre-approval check so Main Flow 1B can select a draft curriculum.      */
/* ------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.academic_flows', N'U') IS NOT NULL
BEGIN
    IF COL_LENGTH(N'dbo.academic_flows', N'ExamComponentId') IS NULL
        ALTER TABLE dbo.academic_flows ADD ExamComponentId UNIQUEIDENTIFIER NULL;

    IF COL_LENGTH(N'dbo.exam_components', N'exam_track_id') IS NOT NULL
    BEGIN
        SET @dynamicSql = N'
            ;WITH candidates AS
            (
                SELECT f.Id,
                       c.id AS ComponentId,
                       COUNT(*) OVER (PARTITION BY f.Id) AS CandidateCount
                FROM dbo.academic_flows f
                JOIN dbo.exam_components c ON c.exam_track_id = f.TrackId
                JOIN dbo.subjects subject_row ON subject_row.id = c.subject_id
                WHERE c.is_active = 1 AND subject_row.name = f.Subject
            )
            UPDATE flow
               SET ExamComponentId = candidate.ComponentId
            FROM dbo.academic_flows flow
            JOIN candidates candidate ON candidate.Id = flow.Id AND candidate.CandidateCount = 1
            WHERE flow.ExamComponentId IS NULL;';
        EXEC(@dynamicSql);
    END;

    DECLARE @unresolvedFlowCount INT = 0;
    EXEC sys.sp_executesql
        N'SELECT @count = COUNT(*) FROM dbo.academic_flows WHERE ExamComponentId IS NULL;',
        N'@count INT OUTPUT', @count = @unresolvedFlowCount OUTPUT;
    IF @unresolvedFlowCount > 0
        THROW 51000, 'Cannot backfill ExamComponentId for every academic flow; resolve legacy component identity first.', 1;

    IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = N'FK_academic_flows_exam_component')
    BEGIN
        SET @dynamicSql = N'ALTER TABLE dbo.academic_flows ADD CONSTRAINT FK_academic_flows_exam_component
            FOREIGN KEY (ExamComponentId) REFERENCES dbo.exam_components(id);';
        EXEC(@dynamicSql);
    END;

    DECLARE @flowStateConstraint SYSNAME;
    SELECT TOP (1) @flowStateConstraint = cc.name
    FROM sys.check_constraints cc
    WHERE cc.parent_object_id = OBJECT_ID(N'dbo.academic_flows')
      AND cc.definition LIKE '%ApprovedAt%'
      AND cc.definition LIKE '%CurriculumId%';
    IF @flowStateConstraint IS NOT NULL
    BEGIN
        SET @dynamicSql = N'ALTER TABLE dbo.academic_flows DROP CONSTRAINT ' + QUOTENAME(@flowStateConstraint);
        EXEC(@dynamicSql);
    END;
    IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_academic_flows_state_v3')
    BEGIN
        SET @dynamicSql = N'ALTER TABLE dbo.academic_flows ADD CONSTRAINT CK_academic_flows_state_v3
            CHECK (ApprovedAt IS NULL OR (ApprovedAt IS NOT NULL AND CurriculumId IS NOT NULL AND Revision > 0));';
        EXEC(@dynamicSql);
    END;

    IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.academic_flows') AND name = N'IX_academic_flows_component')
    BEGIN
        SET @dynamicSql = N'CREATE INDEX IX_academic_flows_component ON dbo.academic_flows(ExamComponentId, AcademicYear);';
        EXEC(@dynamicSql);
    END;
END;

/* ------------------------------------------------------------------------- */
/* 3. Expand components with intrinsic identity, then create the N:M link.   */
/* ------------------------------------------------------------------------- */
IF COL_LENGTH(N'dbo.exam_components', N'authority_scope') IS NULL
    ALTER TABLE dbo.exam_components ADD authority_scope VARCHAR(16) NULL;
IF COL_LENGTH(N'dbo.exam_components', N'authority_name') IS NULL
    ALTER TABLE dbo.exam_components ADD authority_name NVARCHAR(200) NULL;
IF COL_LENGTH(N'dbo.exam_components', N'exam_type') IS NULL
    ALTER TABLE dbo.exam_components ADD exam_type VARCHAR(20) NULL;
IF COL_LENGTH(N'dbo.exam_components', N'exam_version') IS NULL
    ALTER TABLE dbo.exam_components ADD exam_version VARCHAR(64) NULL;

SET @dynamicSql = N'
    UPDATE dbo.exam_components
       SET authority_scope = COALESCE(NULLIF(LTRIM(RTRIM(authority_scope)), ''''), ''UNSPECIFIED''),
           authority_name = COALESCE(NULLIF(LTRIM(RTRIM(authority_name)), N''''), N''UNSPECIFIED''),
           exam_type = COALESCE(NULLIF(LTRIM(RTRIM(exam_type)), ''''), ''COMMON''),
           exam_version = COALESCE(NULLIF(LTRIM(RTRIM(exam_version)), ''''), ''1'');';
EXEC(@dynamicSql);

SET @dynamicSql = N'ALTER TABLE dbo.exam_components ALTER COLUMN authority_scope VARCHAR(16) NOT NULL;';
EXEC(@dynamicSql);
SET @dynamicSql = N'ALTER TABLE dbo.exam_components ALTER COLUMN authority_name NVARCHAR(200) NOT NULL;';
EXEC(@dynamicSql);
SET @dynamicSql = N'ALTER TABLE dbo.exam_components ALTER COLUMN exam_type VARCHAR(20) NOT NULL;';
EXEC(@dynamicSql);
SET @dynamicSql = N'ALTER TABLE dbo.exam_components ALTER COLUMN exam_version VARCHAR(64) NOT NULL;';
EXEC(@dynamicSql);

IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_exam_components_authority_scope')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT DF_exam_components_authority_scope DEFAULT (''UNSPECIFIED'') FOR authority_scope;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_exam_components_authority_name')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT DF_exam_components_authority_name DEFAULT (''UNSPECIFIED'') FOR authority_name;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_exam_components_exam_type')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT DF_exam_components_exam_type DEFAULT (''COMMON'') FOR exam_type;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_exam_components_exam_version')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT DF_exam_components_exam_version DEFAULT (''1'') FOR exam_version;';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_component_authority_scope')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT CK_component_authority_scope
        CHECK (authority_scope IN (''UNSPECIFIED'', ''NATIONAL'', ''PROVINCE'', ''SCHOOL'', ''OTHER''));';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_component_exam_type')
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components ADD CONSTRAINT CK_component_exam_type
        CHECK (exam_type IN (''COMMON'', ''SPECIALIZED'', ''SCHOOL_SPECIFIC'', ''OTHER''));';
    EXEC(@dynamicSql);
END;

IF OBJECT_ID(N'dbo.exam_track_components', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.exam_track_components
    (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_exam_track_components_id DEFAULT NEWSEQUENTIALID(),
        exam_track_id UNIQUEIDENTIFIER NOT NULL,
        exam_component_id UNIQUEIDENTIFIER NOT NULL,
        weight DECIMAL(6,2) NOT NULL CONSTRAINT DF_exam_track_components_weight DEFAULT (1),
        is_required BIT NOT NULL CONSTRAINT DF_exam_track_components_required DEFAULT (1),
        display_order INT NOT NULL CONSTRAINT DF_exam_track_components_order DEFAULT (1),
        is_active BIT NOT NULL CONSTRAINT DF_exam_track_components_active DEFAULT (1),
        created_at DATETIME2(3) NOT NULL CONSTRAINT DF_exam_track_components_created_at DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_exam_track_components PRIMARY KEY CLUSTERED (id),
        CONSTRAINT CK_track_component_weight CHECK (weight > 0),
        CONSTRAINT CK_track_component_order CHECK (display_order > 0),
        CONSTRAINT UQ_track_component UNIQUE (exam_track_id, exam_component_id),
        CONSTRAINT FK_track_components_track FOREIGN KEY (exam_track_id) REFERENCES dbo.exam_tracks(id),
        CONSTRAINT FK_track_components_component FOREIGN KEY (exam_component_id) REFERENCES dbo.exam_components(id)
    );
    CREATE INDEX IX_track_components_track_order
        ON dbo.exam_track_components(exam_track_id, display_order);
    CREATE INDEX IX_track_components_component_active
        ON dbo.exam_track_components(exam_component_id, is_active) INCLUDE (exam_track_id);
END;

IF COL_LENGTH(N'dbo.exam_components', N'exam_track_id') IS NOT NULL
BEGIN
    SET @dynamicSql = N'
        INSERT dbo.exam_track_components
            (exam_track_id, exam_component_id, weight, is_required, display_order, is_active)
        SELECT c.exam_track_id,
               c.id,
               CASE WHEN c.weight > 0 THEN c.weight ELSE 1 END,
               1,
               CASE WHEN c.display_order > 0 THEN c.display_order ELSE 1 END,
               c.is_active
        FROM dbo.exam_components c
        WHERE c.exam_track_id IS NOT NULL
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.exam_track_components link
              WHERE link.exam_track_id = c.exam_track_id
                AND link.exam_component_id = c.id
          );';
    EXEC(@dynamicSql);
END;

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.exam_components') AND name = N'UQ_component_identity')
BEGIN
    DECLARE @duplicateComponentIdentity BIT = 0;
    EXEC sys.sp_executesql
        N'SELECT @duplicate = CASE WHEN EXISTS
            (SELECT subject_id, code, authority_scope, authority_name, exam_type, exam_version
             FROM dbo.exam_components
             GROUP BY subject_id, code, authority_scope, authority_name, exam_type, exam_version
             HAVING COUNT(*) > 1) THEN 1 ELSE 0 END;',
        N'@duplicate BIT OUTPUT', @duplicate = @duplicateComponentIdentity OUTPUT;
    IF @duplicateComponentIdentity = 1
        THROW 51000, 'Cannot establish canonical component identity without resolving duplicate legacy components.', 1;
    SET @dynamicSql = N'CREATE UNIQUE INDEX UQ_component_identity
        ON dbo.exam_components(subject_id, code, authority_scope, authority_name, exam_type, exam_version);';
    EXEC(@dynamicSql);
END;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.exam_components') AND name = N'IX_components_subject_active')
BEGIN
    SET @dynamicSql = N'CREATE INDEX IX_components_subject_active
        ON dbo.exam_components(subject_id, is_active) INCLUDE (code, name);';
    EXEC(@dynamicSql);
END;

/* ------------------------------------------------------------------------- */
/* 4. Reusable component-to-curriculum mapping.                              */
/* ------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.exam_component_curricula', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.exam_component_curricula
    (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_exam_component_curricula_id DEFAULT NEWSEQUENTIALID(),
        exam_component_id UNIQUEIDENTIFIER NOT NULL,
        curriculum_version_id UNIQUEIDENTIFIER NOT NULL,
        is_primary BIT NOT NULL CONSTRAINT DF_exam_component_curricula_primary DEFAULT (0),
        is_active BIT NOT NULL CONSTRAINT DF_exam_component_curricula_active DEFAULT (1),
        created_at DATETIME2(3) NOT NULL CONSTRAINT DF_exam_component_curricula_created_at DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_exam_component_curricula PRIMARY KEY CLUSTERED (id),
        CONSTRAINT UQ_component_curriculum UNIQUE (exam_component_id, curriculum_version_id),
        CONSTRAINT FK_component_curricula_component FOREIGN KEY (exam_component_id) REFERENCES dbo.exam_components(id),
        CONSTRAINT FK_component_curricula_curriculum FOREIGN KEY (curriculum_version_id) REFERENCES dbo.curriculum_versions(id)
    );
    CREATE UNIQUE INDEX UX_component_curricula_primary
        ON dbo.exam_component_curricula(exam_component_id, is_primary)
        WHERE is_primary = 1 AND is_active = 1;
    CREATE INDEX IX_component_curricula_version_active
        ON dbo.exam_component_curricula(curriculum_version_id, is_active) INCLUDE (exam_component_id);
END;

IF COL_LENGTH(N'dbo.exam_components', N'exam_track_id') IS NOT NULL
   AND COL_LENGTH(N'dbo.exam_tracks', N'curriculum_version_id') IS NOT NULL
BEGIN
    SET @dynamicSql = N'
        INSERT dbo.exam_component_curricula
            (exam_component_id, curriculum_version_id, is_primary, is_active)
        SELECT c.id, t.curriculum_version_id, 1, 1
        FROM dbo.exam_components c
        JOIN dbo.exam_tracks t ON t.id = c.exam_track_id
        WHERE t.curriculum_version_id IS NOT NULL
          AND NOT EXISTS
          (
              SELECT 1
              FROM dbo.exam_component_curricula link
              WHERE link.exam_component_id = c.id
                AND link.curriculum_version_id = t.curriculum_version_id
          );';
    EXEC(@dynamicSql);
END;

/* ------------------------------------------------------------------------- */
/* 5. Historical papers are component-scoped, not offering-scoped.           */
/* ------------------------------------------------------------------------- */
IF OBJECT_ID(N'dbo.past_exam_papers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.past_exam_papers
    (
        id UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_past_exam_papers_id DEFAULT NEWSEQUENTIALID(),
        component_id UNIQUEIDENTIFIER NOT NULL,
        exam_year SMALLINT NOT NULL,
        session_code VARCHAR(64) NULL,
        paper_code VARCHAR(64) NULL,
        authority_name NVARCHAR(200) NULL,
        exam_version VARCHAR(64) NULL,
        source_material_id UNIQUEIDENTIFIER NULL,
        source_citation NVARCHAR(1000) NULL,
        provenance_json NVARCHAR(MAX) NULL,
        approval_status VARCHAR(16) NOT NULL CONSTRAINT DF_past_exam_papers_status DEFAULT ('DRAFT'),
        created_at DATETIME2(3) NOT NULL CONSTRAINT DF_past_exam_papers_created_at DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_past_exam_papers PRIMARY KEY CLUSTERED (id),
        CONSTRAINT CK_past_paper_year CHECK (exam_year BETWEEN 2000 AND 2100),
        CONSTRAINT CK_past_paper_provenance_json CHECK (provenance_json IS NULL OR ISJSON(provenance_json) = 1),
        CONSTRAINT CK_past_paper_status CHECK (approval_status IN ('DRAFT', 'IN_REVIEW', 'APPROVED', 'ARCHIVED')),
        CONSTRAINT FK_past_papers_component FOREIGN KEY (component_id) REFERENCES dbo.exam_components(id),
        CONSTRAINT FK_past_papers_material FOREIGN KEY (source_material_id) REFERENCES dbo.learning_materials(id)
    );
    CREATE INDEX IX_past_papers_component_year
        ON dbo.past_exam_papers(component_id, exam_year);
    CREATE UNIQUE INDEX UQ_past_paper_identity
        ON dbo.past_exam_papers(component_id, exam_year, session_code, paper_code);
END;

/* ------------------------------------------------------------------------- */
/* 6. Contract old track-specific columns only after the backfill.           */
/* ------------------------------------------------------------------------- */
DECLARE @oldComponentTrackFk SYSNAME;
SELECT TOP (1) @oldComponentTrackFk = fk.name
FROM sys.foreign_keys fk
WHERE fk.parent_object_id = OBJECT_ID(N'dbo.exam_components')
  AND fk.referenced_object_id = OBJECT_ID(N'dbo.exam_tracks');
IF @oldComponentTrackFk IS NOT NULL
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components DROP CONSTRAINT ' + QUOTENAME(@oldComponentTrackFk);
    EXEC(@dynamicSql);
END;

IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_component_weight')
    ALTER TABLE dbo.exam_components DROP CONSTRAINT CK_component_weight;
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.exam_components') AND name = N'IX_components_track')
    DROP INDEX IX_components_track ON dbo.exam_components;
IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.exam_components') AND name = N'UQ_component_track_code')
    ALTER TABLE dbo.exam_components DROP CONSTRAINT UQ_component_track_code;
ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.exam_components') AND name = N'UQ_component_track_code')
    DROP INDEX UQ_component_track_code ON dbo.exam_components;

DECLARE @oldComponentDefault SYSNAME;
DECLARE old_component_defaults CURSOR LOCAL FAST_FORWARD FOR
    SELECT dc.name
    FROM sys.default_constraints dc
    JOIN sys.columns c
      ON c.object_id = dc.parent_object_id
     AND c.column_id = dc.parent_column_id
    WHERE dc.parent_object_id = OBJECT_ID(N'dbo.exam_components')
      AND c.name IN (N'exam_track_id', N'weight', N'display_order');
OPEN old_component_defaults;
FETCH NEXT FROM old_component_defaults INTO @oldComponentDefault;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_components DROP CONSTRAINT ' + QUOTENAME(@oldComponentDefault);
    EXEC(@dynamicSql);
    FETCH NEXT FROM old_component_defaults INTO @oldComponentDefault;
END;
CLOSE old_component_defaults;
DEALLOCATE old_component_defaults;

IF COL_LENGTH(N'dbo.exam_components', N'exam_track_id') IS NOT NULL
    ALTER TABLE dbo.exam_components DROP COLUMN exam_track_id;
IF COL_LENGTH(N'dbo.exam_components', N'weight') IS NOT NULL
    ALTER TABLE dbo.exam_components DROP COLUMN weight;
IF COL_LENGTH(N'dbo.exam_components', N'display_order') IS NOT NULL
    ALTER TABLE dbo.exam_components DROP COLUMN display_order;

DECLARE @oldTrackCurriculumFk SYSNAME;
SELECT TOP (1) @oldTrackCurriculumFk = fk.name
FROM sys.foreign_keys fk
WHERE fk.parent_object_id = OBJECT_ID(N'dbo.exam_tracks')
  AND fk.referenced_object_id = OBJECT_ID(N'dbo.curriculum_versions');
IF @oldTrackCurriculumFk IS NOT NULL
BEGIN
    SET @dynamicSql = N'ALTER TABLE dbo.exam_tracks DROP CONSTRAINT ' + QUOTENAME(@oldTrackCurriculumFk);
    EXEC(@dynamicSql);
END;
IF COL_LENGTH(N'dbo.exam_tracks', N'curriculum_version_id') IS NOT NULL
    ALTER TABLE dbo.exam_tracks DROP COLUMN curriculum_version_id;

IF OBJECT_ID(N'dbo.school_directory_profiles', N'U') IS NOT NULL
BEGIN
    DECLARE @profileFk SYSNAME;
    DECLARE profile_fks CURSOR LOCAL FAST_FORWARD FOR
        SELECT fk.name
        FROM sys.foreign_keys fk
        WHERE fk.parent_object_id = OBJECT_ID(N'dbo.school_directory_profiles');
    OPEN profile_fks;
    FETCH NEXT FROM profile_fks INTO @profileFk;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @dynamicSql = N'ALTER TABLE dbo.school_directory_profiles DROP CONSTRAINT ' + QUOTENAME(@profileFk);
        EXEC(@dynamicSql);
        FETCH NEXT FROM profile_fks INTO @profileFk;
    END;
    CLOSE profile_fks;
    DEALLOCATE profile_fks;
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.school_directory_profiles') AND name = N'UX_school_directory_provider_source')
        DROP INDEX UX_school_directory_provider_source ON dbo.school_directory_profiles;
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.school_directory_profiles') AND name = N'UX_school_directory_source')
        DROP INDEX UX_school_directory_source ON dbo.school_directory_profiles;
    DROP TABLE dbo.school_directory_profiles;
END;

COMMIT TRANSACTION;
