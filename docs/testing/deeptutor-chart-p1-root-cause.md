# DeepTutor Chart P1 — Root-Cause Analysis

- **Repository:** `https://github.com/Chau165/TelentPrepAI_Test.git`
- **Local Working Directory:** `P:\TelentPrepAI_Test` (in-place edit; no additional worktree or clone created)
- **Baseline Commit (`origin/main`):** `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`
- **Branch:** `codex/deeptutor-chart-math-p1`
- **TDD RED Checkpoint SHA:** `bf9ae2ee71d5b5def5ceac837d971bef6a0d1eb8`
- **Tested Implementation (TDD GREEN) SHA:** `4ca0fcb25f87a9765b4063cd1429dc201f4dfbcf`

---

## 1. Confirmed Root Causes

### Defect A — Chart.js Contract Mismatch Between DeepTutor v1.7.7 and TalentPrep

Upstream DeepTutor v1.7.7 (vendored unmodified under `vendor/deeptutor/`) explicitly instructs its visualization generator (`rules_chartjs`) to produce strict JSON Chart.js configurations containing `"type"`, `"data"`, `"options"` (for axes, titles, and legends), and dataset styling (colors, line widths, point radii, smoothing hints):

- `vendor/deeptutor/deeptutor/agents/visualize/prompts/en/code_generator_agent.yaml` (`rules_chartjs`, lines 112–123):
  - Requires `"type"` and `"data"`, explicitly instructs `include "options" for axis/legend config`, and requests a modern color palette (`borderColor`, `backgroundColor`, etc.).
- `vendor/deeptutor/deeptutor/visualizers/builtin.py` (`_json_visualization_validator`, lines 63–105):
  - Validates `"type"`, `"data.datasets"` (each with `"label"` and `"data"`), and permits optional `"options"` object.
- `vendor/deeptutor/deeptutor/agents/visualize/utils.py` (`validate_visualization`, lines 145–159):
  - Validates strict JSON object containing `"type"` and `"data"`.
- `vendor/deeptutor/deeptutor/book/blocks/figure.py` (`FigureGenerator._generate`, lines 28–133):
  - Packages the validated JSON into `payload = { "render_type": "chartjs", "code": { "language": "javascript", "content": final_code }, "description": ..., "chart_type": ... }`.

At baseline `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`, both TalentPrep backend and frontend enforced an overly narrow key allowlist:

- **Backend:** `backend/src/TPAI.Module.ExamReadiness/Academic/LessonQuality.cs` (`ValidChart`, lines 178–215):
  - `Only(root, "type", "data")` rejected **every** Chart.js configuration containing `"options"`.
  - `Only(set, "label", "data")` rejected **every** dataset containing `borderColor`, `backgroundColor`, `borderWidth`, `pointRadius`, `showLine`, `tension`, `fill`, `borderDash`, etc.
  - `Label` regex (`[<>{}\[\]();:\x00-\x1f]`) and 40-char cap rejected legitimate Vietnamese/educational labels containing parentheses or units such as `"Nhiệt độ trung bình (°C)"` or `"Doanh thu (tỷ đồng)"`.
  - All failure modes (malformed JSON, unsafe XSS/prototype pollution, unsupported Chart.js types like `pie`, and valid upstream options) collapsed into one undifferentiated `CHART` blocker.
- **Frontend:** `frontend/src/components/LessonFigure.tsx` (`chart`, lines 9–66):
  - Mirrored the identical `only(root, 'type', 'data')` and `only(set, 'label', 'data')` rejection rules.
  - Valid upstream DeepTutor charts containing `options` or styling fell through to `"Không thể hiển thị hình an toàn. Cần kiểm tra định dạng và dữ liệu."` (captured before fix in `docs/testing/assets/deeptutor-chart-p1/before-rejected-options.png`).

### Defect B — Mathematically Incorrect Quadratic Graph Representation (V-Shaped Polyline)

At baseline `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`:

