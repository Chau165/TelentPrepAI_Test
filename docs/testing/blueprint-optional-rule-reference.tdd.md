# TDD Evidence — optional rule reference

## User journey

As an Academic Manager, I can create a school exam setup when I do not yet have an official rule reference.

## Evidence

| Behavior | Test or command | Result | Evidence |
|---|---|---|---|
| Saving with an empty official reference is allowed by the setup form and sends an empty `reference` value. | `frontend/src/features/blueprint/Setup.test.tsx` — “chỉ gợi ý mã địa giới…” | RED before the FE change, then GREEN | Before the change, clicking save left `create` uncalled. After the change, the test asserts `reference: ''`. |
| Existing frontend behavior remains intact. | `npm test -- --reporter=dot` from `frontend` | PASS, 13 files and 128 tests | All frontend tests passed. |
| Frontend compiles for production. | `npm run build` from `frontend` | PASS | TypeScript and Vite build completed. |
| The API accepts an absent or blank source reference, while keeping its length limit when supplied. | `BlueprintFlow.Create`; `BlueprintCitationSyncTests.SqlServer_Setup_AllowsMissingOfficialRuleReference` | Backend code compiled. SQL test SKIPPED | SQL CRUD tests require `TPAI_RUN_SQLSERVER_CRUD=1` and a test-only LocalDB connection string. Neither is configured in this environment. |

## Gaps and checkpoints

- The API/database integration behavior was not executed because the opt-in LocalDB test environment is unavailable. No live database data was changed.
- No coverage or browser E2E command is configured for this task.
- No checkpoint commits were created. The target frontend files already contain uncommitted changes from the earlier redesign, so committing this task would require staging mixed hunks. Existing edits were preserved.
