SET NOCOUNT ON;
SET XACT_ABORT ON;

IF OBJECT_ID(N'dbo.exam_tracks', N'U') IS NULL
    THROW 51000, 'SQL Server baseline missing dbo.exam_tracks; refusing school catalog upgrade.', 1;

IF OBJECT_ID(N'dbo.schools', N'U') IS NOT NULL
    THROW 51000, 'dbo.schools already exists outside this migration journal; inspect before proceeding.', 1;
IF OBJECT_ID(N'dbo.school_exam_offerings', N'U') IS NOT NULL
    THROW 51000, 'dbo.school_exam_offerings already exists outside this migration journal; inspect before proceeding.', 1;

BEGIN TRANSACTION;

CREATE TABLE dbo.schools
(
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_schools_id DEFAULT NEWSEQUENTIALID(),
    code VARCHAR(64) NOT NULL,
    name NVARCHAR(250) NOT NULL,
    province_code VARCHAR(32) NULL,
    address NVARCHAR(500) NULL,
    school_type VARCHAR(32) NULL,
    managing_authority NVARCHAR(250) NULL,
    is_active BIT NOT NULL CONSTRAINT DF_schools_is_active DEFAULT (1),
    created_at DATETIME2(3) NOT NULL CONSTRAINT DF_schools_created_at DEFAULT (SYSUTCDATETIME()),
    updated_at DATETIME2(3) NOT NULL CONSTRAINT DF_schools_updated_at DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_schools PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_schools_code UNIQUE (code),
    CONSTRAINT CK_schools_code_nonempty CHECK (LEN(LTRIM(RTRIM(code))) > 0),
    CONSTRAINT CK_schools_name_nonempty CHECK (LEN(LTRIM(RTRIM(name))) > 0),
    CONSTRAINT CK_schools_school_type CHECK (school_type IS NULL OR school_type IN ('SPECIALIZED', 'GENERAL', 'OTHER', 'UNKNOWN'))
);

CREATE INDEX IX_schools_province_active ON dbo.schools(province_code, is_active) INCLUDE (code, name);

CREATE TABLE dbo.school_exam_offerings
(
    id UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_school_exam_offerings_id DEFAULT NEWSEQUENTIALID(),
    school_id UNIQUEIDENTIFIER NOT NULL,
    exam_track_id UNIQUEIDENTIFIER NOT NULL,
    is_active BIT NOT NULL CONSTRAINT DF_school_exam_offerings_is_active DEFAULT (1),
    created_at DATETIME2(3) NOT NULL CONSTRAINT DF_school_exam_offerings_created_at DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_school_exam_offerings PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_school_exam_offerings_school_track UNIQUE (school_id, exam_track_id),
    CONSTRAINT FK_school_exam_offerings_school FOREIGN KEY (school_id) REFERENCES dbo.schools(id),
    CONSTRAINT FK_school_exam_offerings_exam_track FOREIGN KEY (exam_track_id) REFERENCES dbo.exam_tracks(id)
);

CREATE INDEX IX_school_exam_offerings_track_active ON dbo.school_exam_offerings(exam_track_id, is_active) INCLUDE (school_id);

COMMIT TRANSACTION;
