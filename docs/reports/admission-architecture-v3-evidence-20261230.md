# Admission Architecture V3 — Evidence Report

**Status:** READY_FOR_REVIEW
**Date:** 2026-12-30
**Branch:** `feat/admission-architecture-v3`

## Scope

- Main Flow 1A owns canonical admission configuration.
- Main Flow 1B selects an existing track, track-component association, and component-curriculum mapping.
- `ExamTrackComponent` owns track-specific coefficient, order, required, and active values.
- `ExamComponentCurriculum` owns reusable component-to-curriculum mappings.
- Historical papers are component-scoped.
- School directory provenance is stored on `schools`; `school_directory_profiles` is contracted.
- Published RuleSets/components/curriculum mappings are protected from mutation.
- No Test 5/6 was created and no separate Test 3/4 revalidation was performed.

## Database evidence

### Backup and rehearsal

- Backup: `C:\Program Files\Microsoft SQL Server\MSSQL15.MSSQLSERVER19\MSSQL\Backup\TalentPrepAI_Review_3NF_before_v3_20261230.bak`
- `RESTORE VERIFYONLY`: PASS.
- Current migration: `backend/migrations/sqlserver/007_admission_architecture_v3.sql`
- Rehearsal clone: `TalentPrepAI_Review_3NF_V3_Rehearsal2`
- Rehearsal migration: PASS, including a representative legacy flow.
- Rehearsal data checks:
  - `academic_flows`: 1 row, 1 `ExamComponentId`
  - `exam_track_components`: 1 link
  - `exam_component_curricula`: 1 link
  - `school_directory_profiles`: absent
  - legacy `exam_components.exam_track_id`: absent
  - legacy `exam_tracks.curriculum_version_id`: absent
  - `DBCC CHECKCONSTRAINTS`: no violations

### Target

- Target: `TalentPrepAI_Review_3NF`
- Migration 007 applied and recorded in `dbo.TPAI_SqlServerSchemaVersions`.
- Re-running the current migration script: PASS (idempotence smoke).
- V3 tables present: `exam_track_components`, `exam_component_curricula`, `past_exam_papers`.
- `school_directory_profiles`: absent.
- Contracted legacy columns: absent.
- `academic_flows.ExamComponentId`: present.
- Missing required school provenance rows: 0.
- `DBCC CHECKCONSTRAINTS`: no violations.
- Target V3 catalog row counts are currently 0; no admission data was seeded into the target.

## Runtime and test evidence

- API smoke against the target with a read-only bearer token:
  - `/health`: `200`, `ok`
  - `/ready`: `200`, `ready`, database connected
  - canonical tracks: 0
  - canonical components: 0
  - RuleSets: 0
- `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore`: PASS.
- `dotnet test ... --filter FullyQualifiedName~AdmissionArchitectureV3Tests`: PASS, 3/3.
- Frontend `npm run build`: PASS.
- Frontend `npm test -- --run`: PASS, 15 files / 152 tests.
- `git diff --check`: PASS; only normal LF/CRLF conversion warnings were reported.

## Release boundary

- No push, merge, or publication was performed.
- The branch remains local and requires review of the final diff and evidence before integration.
