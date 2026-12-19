# DeepTutor Chart P1 — Compatibility & Mathematical Graph Contract

This contract is enforced identically by:
- **Backend (.NET 8):** `backend/src/TPAI.Module.ExamReadiness/Academic/ChartNormalizer.cs`
- **Frontend (TypeScript):** `frontend/src/components/chartNormalizer.ts`
- **Shared Parity Fixtures:** `docs/testing/fixtures/deeptutor-charts/parity-fixtures.json` (44/44 identical classification outcomes)

---

## 1. Strict Parsing, Limits, and Security Boundaries

| Constraint | Exact Limit / Rule | Failure Outcome / Quality Code |
|---|---|---|
| Payload encoding | Strict JSON only (`JSON.parse` / `JsonDocument.Parse` with comments and trailing commas disallowed). No `eval`, `new Function`, JS callbacks, or Chart.js runtime script execution. | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_INVALID_JSON`) |
| Max raw size | `128,000` characters | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_LIMIT_EXCEEDED`) |
| Max JSON nesting depth | `12` levels (checked before option allowlisting) | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_LIMIT_EXCEEDED`) |
| Duplicate object keys | Disallowed at every nesting level (scanned in raw JSON on TS and via `JsonElement.EnumerateObject()` on .NET) | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_DUPLICATE_KEY`) |
| Prototype-pollution keys | `__proto__`, `constructor`, `prototype`, `toString`, `valueOf`, `hasOwnProperty` rejected anywhere in tree | `MALFORMED_OR_UNSAFE` / `CHART_UNSAFE` (`CHART_PROTOTYPE_KEY`) |
| Callback / event handler keys | `onClick`, `onHover`, `onResize`, `onComplete`, `onProgress`, `callback`, `callbacks`, `external`, `generateLabels`, `filter`, `sort`, `custom`, or any `^on[A-Z]` key | `MALFORMED_OR_UNSAFE` / `CHART_UNSAFE` (`CHART_CALLBACK_FORBIDDEN`) |
| Unsafe string values | Reject `<`, `>`, `{`, `}`, ASCII control chars (`\x00-\x1f`, `\x7f`), `javascript:`, `vbscript:`, `data:`, `file:`, `http:`, `https:`, `ftp:`, `blob:`, `//`, `on[a-z]{2,}=`, `eval(`, `Function(`, `url(`, `expression(`, `__proto__`, `constructor`, `prototype` | `MALFORMED_OR_UNSAFE` / `CHART_UNSAFE` (`CHART_UNSAFE_VALUE`) |
| Safe CSS colors | Only `#rgb`, `#rgba`, `#rrggbb`, `#rrggbbaa`, `rgb(...)`, `rgba(...)`, `hsl(...)`, `hsla(...)`, or 17 named colors (`black`, `white`, `red`, `green`, `blue`, `orange`, `purple`, `teal`, `navy`, `gray`, `grey`, `slate`, `crimson`, `indigo`, `amber`, `emerald`, `transparent`), max 48 chars | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_INVALID_STYLE`) or `CHART_UNSAFE` if URI/markup |
| Dataset count | `1` to `8` | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_LIMIT_EXCEEDED`) |
| Points / labels per dataset | `1` to `100` | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_LIMIT_EXCEEDED`) |
| Label / title text length | `1` to `120` trimmed chars | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_INVALID_LABEL`) |
| Numeric value bounds | Finite numbers only (`!NaN`, `!Infinity`), `|v| <= 1e9` (`|coeff| <= 1e6`) | `MALFORMED_OR_UNSAFE` / `CHART` (`CHART_INVALID_NUMBER`) |

---

## 2. Supported Chart.js Schema

### 2.1 Root Object
- Allowed keys: `type` (required), `data` (required), `options` (optional), `math` (optional explicit mathematical spec).
- Root `plugins` or any unknown root key → `VALID_UNSUPPORTED` (`CHART_UNSUPPORTED`).

### 2.2 Chart Types (`type`)
- **Supported:** `"line"`, `"bar"`, `"scatter"`
- **Known Upstream but Explicitly Unsupported:** `"pie"`, `"doughnut"`, `"radar"`, `"bubble"`, `"polarArea"` → `VALID_UNSUPPORTED` (`CHART_UNSUPPORTED_TYPE`)
- **Invalid:** any other value → `MALFORMED_OR_UNSAFE` (`CHART_INVALID_TYPE`)

### 2.3 Data Object (`data`)
- Allowed keys: `datasets` (required), `labels` (optional).
- **`scatter`:** must omit `labels`; `datasets[i].data` must be `{ "x": number, "y": number }[]` (`xAxisMode = "xy"`).
- **`bar`:** must provide `labels`; `datasets[i].data` must be `number[]` matching `labels.length` (`xAxisMode = "category"`).
- **`line`:**
  - Without `labels`: `datasets[i].data` must be `{ "x": number, "y": number }[]` (`xAxisMode = "xy"`). Preserves exact numeric spacing and provider point order.
  - With `labels`: `datasets[i].data` must be `number[]` matching `labels.length`. `xAxisMode` is resolved deterministically:
    1. `options.scales.x.type === "linear"` → `"numeric"` (all labels must parse as finite numbers).
    2. `options.scales.x.type === "category"` → `"category"`.
    3. All labels are JSON numbers (`[-2, -1, 0, 1, 2]`) → `"numeric"`.
    4. All labels are strict finite numeric strings (`["-2", "-1", "0", "1", "2"]`) **and** a quadratic equation claim is present → `"numeric"`.
    5. Otherwise → `"category"`.

