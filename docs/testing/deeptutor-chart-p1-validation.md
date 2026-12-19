# DeepTutor Chart P1 — Validation & Test Evidence

- **Local Working Directory:** `P:\TelentPrepAI_Test` (`git rev-parse --show-toplevel` = `P:/TelentPrepAI_Test`)
- **Branch:** `codex/deeptutor-chart-math-p1`
- **Baseline SHA (`origin/main`):** `e0cd67b9057226611ee52ef95f7c0bbfa80291fd`
- **TDD RED Commit SHA:** `bf9ae2ee71d5b5def5ceac837d971bef6a0d1eb8`
- **Tested Implementation SHA:** `4ca0fcb25f87a9765b4063cd1429dc201f4dfbcf`
- **Environment:** Windows · .NET SDK `9.0.321` (target `net8.0`) · Node `v26.7.0` · npm `11.17.0` · Vitest `4.1.12` · Vite `6.4.6` · Chromium `159.0.8154.6` (Playwright headless) · SQL Server LocalDB `(localdb)\MSSQLLocalDB` (`DESKTOP-NHQ7QPL\LOCALDB#22D32ED3`)
- **Recorded Date:** `2026-12-19` (UTC+7)

---

## 1. Execution Matrix (RED → GREEN → Full Regression → SQL QA → Browser)

| Layer | Stage | Command | Result | Pass / Fail / Skip | Duration | Notes |
|---|---|---|---|---|---|---|
| BASELINE | BEFORE Build | `npm run build` (in `frontend`) at `e0cd67b` | PASS | — / 0 / 0 | 15.24s | Built unmodified baseline to capture BEFORE visual evidence. |
| BASELINE | BEFORE Browser | `node capture-before.cjs` against baseline `frontend/dist` | PASS (Repro Confirmed) | 2 / 0 / 0 | <5s | Confirmed `polyline points="60,28 320,238 580,28"` (V-shape) and rejected `options` fallback. |
| UNIT (BE) | **TDD RED** | `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj -c Release --filter "FullyQualifiedName~DeepTutorChartP1Tests" --verbosity normal` | **FAIL (Expected RED)** | 12 / **34** / 0 | 3.11s | 0 compile errors; failed on Defect A (`options`/styling) & Defect B (unblocked contradictory chart). Committed at `bf9ae2e`. |
| UNIT (FE) | **TDD RED** | `npx vitest run src/components/LessonFigureChartP1.test.tsx` (in `frontend`) | **FAIL (Expected RED)** | 26 / **23** / 0 | 11.30s | Failed on Defect A (`options`/styling/parentheses) & Defect B (V-shape polyline, missing contradiction alert). Committed at `bf9ae2e`. |
| UNIT (BE) | **TDD GREEN** | `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj -c Release --filter "FullyQualifiedName~DeepTutorChartP1Tests\|FullyQualifiedName~LessonQualityTests" --verbosity normal` | **PASS** | **106** / 0 / 0 | 3.40s | 48 new P1 tests + 58 `LessonQualityTests` cases all green; 0 warnings. |
| UNIT (FE) | **TDD GREEN** | `npx vitest run src/components/LessonFigureChartP1.test.tsx src/components/chartNormalizer.test.ts src/components/QuadraticGraph.test.tsx src/components/LessonPreview.test.tsx src/features/ai-studio/AiStudioPage.test.tsx` | **PASS** | **90** / 0 / 0 | 29.14s | All 44 parity fixtures, unit tests, geometry tests, and AI Studio test green. |
| BUILD (BE) | Full Release | `dotnet restore backend/TalentPrepAI.sln` && `dotnet build backend/TalentPrepAI.sln -c Release --no-restore` | **PASS** | — / 0 / 0 | 6.50s | `0 Warning(s), 0 Error(s)`. |
| UNIT (BE) | Full CI Mode | `dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal` | **PASS** | **181** / 0 / **7** | 11.57s | 7 SQL opt-in tests skipped accurately (matches GitHub Actions CI behavior without LocalDB flags). |
| INTEGRATION (SQL QA) | Isolated LocalDB | `dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal -m:1` (with `TPAI_RUN_SQLSERVER_CRUD=1` → `TPAI_Stab_f7e4b5613d93_Test`, `TPAI_RUN_SQLSERVER_READONLY=1` → `TPAI_Read_c6bb6dbe5048_Test`) | **PASS** | **188** / 0 / 0 | 17.43s | All 7 SQL CRUD + ReadOnly tests passed; DeepTutor writes mocked; read-only DB verified untouched. |
| INSTALL (FE) | Clean Install | `npm ci --ignore-scripts --no-fund --no-audit` (in `frontend`) | **PASS** | — / 0 / 0 | 35s | Deterministic lockfile install, 0 dependency changes. |
| UNIT (FE) | Full Suite | `npm test` (in `frontend`) | **PASS** | **114** / 0 / 0 | 63.19s | 10 test files including Blueprint, AI Studio, Curriculum, Sources, App, LessonPreview, Chart P1. |
| BUILD (FE) | Production | `npm run build` (`tsc -b && vite build`, in `frontend`) | **PASS** | — / 0 / 0 | 10.67s | Entry JS `351.81 kB` (gzip `104.16 kB`), `LessonPreview` chunk `237.79 kB` (gzip `70.59 kB`). |
| BROWSER | Chromium QA | `node verify-browser-after.cjs` against `frontend/dist` (synthetic API responses) | **PASS** | **8 checks** / 0 / 0 | <10s | Verified geometry (`y(1)=1.0000`, `ratio=0.2500`), Blueprint/AI Studio/Curriculum parity, keyboard Enter, 375px mobile width, 0 console/page errors, 0 external requests. |
| CI (GitHub Actions) | PR #7 (`35c053e`) | GitHub Actions Run `50501512070` (`https://github.com/Chau165/TelentPrepAI_Test/actions/runs/50501512070`) | **PASS** | **2 jobs** / 0 / 0 | — | Both `Backend Build & Test (.NET 8)` and `Frontend Build (React + TypeScript + Vite)` completed `success` on Ubuntu Linux (.NET 8 + Node 22). |
| LIVE_E2E | Live DeepTutor | Not executed (unauthorized live KB/Book/LLM writes) | **BLOCKED** | — / 0 / 0 | — | Mocked provider tests do NOT establish live DeepTutor/LLM acceptance. |

