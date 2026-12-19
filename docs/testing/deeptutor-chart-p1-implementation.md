# DeepTutor Chart P1 — Implementation Report

- **Working Directory:** `P:\TelentPrepAI_Test`
- **Branch:** `codex/deeptutor-chart-math-p1`
- **Baseline SHA (`origin/main`):** `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`
- **Tested Implementation SHA:** `4ca0fcb25f87a9765b4063cd1429dc201f4dfbcf`

---

## 1. Changed Files and Symbols

### Backend (`backend/src/`)
| File | Key Symbols | Purpose |
|---|---|---|
| `TPAI.Module.ExamReadiness/Academic/ChartNormalizer.cs` *(new)* | `ChartNormalizer.Normalize`, `EvaluateQuadratic`, `FormatQuadratic`, `NormalizedChart`, `QuadraticSpec`, `ChartNormalizationResult` | Deterministic, zero-execution Chart.js normalizer, security pre-scanner, and quadratic mathematical consistency verifier matching frontend contract 1:1. |
| `TPAI.Module.ExamReadiness/Academic/LessonBlock.cs` | `LessonBlock.EditedFigureContent` | Additive optional nullable figure-edit overlay (`[JsonIgnore(WhenWritingNull)]`) preserving original `Payload` untouched for provenance and legacy serialization parity. |
| `TPAI.Module.ExamReadiness/Academic/LessonQuality.cs` | `Check`, `ValidateLegacy` | Replaces narrow `ValidChart` with `ChartNormalizer.Normalize`; emits explicit `CHART`, `CHART_UNSAFE`, `CHART_UNSUPPORTED`, `CHART_MATH_MISMATCH` (`BLOCKER`), `CHART_RENDER_LIMIT` (`REVIEW`), and `VISUAL` (`REVIEW`); clears `SOURCE_DERIVED` evidence when `EditedFigureContent` is set. |
| `TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs` | `Merge` | Supports strictly validated versioned correction of `figure` (`render_type == "chartjs"`) blocks via `EditedFigureContent`; rejects invalid/unsafe/contradictory edits; clears `Resolution` and invalidates dependent `CitationReviews`. |
| `TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs` | `Commit` | Enforces citation re-review when any block carries `EditedFigureContent != null` in addition to `EditedText != null`. |
| `TPAI.Tests/DeepTutorChartP1Tests.cs` *(new)* | `ParityFixtures_MatchExpectedQualityClassificationAndGate`, `LegacyPublicationGate_BlocksContradictoryQuadraticChart_AndAcceptsUpstreamOptionsChart`, `ValidChartStillRequiresHumanVisualReviewBeforeApproval`, `ChartNormalizer_VerifiesQuadraticMetadataAndRejectsDuplicateKeysAndAxisClipping`, `BlueprintMerge_SupportsValidatedVersionedFigureCorrection_PreservesProvenanceAndInvalidatesReview` | 48 deterministic backend tests covering all 44 shared parity fixtures, legacy publication gating, human review enforcement, and versioned figure correction. |
| `TPAI.Tests/LessonQualityTests.cs` | `ChartContract` | Updated pre-P1 test case (`options.plugins: {}` now valid) and added unsupported-plugin case (`options.plugins.annotation`), matching specific blocker codes. |