### 2.4 Dataset Fields (`data.datasets[i]`)
- **Required:** `data`
- **Optional metadata:** `label`, `math`, `type` (accepted only if equal to root `type`; mixed types → `CHART_UNSUPPORTED_MIXED_TYPE`), `hidden` (only `false`; `true` → `CHART_UNSUPPORTED_HIDDEN_DATASET`)
- **Optional safe styling:**
  - `borderColor`, `backgroundColor`, `pointBackgroundColor`, `pointBorderColor` (safe color or color array bounded to data length)
  - `borderWidth` (`0..12`, default `2`)
  - `pointRadius` (`0..12` or array, default `4`), `pointHoverRadius` (`0..16`, ignored in static SVG)
  - `pointStyle` (10 standard Chart.js marker names)
  - `showLine` (boolean; honored semantically)
  - `tension` (`0..1`; **accepted as upstream metadata, never used for Bézier smoothing**; when `> 0`, appends a `CHART_RENDER_LIMIT` review notice)
  - `fill` (boolean; `false` is no-op; `true` appends a `CHART_RENDER_LIMIT` review notice; object/target string forms → `CHART_UNSUPPORTED_FILL`)
  - `borderDash` (array of `0..4` numbers in `[0, 40]`, rendered as SVG `strokeDasharray`)
  - `order` (integer in `[-100, 100]`)
- **Rejected semantics-changing dataset keys:** `yAxisID`, `xAxisID`, `stack`, `stepped`, `parsing`, `spanGaps`, `segment`, `cubicInterpolationMode`, or any unknown key → `VALID_UNSUPPORTED`.

### 2.5 Options Object (`options`)
- **Accepted harmless layout/metadata:** `responsive` (bool), `maintainAspectRatio` (bool), `aspectRatio` (`0.5..4`), `animation` (`bool` or `{ duration: 0..10000 }`), `interaction` (`{ mode, intersect }`), `layout` (`{ padding }`), `elements` (`{ line, point }`), `indexAxis: "x"`.
- **Accepted rendered `plugins`:**
  - `plugins.title` (`display`, `text`, `color`, `align`, `font`, `padding`) → rendered in SVG header.
  - `plugins.subtitle` → rendered in SVG subheader.
  - `plugins.legend` (`display`, `position`, `align`, `labels`) → rendered as accessible HTML legend.
  - `plugins.tooltip` (`enabled`, `mode`, `intersect` only; `callbacks`/`external` rejected as `CHART_UNSAFE`).
  - Any other plugin (e.g., `annotation`, `datalabels`, `zoom`) → `VALID_UNSUPPORTED` (`CHART_UNSUPPORTED_PLUGIN`).
- **Accepted `scales` (`x` and `y` only):**
  - `x.type`: `"linear"` | `"category"`; `y.type`: `"linear"`. (`logarithmic`, `time`, `timeseries`, `radialLinear` → `CHART_UNSUPPORTED_SCALE_TYPE`).
  - `display`: must be `true` (`false` → `CHART_UNSUPPORTED_HIDDEN_AXIS`).
  - `stacked`: must be `false` (`true` → `CHART_UNSUPPORTED_STACKED`).
  - `reverse`: must be `false` (`true` → `CHART_UNSUPPORTED_REVERSED_AXIS`).
  - `title`: rendered as axis label.
  - `min` / `max`: honored if `min < max` and they **enclose all sample points**; if they clip sample data → `SEMANTICALLY_INCONSISTENT` (`CHART_AXIS_CLIPS_DATA`).
  - `suggestedMin` / `suggestedMax`, `beginAtZero`, `grid` (`display`, `color`, `drawBorder`, `lineWidth`), `border`, `ticks` (`stepSize`, `maxTicksLimit`, `precision`, `color`, `font`, `display`; `callback` rejected as `CHART_UNSAFE`).
  - Any additional axis (`y1`, `x2`, `r`) or `indexAxis: "y"` → `VALID_UNSUPPORTED`.

---

## 3. Mathematical Function Graph Contract (`QUADRATIC_FUNCTION`)

