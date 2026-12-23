# DeepTutor academic integrity audit — task status

## Status

The requested eight-risk remediation is **partially implemented**. This report records observed evidence and does not claim that all content is correct or that every acceptance criterion is met.

The starting branch was `codex/blueprint-academic-validation-fixes-20261223` at `57a03091e9ae0224e7fbb0ab210c8079955383e8`. The local `origin/main` ref was one commit ahead and 33 behind the task branch. No fetch, merge, push, PR, deployment, migration, live DeepTutor call, production job, or model call was performed.

## Changes made

- Added `AcademicVerificationEngine` in `backend/src/TPAI.Module.ExamReadiness/Academic/AcademicVerification.cs`. It records typed status and method, stable item ID, subject, provenance, evidence reference, verifier version, time and SHA-256 content hash. It compares explicit invariant-culture decimal values and units with bounded inputs and tolerance. It does not evaluate expressions or verify the source itself.
- Fixed one provenance false-positive in `BlueprintBook.ClassifyProvenanceOrigin`. A matching Knowledge Base anchor alone no longer makes an unrelated claim `SOURCE_DERIVED`. A regression test proves the previous behavior and the fix.
- Preserved the page-level `sourceAnchors` alias in `BookContentExtractor`, while keeping block-level `params.anchors` separate.
- Added `AcademicVerificationTests.cs` and `AcademicProvenanceTests.cs`.
- Added `BookContentAnchorTests.cs` for page/block anchor scope.
- Added the targeted baseline, architecture, source fixture matrix, and TDD evidence documents.

Checkpoint commits on the active branch were

| Commit | Stage |
|---|---|
| `689feb2` | Initial academic numeric verifier tests, compile-time RED |
| `eaaea55` | Extreme decimal test, runtime RED with `OverflowException` |
| `4ffed14` | Numeric verifier implementation, GREEN |
| `9c5c838` | Unrelated anchor provenance test, runtime RED |
| `1607832` | Text-support provenance fix, GREEN |
| `21c6613` | Oversized input tests, runtime RED |
| `b606ed5` | Bounded input implementation, GREEN |
| `3e1c362` | Page/block anchor scope test, runtime RED |
| `13f95a1` | Page-level anchor alias fix, GREEN |

## Representative before and after evidence

For a synthetic claim reading `A different statement claims that the answer is 17` with a KB anchor snippet `U = I × R = 8 V`, the previous classifier returned `SOURCE_DERIVED` because the anchor existed. It now returns `UNVERIFIED` because the claim text does not contain the anchor snippet. Textual overlap remains heuristic and is not proof of semantic support.

For an explicit numeric comparison with claimed value `90`, expected value `90`, unit `kVND`, and an evidence reference, the new isolated verifier returns `VERIFIED` by `DETERMINISTIC_NUMERIC_COMPARISON`. The record does not prove that the evidence reference supports the expected value. This example is synthetic.

## Verification results

| Command or check | Result |
|---|---|
| Build `TPAI.Module.ExamReadiness` with `--no-restore` | Passed, 0 warnings and 0 errors |
| Build `TPAI.Tests` with `BuildProjectReferences=false` | Passed, 0 warnings and 0 errors |
| `AcademicVerificationTests` and `AcademicProvenanceTests` | 10 passed, 0 failed |
| Full backend test assembly, using the separate test output | 274 passed, 9 skipped, 0 failed |
| Frontend Vitest | 133 passed across 13 files |
| Frontend TypeScript and Vite production build | Passed |
| Targeted vendored DeepTutor cycle test | Could not collect. Python reported missing `loguru` and an unsupported pytest configuration option. No dependencies were installed. |
| Source PDF, live DeepTutor, SQL Server CRUD, and rendered export screenshot checks | Not run |

Coverage percentage was not measured. The test project does not declare a coverage collector. The TDD skill's 80% target is unverified.

## Acceptance criteria status

| Criterion | Status |
|---|---|
| Persisted verification record for every assessable item, including nested items | Not met. The new record is returned in memory and is not persisted or wired into the API. |
| Correct/incorrect deterministic numeric checks with semantic ambiguity left for review | Partially met for explicitly supplied decimal comparisons. Symbolic math, full solutions, physics dimensions, source-supported expected values and nested denominator discovery remain open. |
| Hard-prerequisite graph is acyclic and ordered across the system | Not met. Local skill prerequisites have cycle checks. Vendored DeepTutor silently drops a `depends_on` cycle edge with the shortest rationale. The historical Physics graph was not reproduced. |
| Every required source exercise mapped or explicitly unresolved | Not met for original sources. Only synthetic Math-system and Ohm's-law fixtures were found. The ticket problem and Physics A–F have no local source-backed fixtures. |
| Anchors validated to immutable document, page and span and supporting the claim | Not met. Current DeepTutor contract validation checks Knowledge Base identity and non-empty snippet only. |
| Visual blocks survive all round trips with safe rendering | Partially implemented in the inspected UI. No end-to-end export round-trip or screenshot-diff verification was run. |
| AI-added items distinguishable in API, UI and export | Partially implemented in claim provenance/review data. The review endpoint still maps a human `SUPPORTED` decision to `VerificationStatus="VERIFIED"` while `MachineResult` is `NOT_RUN`. This needs a distinct policy before it can count as independent verification. |
| Existing flows and builds have no new regression | Backend and frontend tests/builds passed within the tested scope. Nine SQL Server tests skipped. |
| Reviewer can inspect evidence and explicitly approve/reject/repair without hidden auto-publish | Existing review flows were not changed. No end-to-end verification repair flow was implemented. |

## Remaining blockers and risks

- No original Math 9 or Physics 9 source PDF was available. Production source fidelity, hashes, exercise coverage, printed page labels, and bounding boxes cannot be claimed.
- The numeric verifier is not connected to item discovery, persistence, caching, academic-manager UI, approval, or publication. It must not be used as a standalone publish gate.
- The existing review path still conflates `SUPPORTED` with `VERIFIED`. No change was made because correcting it safely requires a clear distinction for numeric, source-fidelity and semantic items, along with an end-to-end review path.
- The vendored DeepTutor prerequisite cycle test could not run because its local Python environment lacks required packages. Installing packages or downloading models was not authorized or necessary for this pass.
- Nine backend tests requiring SQL Server configuration were skipped. No database migration was created or applied.
- The repo's uncommitted `appsettings.json` change and pre-existing untracked `.agents/`, `.codex/`, `AGENTS.md`, `backend/src/.codegraph/`, `docs/reports/`, and `tatus` were preserved.

## Owner-controlled follow-up

Before source-specific acceptance, provide the original PDFs and confirm their expected immutable SHA-256 values. Before a SQL Server migration is deployed, review it against the actual deployment schema and approve the deployment. No such migration or external action was performed here.