1. **Piecewise-linear interpolation of sparse parabola points:**
   - `frontend/src/components/LessonFigure.tsx` (lines 53–54) rendered all `type === "line"` charts using a single `<polyline points={points.map(...)} />`.
   - For `y = x²` with sparse points `(-2, 4), (0, 0), (2, 4)` (e.g., `frontend/src/components/LessonPreview.test.tsx:93` and `backend/src/TPAI.Tests/NativeDeepTutorTests.cs:49`), the SVG emitted `points="60,28 320,238 580,28"` — a sharp **V-shape** (captured before fix in `docs/testing/assets/deeptutor-chart-p1/before-v-shape-yx2.png`).
   - **Interpolation Error Analysis:** Between `(0, 0)` and `(2, 4)`, linear interpolation yields $y_{\text{linear}}(1) = 0 + \frac{4 - 0}{2 - 0}(1 - 0) = 2.0$, whereas the true quadratic function yields $y_{\text{true}}(1) = 1^2 = 1.0$ — a **100% relative error** at $x = 1$.
   - Cosmetic smoothing (arbitrary cubic Bézier curves or Chart.js `tension`) cannot guarantee mathematical fidelity because cubic splines overshoots/undershoots depend on tension heuristics rather than $y = ax^2 + bx + c$.
2. **Categorical index distortion for numeric labels:**
   - `LessonFigure.tsx` (line 41) used `xy = labels === undefined`, treating numeric `labels` such as `[-2, -1, 0, 1, 2]` or `["-2", "-1", "0", "1", "2"]` as evenly spaced category indices instead of true numeric X coordinates.
3. **Absence of chart mathematical consistency verification:**
   - `LessonQuality.cs` (`Check`, lines 137–145) never checked whether a chart claiming a quadratic formula (e.g., `"label": "y = x²"`) actually agreed with its sample points (e.g., points following `y = 0.5x²`). Contradictory graphs passed validation with only a generic `VISUAL` review item, risking silent academic approval.

---

## 2. End-to-End Figure Lifecycle (Producer → Renderer → Publication)

| Stage | File & Symbol | Role |
|---|---|---|
| 1. Upstream Producer (unmodified) | `vendor/deeptutor/deeptutor/book/blocks/figure.py` → `FigureGenerator._generate` | Runs `VisualizePipeline` (`render_mode="figure"`), validates strict JSON via `validate_visualization`, emits `figure` block payload. |
| 2. Extraction | `backend/src/TPAI.Module.ExamReadiness/Academic/BookContentExtractor.cs` → `ExtractLessons`; `LessonBlock.cs` → `LessonBlock.Read` | Extracts structured `LessonBlock[]`, enforces size limits (128 KB/block, 512 KB/page), preserves raw `Payload`, prevents figure code from leaking into `BodyText`. |
| 3. Normalization & Math Audit (Backend) | `backend/src/TPAI.Module.ExamReadiness/Academic/ChartNormalizer.cs` → `Normalize`; `LessonQuality.cs` → `Check`, `RequireReview`, `ValidateLegacy` | Strictly validates JSON, security, supported Chart.js contract, and quadratic equation vs. sample point agreement; maps outcomes to `VISUAL`, `CHART_RENDER_LIMIT`, `CHART`, `CHART_UNSAFE`, `CHART_UNSUPPORTED`, `CHART_MATH_MISMATCH`. |
| 4. Authoring, Versioning & History | `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs` → `Generate`, `Merge`; `BlueprintHistory.cs` → `Read`, `Write` | Stores immutable `Payload` with `SnapshotIndex` deduplication; supports targeted AI regeneration AND strictly validated versioned correction (`EditedFigureContent`) with mandatory review/citation invalidation. |
| 5. Approval & Publication | `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs` → `Commit`, `SynchronizeLessonCitations`; `AcademicCurriculumEndpoints.cs` | Blocks approval/publish if `State == "BLOCKED"` or unreviewed `NEEDS_REVIEW`; enforces citation re-review when `EditedText` or `EditedFigureContent` is present. |
| 6. Read Projection (AI Studio) | `backend/src/TPAI.Module.ExamReadiness/Academic/GenerationJobDrafts.cs` → `SelectBlueprintLessons`, `ProjectBlueprintDrafts` | Projects immutable job-scoped `ContentJson` preserving `blocks`, `quality`, and `provenance`. |
| 7. Shared Frontend Rendering | `frontend/src/components/chartNormalizer.ts` → `normalizeDeepTutorChart`; `LessonFigure.tsx`; `QuadraticGraph.tsx`; `LessonPreview.tsx` | Identical normalization contract; renders validated `QuadraticGraph` (120+ deterministic samples + vertex + original points), honest data charts, or explicit Vietnamese math-mismatch / unsupported / unsafe fallbacks across `BlueprintPage`, `AiStudioPage`, and `CurriculaPage`. |