---

## 2. Mathematical Correctness Verification

| Case | Fixture ID | Equation | Sample Points | Expected Behavior | Observed Result |
|---|---|---|---|---|---|
| Case 1 | `DT-CHART-009` | $y = x^2$ | $(-2,4), (0,0), (2,4)$ | True U-shaped parabola; $y(1) = 1.0$ (not linear $2.0$); no V-shaped polyline; 3 sparse samples kept. | **PASS** — `polyline` count = `0`; 121 sampled curve points; Chromium measured $y(1) = 1.0000$; `QuadraticGraph.test.tsx` verified $x \in \{-1.5, -1, 0.5, 1, 1.5\}$. |
| Case 2 | `DT-CHART-010` | $y = 0.5x^2$ | $(-2,2), (-1,0.5), (0,0), (1,0.5), (2,2)$ | Curve matches $0.5x^2$; $M(2,2)$ on curve, $N(2,3)$ off curve; never substitutes $x^2$; upstream `options` rendered. | **PASS** — Chromium measured $y(1)/y(2) = 0.2500$; `chartNormalizer.test.ts` & `QuadraticGraph.test.tsx` verified $M(2,2)$ on curve and $N(2,3)$ off curve; `tension: 0.3` ignored with review notice. |
| Case 3 | `DT-CHART-011` | $y = -x^2 + 2$ | $(-2,-2), (-1,1), (0,2), (1,1), (2,-2)$ | Downward-opening parabola; vertex $(0,2)$ highest on screen; non-inverted Y axis. | **PASS** — `syVertex < syEndLeft` and `syVertex < syEndRight`; `opensUp = false`. |
| Case 4 | `DT-CHART-012` | $y = 2x^2 - 4x + 1$ | $(-1,7), (0,1), (1,-1), (2,1), (3,7)$ | Shifted vertex $I(1; -1)$ at exact minimum; intercept $(0,1)$ verified. | **PASS** — Lowest SVG point matches `I(1; -1)` within 1 px; vertex marker tooltip confirms `Đỉnh I(1; -1)`. |
| Case 5 | `DT-CHART-014` | None (`"Dữ liệu đo thực nghiệm"`) | $(-2,4), (0,0), (2,4)$ | Must NOT invent a parabola; displays labeled sampled-data plot. | **PASS** — `semanticMode = DATA_VISUALIZATION`; `quadratic-curve` count = `0`; honest sampled-data caption rendered. |
| Case 6 | `DT-CHART-016` | Label `y = x²` vs. $0.5x^2$ points | $(-2,2), (-1,0.5), (0,0), (1,0.5), (2,2)$ | Detect contradiction, refuse verified parabola, show Vietnamese warning, block approval. | **PASS** — Both BE & FE return `SEMANTICALLY_INCONSISTENT` (`CHART_MATH_MISMATCH`, `BLOCKER`); `RequireReview` & `ValidateLegacy` throw; UI shows red `role="alert"` + preserved sample table. |
| Non-math | `DT-CHART-002`, `DT-CHART-015` | None (temperature / revenue) | `[22,25,28,24]`, `[4,0,4]` | Preserve piecewise-linear data semantics even when `[4,0,4]` looks parabolic. | **PASS** — `<polyline>` preserved; zero quadratic inference. |

