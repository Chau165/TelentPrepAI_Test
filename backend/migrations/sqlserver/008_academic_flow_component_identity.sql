-- V3: two papers for one subject (e.g. common and specialized) have distinct authoring histories.
-- Verify a current backup before applying on an existing installation.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @flows int = OBJECT_ID(N'dbo.academic_flows', N'U');
IF @flows IS NULL OR COL_LENGTH(N'dbo.academic_flows', N'ExamComponentId') IS NULL
    THROW 51000, 'Admission V3 is required.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE parent_object_id = @flows
               AND name = N'FK_academic_flows_exam_component' AND is_disabled = 0 AND is_not_trusted = 0)
    THROW 51000, 'A trusted component relationship is required.', 1;
IF NOT EXISTS (
    SELECT i.index_id FROM sys.indexes i
    JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    WHERE i.object_id = @flows AND i.name = N'UX_academic_flows_subject_identity'
      AND i.is_unique = 1 AND i.is_disabled = 0 AND i.has_filter = 0
    GROUP BY i.index_id
    HAVING STRING_AGG(COL_NAME(@flows, ic.column_id), ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
        = N'SchoolId,TrackId,Subject,Grade')
    THROW 51000, 'Unexpected previous flow identity; review before continuing.', 1;

DECLARE @count bigint = (SELECT COUNT_BIG(*) FROM dbo.academic_flows WITH (TABLOCKX, HOLDLOCK));
IF EXISTS (SELECT 1 FROM dbo.academic_flows WHERE ExamComponentId IS NULL)
    OR EXISTS (SELECT 1 FROM dbo.academic_flows GROUP BY SchoolId, TrackId, ExamComponentId, Grade HAVING COUNT_BIG(*) > 1)
    OR EXISTS (SELECT 1 FROM dbo.academic_flows f WHERE NOT EXISTS
        (SELECT 1 FROM dbo.exam_track_components l WHERE l.exam_track_id = f.TrackId AND l.exam_component_id = f.ExamComponentId))
    THROW 51000, 'Missing, inconsistent or duplicate V3 identities; no rows will be rewritten.', 1;

CREATE UNIQUE INDEX UX_academic_flows_component_identity
    ON dbo.academic_flows(SchoolId, TrackId, ExamComponentId, Grade);
DROP INDEX UX_academic_flows_subject_identity ON dbo.academic_flows;
IF (SELECT COUNT_BIG(*) FROM dbo.academic_flows) <> @count
    THROW 51000, 'Unexpected flow count change.', 1;
COMMIT;