---

## 3. Minimal Reproducible Examples

### Example A — Valid Upstream Chart Rejected at Baseline (`DT-CHART-010`)

```json
{
  "type": "line",
  "data": {
    "labels": ["-2", "-1", "0", "1", "2"],
    "datasets": [
      {
        "label": "y = 0.5x²",
        "data": [2, 0.5, 0, 0.5, 2],
        "borderColor": "#2563eb",
        "backgroundColor": "rgba(37, 99, 235, 0.15)",
        "borderWidth": 2,
        "pointRadius": 4,
        "tension": 0.3,
        "showLine": true
      }
    ]
  },
  "options": {
    "responsive": true,
    "plugins": {
      "title": { "display": true, "text": "Đồ thị hàm số y = 0.5x²" },
      "legend": { "display": true, "position": "top" }
    },
    "scales": {
      "x": { "title": { "display": true, "text": "x" } },
      "y": { "title": { "display": true, "text": "y" }, "beginAtZero": true }
    }
  }
}
```

- **Baseline (`e0cd67b`):** Backend emits `CHART` BLOCKER (`ValidChart` rejects `options` and dataset styling); Frontend shows `"Không thể hiển thị hình an toàn..."` (`before-rejected-options.png`).
- **Corrected (`4ca0fcb`):** Normalized as `VALID_SUPPORTED` / `QUADRATIC_FUNCTION` (`a=0.5, b=0, c=0`), `tension: 0.3` ignored with `CHART_RENDER_LIMIT` REVIEW note + `VISUAL` REVIEW gate; Frontend renders true `y = 0.5x²` parabola with title, legend, and axis titles (`after-parabola-05x2-options.png`).

### Example B — Sparse `y = x²` Drawn as V-Shape at Baseline (`DT-CHART-009`)

```json
{
  "type": "line",
  "data": {
    "datasets": [
      {
        "label": "y=x²",
        "data": [{"x": -2, "y": 4}, {"x": 0, "y": 0}, {"x": 2, "y": 4}]
      }
    ]
  }
}
```

- **Baseline (`e0cd67b`):** Rendered `<polyline points="60,28 320,238 580,28">` (V-shape; $y_{\text{linear}}(1) = 2.0$, error = 100%; `before-v-shape-yx2.png`).
- **Corrected (`4ca0fcb`):** Validated `y = x²` against all 3 sample points (`residual = 0`), rendered `<path data-chart-role="quadratic-curve">` with 121 deterministic curve samples + vertex marker `I(0; 0)` + all 3 sample circles; Chromium measurement at $x = 1$ gives $y = 1.0000$ (`after-parabola-yx2.png`).

### Example C — Contradictory Label vs. Data (`DT-CHART-016`)

```json
{
  "type": "line",
  "data": {
    "datasets": [
      {
        "label": "y = x²",
        "data": [{"x": -2, "y": 2}, {"x": -1, "y": 0.5}, {"x": 0, "y": 0}, {"x": 1, "y": 0.5}, {"x": 2, "y": 2}]
      }
    ]
  }
}
```

- **Baseline (`e0cd67b`):** Passed `ValidChart` with NO mathematical error; `ValidateLegacy` did not throw; rendered misleadingly under label `y = x²`.
- **Corrected (`4ca0fcb`):** Both Backend and Frontend classify as `SEMANTICALLY_INCONSISTENT` (`CHART_MATH_MISMATCH`, `BLOCKER`), blocking `RequireReview` and `ValidateLegacy`; Frontend displays an accessible Vietnamese `role="alert"` listing mismatched points alongside the preserved original sample table (`after-math-contradiction.png`).