---

## 3. Backend / Frontend Fixture Parity & Security Regression Results

- **Shared fixture file:** `docs/testing/fixtures/deeptutor-charts/parity-fixtures.json` (SHA-256: `0D0916409664C55C7A8B487C057B2A58DD718A53CCB616DF2CD9E03012EFEBB7`).
- **Parity count:** **44 / 44** identical outcomes across Backend (`DeepTutorChartP1Tests`) and Frontend (`LessonFigureChartP1.test.tsx`).
- **Security fixtures verified (all rejected as `CHART_UNSAFE`, 0 scripts/iframes/external requests):**
  - `DT-CHART-034`: `<script>alert(1)</script>` in labels
  - `DT-CHART-035`: `javascript:alert(1)` in dataset label
  - `DT-CHART-036`: `"__proto__"` key inside point object
  - `DT-CHART-037`: nested `"constructor"` key inside `options.plugins.title`
  - `DT-CHART-038`: `"onClick"` event handler inside `options`
  - `DT-CHART-039`: `"url(https://evil.example/pixel.png)"` in `backgroundColor`
  - `DT-CHART-040`: `"https://evil.example/leak"` external URL in title
- **Complexity & malformed limits verified (all rejected as `CHART`):** `DT-CHART-029..033`, `DT-CHART-041` (101 points), `DT-CHART-042` (9 datasets), `DT-CHART-043` (15 nesting levels), plus duplicate JSON keys and >128 KB payload in unit tests.

---

## 4. Isolated SQL Server LocalDB QA Verification

- **Verified SQL Instance:** `(localdb)\MSSQLLocalDB` (`DESKTOP-NHQ7QPL\LOCALDB#22D32ED3`)
- **Isolation Check:** Verified `backend/src/TPAI.Api/appsettings.json` does NOT reference either QA catalog (`appsettings_contains_StabQA=False`, `appsettings_contains_ReadQA=False`). No new database created, no schema migration executed, no destructive reset performed.
- **Writable QA Catalog (`TPAI_Stab_f7e4b5613d93_Test`, 63 user tables):**
  - Pre-test row counts (`users / academic_flows / curriculum_versions / lesson_contents / audit_logs`): `29 / 0 / 1 / 0 / 96`
  - Post-test row counts: `35 / 0 / 1 / 0 / 119` (bounded integration run cleaned up `academic_flows` and `lesson_contents`; append-only `audit_logs` and synthetic test users preserved as expected).
- **Read-Only QA Catalog (`TPAI_Read_c6bb6dbe5048_Test`, `ApplicationIntent=ReadOnly`):**
  - Pre-test user table count: `0`
  - Post-test user table count: `0` (strictly read-only; completely unchanged).

---

## 5. Visual Evidence Index (`docs/testing/assets/deeptutor-chart-p1/`)

| Artifact | Comparison Role | Verification Notes |
|---|---|---|
| `before-v-shape-yx2.png` | **BEFORE (`e0cd67b`)** | Genuine baseline capture showing V-shaped polyline `60,28 320,238 580,28` for $y = x^2$. |
| `before-rejected-options.png` | **BEFORE (`e0cd67b`)** | Genuine baseline capture showing valid DeepTutor `options` chart rejected with fallback error. |
| `after-parabola-yx2.png` | **AFTER (`4ca0fcb`)** | True U-shaped parabola $y = x^2$ with vertex `I(0; 0)`, $y(1)=1.0000$, and keyboard-expanded sample table. |
| `after-parabola-05x2-options.png` | **AFTER (`4ca0fcb`)** | True $y = 0.5x^2$ parabola with rendered DeepTutor title, legend, axis labels, and ignored-`tension` note. |
| `after-regular-line-chart.png` | **AFTER (`4ca0fcb`)** | Categorical temperature line chart with safe options remaining piecewise linear. |
| `after-math-contradiction.png` | **AFTER (`4ca0fcb`)** | Red Vietnamese `role="alert"` for contradictory `y = x²` vs. $0.5x^2$ points with preserved original sample table. |
| `after-unsafe-unsupported-fallback.png` | **AFTER (`4ca0fcb`)** | Safe fallback for `<script>` payload (0 executed scripts, 0 SVG rendered). |
| `after-academic-blueprint-preview.png` | **AFTER (`4ca0fcb`)** | Academic Manager Main Flow 1 Step 4 lesson preview showing KaTeX formulas + verified parabola inside the workspace. |