### Frontend (`frontend/src/`)
| File | Key Symbols | Purpose |
|---|---|---|
| `components/chartNormalizer.ts` *(new)* | `normalizeDeepTutorChart`, `extractQuadraticClaims`, `evaluateQuadratic`, `isPointOnQuadratic`, `sampleQuadraticCurve`, `formatQuadratic` | Exact TypeScript parity twin of `ChartNormalizer.cs` with raw JSON structure/duplicate-key scanner and deterministic quadratic sampler. |
| `components/QuadraticGraph.tsx` *(new)* | `QuadraticGraph` | Dedicated accessible SVG renderer for validated quadratic curves (`y = ax² + bx + c`): 120+ deterministic samples + exact vertex + original sample dots + sample verification table; never draws a V-shaped polyline. |
| `components/LessonFigure.tsx` | `LessonFigure`, `renderChart`, `renderDataChart`, `renderMathMismatchWarning` | Routes normalized Chart.js configs to `QuadraticGraph`, honest data chart (`line`/`bar`/`scatter` honoring safe styling/options/axes), Vietnamese `role="alert"` contradiction view with preserved sample table, or safe fallback; keeps `svg` and `mermaid` unchanged. |
| `components/LessonPreview.tsx` | `LessonBlock`, `Block` | Uses `block.editedFigureContent ?? code` for chart rendering while preserving the original raw `block` inside `<Diagnostics>`. |
| `components/LessonPreview.css` | `.lesson-chart-legend`, `.lesson-chart-note`, `.lesson-chart-alert` | Clean responsive styles for legend, captions, and high-contrast math-contradiction alerts on desktop and 375px mobile viewports. |
| `features/blueprint/BlueprintPage.tsx` | `BlueprintPage` | Adds minimal versioned JSON textarea for `figure` (`chartjs`) blocks inside the existing manual edit drawer and includes `editedFigureContent` in `needsCitationReview`. |
| `components/LessonFigureChartP1.test.tsx` *(new)* | 49 tests | Shared 44-fixture parity suite plus SVG coordinate geometry verification for Cases 1–5 and non-math charts. |
| `components/chartNormalizer.test.ts` *(new)* | 6 tests | Unit tests for equation parsing, `M(2,2)`/`N(2,3)` membership, curve sampling, duplicate keys, axis clipping, and payload size limits. |
| `components/QuadraticGraph.test.tsx` *(new)* | 3 tests | Intermediate-point geometric accuracy (`x = -1.5, -1, 0.5, 1, 1.5`), reference scatter series alongside parabola, and shifted vertex marker. |
| `features/curricula/CurriculaChartPreview.test.tsx` *(new)* | 1 test | Cross-screen verification for `CurriculumDetailPage` using shared `LessonPreview`/`LessonFigure`. |
| `components/LessonPreview.test.tsx`, `features/ai-studio/AiStudioPage.test.tsx` | Existing suites | Updated baseline assertions for accepted `options.plugins: {}` and `QuadraticGraph` accessible label in AI Studio preview. |

---

## 2. Architectural Decisions

1. **Zero Modification to Vendored DeepTutor (`vendor/deeptutor/`):**
   - DeepTutor v1.7.7 is a pinned third-party snapshot (`docs/vendor-deeptutor-provenance.md`). Its Chart.js contract (`strict JSON` with `type`, `data`, `options`) is standard upstream behavior, not an upstream security bug. Adapting TalentPrep cleanly via a deterministic normalization layer preserves vendor upgradability and provenance.
2. **Deterministic Static SVG Instead of Runtime Chart.js Canvas:**
   - Executing provider-supplied configs in `new Chart(ctx, config)` expands the attack surface (plugin hooks, callbacks, prototype gadgets, canvas accessibility loss) and adds bundle weight. Extending the existing deterministic SVG architecture keeps zero runtime JS evaluation, zero new dependencies, small bundle size (`index.js` remains `351.81 kB` / `104.16 kB` gzip), native screen-reader `<desc>`/`<title>` support, and exact mathematical geometry assertions in tests.
3. **Single Source of Parity Truth (`parity-fixtures.json`):**
   - Both xUnit (.NET) and Vitest (TypeScript) load the exact same 44-fixture JSON file so any drift between backend validation and frontend rendering immediately fails CI.
4. **Actionable, Safe Human Correction Path (`EditedFigureContent`):**
   - Blueprint lessons already reviewed or carrying verified citations cannot use AI regeneration (`BlueprintBook.Generate:391`). Adding strictly validated `EditedFigureContent` to `BlueprintBook.Merge` lets an Academic Manager correct a contradictory or unsupported Chart.js payload in a new revision while preserving original `Payload`, resetting `Resolution`, invalidating dependent `CitationReviews`, and enforcing `ChartNormalizer.Normalize(...).IsSupported` on save. Targeted AI lesson regeneration also remains intact for unreviewed unlocked lessons.

---

## 3. Dependency Changes

**None.** Zero NuGet packages, zero npm packages, and zero database migrations were added or modified.

---

## 4. Known Limitations and Deliberate Non-Goals

- **Chart.js subset only:** `pie`, `doughnut`, `radar`, `bubble`, `polarArea`, logarithmic/time scales, stacked bars, reversed axes, `indexAxis: "y"`, dual axes, mixed dataset types, and third-party plugins fail safely as `CHART_UNSUPPORTED` rather than rendering inaccurately.
- **Quadratic scope only:** Mathematical curve generation currently supports quadratic functions $y = ax^2 + bx + c$ ($a \neq 0$). Higher-order polynomials, rational, trigonometric, or piecewise symbolic functions are out of scope for this P1 fix.
- **Label-derived equations are not source provenance:** A formula parsed from `dataset.label` or `title` verifies internal chart consistency only; `VISUAL` (`REVIEW`) remains mandatory so an Academic Manager independently verifies the figure against the source textbook.
- **No LIVE_E2E write test:** Real DeepTutor/LLM book generation remains mocked (`LIVE_E2E = BLOCKED`).
