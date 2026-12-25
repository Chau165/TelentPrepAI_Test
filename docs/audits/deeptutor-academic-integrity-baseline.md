# Baseline audit — DeepTutor academic integrity and content fidelity

## Audit boundary

This is a targeted evidence baseline for the academic flow surfaces inspected in this task. It is not a whole-repository audit. Vendored DeepTutor planning and generation internals, live source documents, live services, database contents, CI configuration, and all export paths were not inspected end to end. Findings marked as gaps below are limited to the cited source paths.

At task start the active branch was `codex/blueprint-academic-validation-fixes-20261223` at `57a03091e9ae0224e7fbb0ab210c8079955383e8`. The worktree already contained a modification to `backend/src/TPAI.Api/appsettings.json` and untracked `.agents/`, `.codex/`, `AGENTS.md`, `backend/src/.codegraph/`, `docs/reports/`, and `tatus`. These were preserved. The repository's local `origin/main` ref was `ac9c2bb3c85a0aae696b96aeed60c294d04d8d39`, one commit ahead and 33 commits behind the task branch at the time of comparison. No fetch or remote write was performed.

The repo README identifies .NET 8, React/Vite, SQL Server as current storage, and vendored DeepTutor v1.7.7 at `1961fbe95a16f03c9e0b79834c4b9344454e42a0`. The installed SDK reports `9.0.321`. RTK is unavailable. Backend tests use xUnit. The frontend `test` script uses Vitest.

The fixtures directory contains synthetic JSON, not source PDFs. The incident report `docs/audits/deeptutor-objectives-incident-20261223.md` records that the staging PDF and manifest were missing when that incident was investigated. The Math ticket exercise and Physics A–F therefore cannot be checked against original source pages in this audit.

## Boundary map

| Boundary | Observed representation and behavior |
|---|---|
| PDF to source manifest | `SourceCoverageManifest.BuildFromPdf` receives a file and caller-provided source hash. It creates page-level source items and hashes in `SourceCoverageManifest.cs`. No original PDF was present to verify this run. |
| DeepTutor to contract | `DeepTutorContract.NormalizeSpine` and `NormalizePage` retain field states and response hashes. Anchor shape is read from `source_anchors`. Evaluated anchors require `kind=kb`, the expected Knowledge Base name, and a non-empty snippet. |
| Page to lesson | `BookContentExtractor.ExtractLessons` reads blocks with `LessonBlock.Read`, uses block text for academic prose, keeps blocks separately, collects citations recursively, and reads page `source_anchors` and `sourceAnchors` into `ExtractedLesson.SourceAnchors`. `LessonBlock.Read` also retains block anchors from `source_anchors`, `sourceAnchors`, or `params.anchors`. |
| Lesson to draft | `BlueprintBook.Generate` creates `BlueprintLesson` records with page/chapter anchors, blocks, source matches, coverage, provenance and a source manifest. Draft/history data is carried in the academic flow history JSON. |
| Draft review to approval | `BlueprintFlow.ReviewCitations` records citation and claim review decisions. `BlueprintApply.Commit` calls `LessonQuality.RequireReview` before approval/publication and validates review state. |
| Review UI | `LessonPreview` renders text, sections, figures, code, quizzes and flash cards. Figures use constrained SVG, Mermaid and chart renderers. Interactive HTML is disabled. No screenshot-diff path was verified. |

Illustrative synthetic page payload and extracted shape

```json
{
  "id": "pg_1",
  "blocks": [{
    "id": "b1",
    "type": "quiz",
    "payload": {"questions": [{"question": "2 + 2 = ?", "answer": "4"}]},
    "params": {"anchors": [{"kind": "kb", "kb_name": "math-kb", "snippet": "2 + 2 = 4"}]}
  }]
}
```

`ExtractedLesson.SourceAnchors` is empty for this payload because the anchor is block-scoped. `ExtractedLesson.Blocks[0].SourceAnchors` contains the anchor. `BlueprintBook.Generate` carries page and chapter anchors separately and retains the block. This is a shape observation from the implementation, not a statement that the anchor supports the full generated claim.

## Risk matrix

