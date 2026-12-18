SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
-- Additive workflow state. Existing academic tables remain authoritative.
CREATE TABLE dbo.academic_flows (
    Id uniqueidentifier NOT NULL PRIMARY KEY,
    OwnerId uniqueidentifier NOT NULL REFERENCES dbo.users(id),
    SchoolId uniqueidentifier NOT NULL REFERENCES dbo.schools(id),
    TrackId uniqueidentifier NOT NULL UNIQUE REFERENCES dbo.exam_tracks(id),
    CurriculumId uniqueidentifier NULL REFERENCES dbo.curriculum_versions(id),
    Subject nvarchar(150) NOT NULL,
    Grade tinyint NOT NULL CHECK (Grade BETWEEN 1 AND 12),
    Revision int NOT NULL DEFAULT 0,
    History nvarchar(max) NOT NULL DEFAULT '[]' CHECK (ISJSON(History)=1),
    CreatedAt datetime2 NOT NULL DEFAULT SYSUTCDATETIME(),
    ApprovedAt datetime2 NULL,
    PublishedAt datetime2 NULL,
    CHECK ((ApprovedAt IS NULL AND CurriculumId IS NULL AND PublishedAt IS NULL)
        OR (ApprovedAt IS NOT NULL AND CurriculumId IS NOT NULL AND Revision>0))
);
CREATE TABLE dbo.school_directory_profiles (
    SchoolId uniqueidentifier NOT NULL PRIMARY KEY REFERENCES dbo.schools(id),
    SourceId varchar(32) NULL,
    WardCode char(5) NULL,
    LevelCode varchar(10) NOT NULL,
    Verification varchar(16) NOT NULL DEFAULT 'UNVERIFIED'
);
CREATE UNIQUE INDEX UX_school_directory_source ON dbo.school_directory_profiles(SourceId) WHERE SourceId IS NOT NULL;
COMMIT;
