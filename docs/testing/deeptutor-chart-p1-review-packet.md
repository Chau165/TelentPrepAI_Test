# DeepTutor Chart P1 — Independent AI Review Packet

> This packet is self-contained so an independent AI or human reviewer can audit, challenge, and reproduce every finding without relying on chat history.

## 1. Repository & Commit Identity

- **Repository:** `https://github.com/Chau165/TelentPrepAI_Test.git`
- **Local Checkout Verified:** `P:\TelentPrepAI_Test` (edited in place; zero extra worktrees or clones created)
- **Target Base Branch:** `origin/main` (`e0cd67b9057226611ee52ef95f7c0bbfa80291fd`)
- **Feature Branch:** `codex/deeptutor-chart-math-p1`
- **Draft Pull Request:** [#7](https://github.com/Chau165/TelentPrepAI_Test/pull/7) (Draft, targeting `main`, not auto-merged)
- **GitHub Actions CI:** Run [`50501512070`](https://github.com/Chau165/TelentPrepAI_Test/actions/runs/50501512070) on `35c053ebd05f8d22713adfecc065860f178074aa` — **PASS** (`Backend Build & Test (.NET 8)` = `success`, `Frontend Build (React + TypeScript + Vite)` = `success`)
- **Commit Sequence:**
  1. `bf9ae2ee71d5b5def5ceac837d971bef6a0d1eb8` — `test: add P1 DeepTutor chart compatibility and quadratic math reproducers` (TDD RED)
  2. `4ca0fcb25f87a9765b4063cd1429dc201f4dfbcf` — `fix: add Chart.js compatibility normalizer and validated QuadraticGraph renderer` (TDD GREEN — exact tested code SHA)
  3. `35c053ebd05f8d22713adfecc065860f178074aa` — `docs: add P1 DeepTutor chart root-cause, contract, validation and independent review packet` (CI verified via run `50501512070`)
  4. Final docs-only commit records PR #7 URL and verified CI run `50501512070` without any code changes beyond `4ca0fcb`.

---

## 2. Architecture & Data Flow

```mermaid
flowchart LR
    DT["DeepTutor v1.7.7 (Unmodified Vendor)<br/>figure.py / rules_chartjs"] --> EX["BookContentExtractor<br/>& LessonBlock.Read"]
    EX --> CN["ChartNormalizer.cs<br/>(Strict JSON + Security + Math Audit)"]
    CN --> LQ["LessonQuality.Check / RequireReview / ValidateLegacy"]
    LQ --> BP["BlueprintBook.Merge (EditedFigureContent)<br/>& BlueprintHistory (SnapshotIndex)"]
    BP --> AP["BlueprintApply.Commit<br/>(Citation & Approval Gates)"]
    BP --> JD["GenerationJobDrafts<br/>(Immutable Job Projection)"]
    AP --> UI["Shared LessonPreview & LessonFigure"]
    JD --> UI
    UI --> FCN["chartNormalizer.ts<br/>(1:1 Parity Contract)"]
    FCN -->|VALID_SUPPORTED + QUADRATIC| QG["QuadraticGraph.tsx<br/>(120+ Samples + Vertex + Table)"]
    FCN -->|VALID_SUPPORTED + DATA| DG["Deterministic SVG Data Chart<br/>(line / bar / scatter)"]
    FCN -->|SEMANTICALLY_INCONSISTENT| MA["Vietnamese Math Mismatch Alert<br/>+ Preserved Sample Table"]
    FCN -->|UNSUPPORTED / UNSAFE| FB["Safe Fallback Status<br/>(Zero Script Execution)"]
```

---

## 3. Change Inventory & Fixture Index

- **Backend Production (5 files):** `ChartNormalizer.cs` *(new)*, `LessonBlock.cs`, `LessonQuality.cs`, `BlueprintBook.cs`, `BlueprintApply.cs`.
- **Backend Tests (2 files):** `DeepTutorChartP1Tests.cs` *(new)*, `LessonQualityTests.cs`.
- **Frontend Production (6 files):** `chartNormalizer.ts` *(new)*, `QuadraticGraph.tsx` *(new)*, `LessonFigure.tsx`, `LessonPreview.tsx`, `LessonPreview.css`, `BlueprintPage.tsx`.
- **Frontend Tests (6 files):** `LessonFigureChartP1.test.tsx` *(new)*, `chartNormalizer.test.ts` *(new)*, `QuadraticGraph.test.tsx` *(new)*, `CurriculaChartPreview.test.tsx` *(new)*, `LessonPreview.test.tsx`, `AiStudioPage.test.tsx`.
- **Shared Fixtures:** `docs/testing/fixtures/deeptutor-charts/parity-fixtures.json` (44 fixtures, SHA-256 `0D0916409664C55C7A8B487C057B2A58DD718A53CCB616DF2CD9E03012EFEBB7`) and `README.md`.
- **Visual Evidence:** 2 BEFORE (`e0cd67b`) + 6 AFTER (`4ca0fcb`) PNGs under `docs/testing/assets/deeptutor-chart-p1/`.
- **Vendor / Migrations / Dependencies:** `0` vendor edits, `0` SQL migrations, `0` new NuGet/npm packages.

---

## 4. Security Assumptions & Boundaries

1. Provider-generated Chart.js JSON is treated as **untrusted input**; zero `eval`, `new Function`, Chart.js runtime script execution, `dangerouslySetInnerHTML`, or external URL loading exists anywhere in the pipeline.
2. Strict JSON pre-scanning runs **before** schema traversal in both .NET and TypeScript, rejecting duplicate keys, nesting depth > 12, prototype keys (`__proto__`, `constructor`, `prototype`), callbacks/event handlers (`on*`, `callback`, `callbacks`, `external`), markup (`<`, `>`, `{`, `}`), and URI schemes (`javascript:`, `data:`, `http:`, `https:`, `url(...)`).
3. Every valid chart still carries `VISUAL` (`REVIEW` severity) so syntax validity never bypasses human academic review or citation verification.
4. Manual figure edits (`EditedFigureContent`) preserve original `Payload`, must pass `ChartNormalizer.Normalize(...).IsSupported`, clear `Resolution`, and invalidate dependent `CitationReviews`.

---

## 5. Mathematical Acceptance Criteria Mapping

| # | Spec Acceptance Criterion (Section 12) | Status | Primary Evidence |
|---|---|---|---|
| 1 | Two initial defects reproduced by deterministic failing tests | PASS | Commit `bf9ae2e` (BE 34/46 failed, FE 23/49 failed) + `before-*.png` |
| 2 | Safe upstream-style Chart.js configs with `options` & styling normalized | PASS | `DT-CHART-002..008`, `DT-CHART-010`, `DT-CHART-044` |
| 3 | Backend & frontend agree on accepted/rejected fixtures | PASS | 44/44 identical outcomes on shared `parity-fixtures.json` |
| 4 | Malicious & unsupported configs fail safely | PASS | `DT-CHART-021..043` (`CHART_UNSUPPORTED`, `CHART_UNSAFE`, `CHART`) |
| 5 | `y = x²` rendered as true quadratic curve only when explicitly validated | PASS | `DT-CHART-009`, `QuadraticGraph.test.tsx`, Chromium $y(1) = 1.0000$ |
| 6 | `y = 0.5x²` plotted accurately (`M(2,2)` on, `N(2,3)` off) | PASS | `DT-CHART-010`, `DT-CHART-017`, `chartNormalizer.test.ts`, Chromium `ratio = 0.2500` |
| 7 | Sparse dataset without validated equation not misrepresented as quadratic | PASS | `DT-CHART-014` (`DATA_VISUALIZATION`, 0 `quadratic-curve`) |
| 8 | Contradictory formulas & samples produce visible issue & academic gate | PASS | `DT-CHART-016..020` (`CHART_MATH_MISMATCH` BLOCKER + red UI alert) |
| 9 | Existing non-mathematical line charts retain intended semantics | PASS | `DT-CHART-001`, `DT-CHART-002`, `DT-CHART-015` |
| 10 | Shared lesson reader behaves consistently across Blueprint, AI Studio, Curriculum | PASS | `BlueprintPage.test.tsx`, `AiStudioPage.test.tsx`, `CurriculaChartPreview.test.tsx`, Chromium 3-route check |
| 11 | Previously passing unit & integration tests remain passing | PASS | BE 188/188 (LocalDB QA), BE 181/181 + 7 skip (CI mode), FE 114/114 |
| 12 | No unsafe execution mechanism introduced | PASS | Static SVG only; 0 `eval`/`Function`/`dangerouslySetInnerHTML`/new deps |
| 13 | Provenance, version history, citation review & publication rules intact | PASS | `BlueprintMerge_SupportsValidatedVersionedFigureCorrection_*`, `BlueprintCitationSyncTests` |
| 14 | All required review documents committed | PASS | 6 docs + fixtures + 8 PNGs under `docs/testing/` |
| 15 | Evidence index reflects actual executions, not assumptions | PASS | `deeptutor-chart-p1-evidence.json` (`LIVE_E2E` explicitly `BLOCKED`) |

---

## 6. How to Reproduce Critical Tests

```powershell
# 1. Verify checkout location & diff cleanliness
Set-Location 'P:\TelentPrepAI_Test'
git rev-parse --show-toplevel
git diff --check e0cd67b9057226611ee52ef95f7c0bbfa80291fd..HEAD

# 2. Backend restore, Release build, and CI-mode test suite
dotnet restore backend/TalentPrepAI.sln
dotnet build backend/TalentPrepAI.sln -c Release --no-restore
dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal

# 3. Focused P1 parity + academic gate tests
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~DeepTutorChartP1Tests|FullyQualifiedName~LessonQualityTests"

# 4. Frontend install, full Vitest suite, and production build
Set-Location 'P:\TelentPrepAI_Test\frontend'
npm ci --ignore-scripts --no-fund --no-audit
npm test
npm run build
```

---

## 7. Twelve Adversarial Cases for Independent Review

Independent reviewers are explicitly encouraged to try breaking the implementation with these 12 attack/edge cases:

1. **Duplicate-key smuggling:** Send `{"type":"line","type":"pie",...}` or duplicate `"options"` keys to check whether TS `JSON.parse` silently accepts what .NET rejects (must be caught by `scanRawJsonStructure` as `CHART_DUPLICATE_KEY`).
2. **Unicode homoglyph / encoded prototype pollution:** Send `\u005f\u005fproto\u005f\u005f` or `"constructor"` inside deeply nested `options.plugins.legend.labels.font`.
3. **Hidden SVG/CSS injection via color arrays:** Send `"backgroundColor": ["#0369a1", "rgb(0,0,0);background:url(https://evil.test)"]` or `"var(--evil)"` in bar chart color arrays.
4. **Mixed-degree polynomial spoofing:** Send `"label": "y = x³ + x²"` or `"label": "y = 1/x²"` or `"label": "y = sin(x) + x²"` with sample points to verify the quadratic parser NEVER strips the non-quadratic term and plots a false parabola.
5. **Near-tolerance mathematical forgery:** Send `"label": "y = 0.5x²"` with point `(2, 2.005)` (0.25% error, outside $10^{-4}$ relative tolerance) vs. `(2, 2.00001)` (rounding noise inside tolerance) to verify exact boundary precision.
6. **Subtle domain clipping via `scales.x.min`/`max` or `math.domain`:** Provide points `[-2, 2]` with `scales.x.min: -1` to ensure silent clipping is blocked as `CHART_AXIS_CLIPS_DATA`.
7. **Stealth semantics mutation via `datasets[i].hidden: true` or `scales.y.reverse: true` or `scales.y.stacked: true`:** Confirm every semantics-altering flag triggers `CHART_UNSUPPORTED` rather than silent omission.
8. **Cross-title vs. dataset formula conflict:** Set `options.plugins.title.text: "Đồ thị y = -x² + 2"` with single dataset `label: "y = x²"` and points matching `x²` to verify contradiction is still caught (`CHART_MATH_MISMATCH`).
9. **Approval bypass via manual `EditedFigureContent`:** Attempt to submit `EditedFigureContent` containing `<script>` or contradictory math through `BlueprintBook.Merge`, or submit valid `EditedFigureContent` and immediately call `BlueprintApply.Commit` without re-reviewing `Resolution` and invalidated `CitationReviews`.
10. **Legacy history / SnapshotIndex compatibility:** Verify `BlueprintHistory.Write` + `Read` round-trips lessons where revision 1 has `EditedFigureContent == null` (omitted from JSON) and revision 2 adds `EditedFigureContent`, without breaking `SynchronizeLessonCitations`.
11. **ReDoS / nesting depth stress:** Feed a 120-char string with repeated `y = y = y = ...` or 15 nested JSON objects (`DT-CHART-043`) and verify deterministic linear-time rejection (`< 50 ms`).
12. **Category-axis parabola trap:** Send `type: "bar"` or `options.scales.x.type: "category"` with `"label": "y = x²"` and numeric string labels `["-2", "0", "2"]` to confirm it fails closed as `CHART_MATH_CATEGORY_AXIS` instead of plotting a parabola over categorical bars.

---

## 8. Explicit Unresolved Risks

- **`LIVE_E2E = BLOCKED` (High for production sign-off, out of scope for P1 unit/mock phase):** No live DeepTutor book generation, live KB ingestion, or real LLM Chart.js capture was executed; upstream schemas are verified from vendored DeepTutor v1.7.7 code and prompts only.
- **Real LLM syntax drift (Medium):** An LLM may emit non-strict JS object literals (single quotes, unquoted keys, `callback: function(v){...}`) or unsupported chart types (`pie`, `radar`). TalentPrep intentionally fails closed (`CHART` / `CHART_UNSAFE` / `CHART_UNSUPPORTED`) rather than executing untrusted JS; reviewers must use manual `EditedFigureContent` or targeted regeneration.
- **Quadratic-only mathematical engine (Low–Medium):** Non-quadratic mathematical curves (cubic, trigonometric, rational, absolute value) remain represented as explicitly labeled sampled-data plots unless future phases add dedicated verified renderers.
- **Classic AI Studio / Curriculum figure editing (Low):** `EditedFigureContent` versioned editing is integrated into Main Flow 1 Blueprint (`BlueprintBook.Merge` / `BlueprintPage.tsx`); classic Curriculum JSON modal edits still go through `LessonQuality.ValidateLegacy` on publish.

---

## 9. Suggested Independent Review Decision Rubric

| Verdict | Criteria |
|---|---|
| **PASS (Ready for Independent Sign-off & QA Integration)** | All 15 acceptance criteria reproduce green; all 12 adversarial cases fail closed or behave as documented; Backend/Frontend parity is 44/44; zero unsafe execution mechanisms; zero vendor/migration drift; GitHub Actions CI passes on final HEAD. |
| **CONDITIONAL PASS** | Core Chart.js normalization and quadratic math verification pass, but minor edge-case gaps (e.g., an additional safe Chart.js option or non-critical UI polish) are noted as tracked follow-ups without security or mathematical regressions. |
| **FAIL** | Any mathematical falsehood passes as verified (e.g., V-shape rendered for validated `y = x²`, wrong equation passes without `CHART_MATH_MISMATCH`), any backend/frontend parity divergence on accepted/rejected payloads, any XSS/prototype-pollution/external-URL bypass, or any broken publication/citation gate. |