### 3.1 Semantic Separation
1. **`DATA_VISUALIZATION`:** Default for all line, bar, and scatter charts without an explicit mathematical claim. Never infers a quadratic equation from sparse sample coordinates—even if the points happen to lie on a parabola (`DT-CHART-014`, `DT-CHART-015`).
2. **`QUADRATIC_FUNCTION`:** Activated **only** when a quadratic equation $y = ax^2 + bx + c$ ($a \neq 0$, finite $|a|,|b|,|c| \le 10^6$) is explicitly declared via:
   - **Priority 1 — Structured `math` object** (`root.math` for single-series or `datasets[i].math`):
     ```json
     { "kind": "quadratic", "a": 0.5, "b": 0, "c": 0, "domain": [-3, 3], "expression": "y = 0.5x²", "variable": "x" }
     ```
   - **Priority 2 — Validated legacy/upstream equation claim** in `datasets[i].label` (or unambiguous single-equation `options.plugins.title.text` when the single dataset has no label equation).

### 3.2 Equation Parsing Rules & Limitations
- Supports standard, Vietnamese decimal comma (`0,5x²`), caret (`x^2`, `x^{2}`), Unicode superscript (`x²`), rational coefficients (`(1/2)x²`, `1/2 x^2`, `\frac{1}{2}x^2`), negative/shifted polynomials (`y = -x² + 2`, `y = 2 - x²`, `f(x) = 2x² - 4x + 1`), and surrounding Vietnamese prose (`"Đồ thị hàm số y = 0.5x²"`).
- **Deliberate non-goals / limitations:** Not a symbolic algebra engine. Linear equations (`y = 2x + 1`), higher-degree polynomials (`y = x³`), trigonometric/rational/radical functions (`sin(x)`, `1/x`, `sqrt(x)`), and multi-equation titles (`"So sánh y = x² và y = 0.5x²"`) are never forced into quadratic mode. Explicit `a = 0` (`y = 0x² + ...` or `math.a = 0`) is rejected as `CHART_MATH_INVALID_EQUATION`.

### 3.3 Verification Tolerance & Contradiction Handling
- Every sample point $(x_i, y_i)$ in the claiming dataset must satisfy:
  $$|y_i - (ax_i^2 + bx_i + c)| \le \max\bigl(10^{-6},\; 10^{-4} \cdot \max(1, |ax_i^2 + bx_i + c|)\bigr)$$
- Contradictions between `title` and `dataset.label`, between `math.expression` and `(a, b, c)`, between equation and sample points, `a = 0`, categorical/bar axes, or degenerate single-$x$ domains without `math.domain` all fail closed as **`SEMANTICALLY_INCONSISTENT`** (`CHART_MATH_MISMATCH`, `BLOCKER`), preserving original sample points in input order for human review.
- **Deterministic Rendering (`QuadraticGraph`):** Samples $N = 120$ uniform points across `[domainMin, domainMax]` union the exact vertex $x_V = -b/(2a)$ and all sample $x_i$, plotting a true SVG `<path data-chart-role="quadratic-curve">` overlaid with original `<circle data-chart-role="sample-point">` markers and vertex indicator `I(x_V; y_V)`.

---

## 4. Outcome → Academic Quality State Mapping

| Normalizer Outcome | `LessonQuality` Issue Code | Severity | `LessonQuality.State` | `RequireReview` / `ValidateLegacy` | Frontend Rendering |
|---|---|---|---|---|---|
| `VALID_SUPPORTED` (no limitations) | `VISUAL` | `REVIEW` | `NEEDS_REVIEW` | Requires human `Resolution` | Renders `QuadraticGraph` or data SVG + sample table |
| `VALID_SUPPORTED` (with `tension`/`fill`) | `CHART_RENDER_LIMIT` + `VISUAL` | `REVIEW` | `NEEDS_REVIEW` | Requires human `Resolution` | Renders SVG + limitation note + sample table |
| `VALID_UNSUPPORTED` | `CHART_UNSUPPORTED` | `BLOCKER` | `BLOCKED` | **Blocked** (throws) | Safe Vietnamese `role="status"` fallback (no SVG) |
| `MALFORMED_OR_UNSAFE` (syntax/limits) | `CHART` | `BLOCKER` | `BLOCKED` | **Blocked** (throws) | Safe Vietnamese `role="status"` fallback (no SVG) |
| `MALFORMED_OR_UNSAFE` (security) | `CHART_UNSAFE` | `BLOCKER` | `BLOCKED` | **Blocked** (throws) | Safe Vietnamese `role="status"` fallback (no SVG) |
| `SEMANTICALLY_INCONSISTENT` | `CHART_MATH_MISMATCH` | `BLOCKER` | `BLOCKED` | **Blocked** (throws) | Red Vietnamese `role="alert"` + mismatch details + preserved sample table (no parabola) |

---

## 5. Backward Compatibility Rules

1. **Read-time normalization:** Legacy stored chart JSON payloads (`{ type, data: { labels?, datasets } }`) remain untouched in database history and are deterministically normalized on read.
2. **Additive optional edit field:** `LessonBlock.EditedFigureContent` is nullable and decorated with `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]`, so serialized JSON for existing blocks without manual figure edits is byte-for-byte unchanged (`BlueprintHistory` and `SynchronizeLessonCitations` remain 100% compatible).
3. **No schema migrations:** Zero SQL Server DDL changes are introduced.