| Risk | Current behavior and evidence | Confidence and impact | Remediation direction, tests, rollout, residual risk |
|---|---|---|---|
| P0 independent verification for every assessable item | `BlueprintFlow.ReviewCitations` at lines 249–266 maps human decision `SUPPORTED` to `VerificationStatus="VERIFIED"`. `MachineResult` remains `NOT_RUN` in `BlueprintBook.ClaimsForReview`. `LessonQuality` blocks missing or non-`VERIFIED` claim states, while `BlueprintApply.Commit` relies on that review state. Before this task there was no deterministic numeric verifier. A bounded `AcademicVerificationEngine` now checks explicitly supplied decimal value/unit pairs, but it is not connected to discovery, storage, or approval. | Confirmed gap. A human-supported claim can appear independently verified, while nested questions and answer steps are represented at block granularity. | Preserve the distinction between human decision and deterministic result. Add durable per-item records, source-backed expected values, nested-item discovery, and approval gate integration. Test correct/incorrect math, units, stale hashes, missing evidence, nested denominator counts and legacy drafts. Roll out behind an explicit feature flag. Residual risk is high until persistence and gate integration exist. |
| P1 prerequisite graph and ordering | `BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges` filters non-prerequisite relations and rejects self-loops/cycles for mapped skill edges. `SkillGraph` can return a cycle path and topological order. The vendored `spine_synthesizer._remove_cycles` drops the cycle edge with the shortest rationale, and `_topological_sort` falls back to the original chapter order if a cycle remains. Existing `vendor/deeptutor/tests/book/test_spine_synthesizer.py::test_remove_cycles_drops_the_least_justified_edge` asserts the deletion behavior. | Confirmed vendor behavior and local skill-level safeguards. The historical Physics graph itself was not reproduced, so its edge semantics remain uncertain. | Determine whether the Physics edges are hard prerequisites, then replace silent deletion with an explicit cycle diagnostic and review-blocked result. Add stable ordering tests across spine, compiler, UI and export. The targeted vendor test could not collect because Python lacks `loguru` and reports an unsupported pytest configuration option. No dependencies were installed. |
| P1 source exercise preservation and coverage | `SourceCoverageManifest` hashes source items and protects numbers, units, equations and answer tokens. `Evaluate` uses compact substring matches and five-word shingles to report coverage. This is useful candidate discovery and transformation detection, not semantic equivalence proof. Synthetic manifest fixtures cover a Math system and Ohm's law, but not the Math ticket exercise or Physics A–F. | Confirmed limitation. Source-level preservation is not reproducible without the PDFs. | Add source-item IDs and exact page/span provenance, annotated Math ticket and Physics A–F fixtures, human-reviewed mapping statuses, and a strict-source gate. Avoid treating shingle matches as verified coverage. Residual risk is high for omitted or paraphrased exercises. |
| P1 verified citations and anchors | `DeepTutorContract.EvaluateAnchorShape` validates Knowledge Base identity and snippet presence. It does not validate immutable source document hash, PDF page index/label, text span/bounding box, current source existence, or claim support. `LessonBlock.Read` retains block anchor forms. `BookContentExtractor` now retains the page `sourceAnchors` alias while keeping page and block locations separate. | Confirmed contract gap. Alias preservation is fixed, but source evidence and claim support are not verified. | Add a versioned canonical anchor contract and source-backed validation. Keep page and block anchors separate. Test wrong document, stale hash, invalid page, unsupported claim and legacy read compatibility. Roll out versioned writes with legacy reads. |
| P1 structured visuals and interactivity | Backend blocks preserve payload JSON and order. `LessonPreview` safely renders a subset. `LessonFigure` rebuilds constrained SVG and simple Mermaid, normalizes chart input, and uses fallbacks. Interactive HTML remains disabled. The inspected lesson text path does not itself prove export round trips preserve these blocks. | Partial preservation and safe rendering confirmed in the cited UI. End-to-end export fidelity was not tested. | Add round-trip contracts for all supported block types, accessibility metadata and payload hashes. Keep executable payloads sandboxed or disabled. Add DOM/ARIA and screenshot-diff tests. Residual risk remains for uninspected export paths and unsupported types. |
| P2 normalization and heuristic verdicts | `SourceCoverageManifest.NormalizeText` uses Unicode Form C, lowercase and whitespace folding. `NormalizeMath` folds selected math symbols and decimal commas. Manifest evaluation uses exact substring and shingle candidates. No annotated precision/recall suite or broad Vietnamese/math equivalence evaluation was verified. | Confirmed limitation in the inspected matcher. | Keep heuristics as candidate discovery. Preserve raw and normalized forms and measure false positives/negatives against annotated fixtures before using any result as a final verdict. |
| P2 AI-added provenance | `BlueprintBook.ClassifyProvenanceOrigin` previously treated presence of any KB anchor snippet as source-derived, even when unrelated to the claim. A RED test reproduced this and the implementation now requires normalized textual overlap. The textual-overlap rule remains heuristic. The review route still maps `SUPPORTED` to `VERIFIED` as described above. | One false provenance path confirmed and fixed at `1607832`. Semantic support and independent verification remain open. | Use source item IDs and item-level transformations. Do not mark source fidelity based on anchor presence or token overlap alone. Preserve original content and reviewer decisions. Residual risk remains until source evidence is validated and status semantics are separated. |
| P2 safe reviewer export and rendered verification | No offline immutable reviewer-export or screenshot-diff implementation was identified in the inspected academic route and lesson-preview files. The repo-wide export surface was not fully audited. | Suspected gap, not a whole-repository negative finding. | Trace all export/import paths, then add a redacted manifest export and renderer parity checks. Do not include private PDFs by default. |

## TDD baseline and current verification

The initial targeted `BookContent` test selection passed 4 tests. After this task's changes, the full backend test assembly passed 274 tests and skipped 9 SQL Server tests. Frontend tests passed 133 tests across 13 files, and the frontend production build succeeded. The SQL skips remain unverified. No live DeepTutor, production database, source PDF, external model, or export screenshot was used.

Coverage percentage was not measured. `TPAI.Tests.csproj` does not declare a coverage collector. The 80% TDD skill target remains unverified.

## Confirmed changes in this task

- Added a bounded numeric verifier in `backend/src/TPAI.Module.ExamReadiness/Academic/AcademicVerification.cs`. It does not infer expected answers or verify source truth.
- Fixed the anchor-presence provenance classification in `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs` so an unrelated snippet cannot alone establish `SOURCE_DERIVED`.
- Preserved the page-level `sourceAnchors` alias in `BookContentExtractor` without flattening block-level anchors.
- Added targeted tests in `AcademicVerificationTests.cs` and `AcademicProvenanceTests.cs`.

The numeric record is not persisted or wired into the approval gate. This task therefore does not meet the mission's full acceptance criteria.
