# DeepTutor Chart.js P1 Regression Fixtures

This directory contains sanitized, deterministic, language-independent JSON fixtures shared by both:

- Backend (.NET 8 / xUnit): `backend/src/TPAI.Tests/DeepTutorChartP1Tests.cs`
- Frontend (TypeScript / Vitest): `frontend/src/components/LessonFigureChartP1.test.tsx`

## Provenance Classification

No fixture in this directory contains private production documents, student PII, credentials, tokens, or proprietary PDF text. Every fixture in `parity-fixtures.json` declares its exact `provenance` value:

| Provenance Tag | Meaning | Evidence Basis |
|---|---|---|
| `reconstructed-upstream-schema` | Reconstructed from vendored DeepTutor v1.7.7 source contracts and prompts (NOT a live upstream capture). | `vendor/deeptutor/deeptutor/book/blocks/figure.py`, `vendor/deeptutor/deeptutor/agents/visualize/prompts/en/code_generator_agent.yaml` (`rules_chartjs`), `vendor/deeptutor/deeptutor/agents/visualize/utils.py` (`validate_visualization`), `vendor/deeptutor/deeptutor/visualizers/builtin.py` (`_json_visualization_validator`). |
| `legacy-repo-contract` | Derived directly from pre-existing TalentPrep repository unit tests at baseline `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`. | `backend/src/TPAI.Tests/LessonQualityTests.cs`, `frontend/src/components/LessonPreview.test.tsx`. |
| `synthetic-math` | Synthetic Grade 9 quadratic function and non-mathematical dataset fixtures built to verify mathematical geometry, interpolation accuracy, and semantic separation. | P1 specification Section 4 Cases 1–5 and broader correctness rules. |
| `synthetic-negative` | Synthetic malformed, contradictory, unsupported, or limit-exceeding configurations used to verify fail-closed classification and academic gating. | P1 specification Sections 3, 4 (Case 6), 5, and 7. |
| `synthetic-security` | Synthetic adversarial inputs (XSS, script URIs, prototype pollution, callbacks, external resource references) used to verify zero code execution and strict sanitization. | P1 specification Sections 3 and 7. |

> **Important:** Zero fixtures in this set are claimed to be live captures from a running DeepTutor/LLM instance. Live DeepTutor generation remains `BLOCKED` and separate from deterministic fixture verification.

## Fixture Index (`parity-fixtures.json`)

- `DT-CHART-001` – `DT-CHART-008`: Legacy charts and upstream-compatible Chart.js configs (`options`, `scales`, `plugins.title`, `plugins.legend`, `borderColor`, `backgroundColor`, `borderWidth`, `pointRadius`, `showLine`, `tension`, multi-XY, nonuniform/unsorted X, negative bars, scatter).
- `DT-CHART-009` – `DT-CHART-013`, `DT-CHART-044`: Validated quadratic function graphs (`y = x²`, `y = 0.5x²`, `y = -x² + 2`, `y = 2x² - 4x + 1`, structured `math` spec, multi-parabola comparison).
- `DT-CHART-014` – `DT-CHART-015`: Non-mathematical data charts (sparse XY without equation; symmetric business metric series that must remain piecewise linear).
- `DT-CHART-016` – `DT-CHART-020`: Mathematical contradictions and invalid quadratic claims (label/data mismatch, structured math/data mismatch, `a = 0`, degenerate single-X domain, title-vs-dataset equation contradiction).
- `DT-CHART-021` – `DT-CHART-028`: Valid Chart.js shapes that remain explicitly unsupported (`pie`, logarithmic scale, stacked axis, reversed axis, horizontal `indexAxis: "y"`, nested unknown scale option, unknown plugin, mixed dataset type).
- `DT-CHART-029` – `DT-CHART-033`: Malformed JSON, `NaN`, numeric overflow, mixed point types, bar chart missing `labels`.
- `DT-CHART-034` – `DT-CHART-040`: Security regression cases (`<script>`, `javascript:`, `__proto__`, nested `constructor`, `onClick` handler, `url(https://...)`, external URL in title).
- `DT-CHART-041` – `DT-CHART-043`: Complexity and nesting limits (>100 points, >8 datasets, >12 JSON nesting depth).
