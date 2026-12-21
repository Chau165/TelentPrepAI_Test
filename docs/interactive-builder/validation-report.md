# Báo cáo Xác minh & Kiểm định Chất lượng (Validation Report)

## 1. Môi trường kiểm thử thực tế
- **Thư mục làm việc:** `P:\TelentPrepAI_Test` (giữ nguyên 1 checkout gốc, nhánh `feat/interactive-builder-left-sidebar`, gốc `main` SHA `9143c42e037b4cb3f04da6bb900438abff75d28b`).
- **Công cụ cục bộ đã quan sát:** `.NET SDK 9.0.321` (target `net8.0`), `Node.js v26.7.0`, `npm 11.17.0`.
- **Tiến trình cục bộ của người dùng được tôn trọng (không tắt):** `TPAI.Api.exe` (PID 4680, giữ khóa thư mục `bin/Debug`) và `esbuild.exe` (PID 16856, giữ khóa trong `frontend/node_modules/@esbuild`).

## 2. Kết quả chạy lệnh xác minh thực tế (Observed Outputs)

| Hạng mục | Lệnh thực thi | Kết quả | Chi tiết thực tế |
|---|---|---|---|
| Backend Restore | `dotnet restore backend/TalentPrepAI.sln` | **PASS** (Exit 0) | Tất cả dự án up-to-date |
| Backend Release Build | `dotnet build backend/TalentPrepAI.sln -c Release --no-restore` | **PASS** (Exit 0) | `0 Warning(s)`, `0 Error(s)` (19.89s) |
| Backend Test Suite | `dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity minimal` | **PASS** (Exit 0) | **208 Passed**, **0 Failed**, **7 Skipped** (Total 215, 9s) |
| Frontend `npm ci` | `Push-Location frontend; npm ci; Pop-Location` | **BLOCKED (Lock)** | `EPERM unlink` tại `frontend/node_modules/@esbuild/win32-x64/esbuild.exe` do tiến trình `esbuild.exe` (PID 16856) đang chạy; khôi phục sạch bằng `npm install --no-audit --no-fund` (Exit 0, `package.json`/`package-lock.json` giữ nguyên 0 thay đổi) |
| Frontend Unit & UI Tests | `Push-Location frontend; npm test; Pop-Location` | **PASS** (Exit 0) | **13/13 test files**, **127/127 tests passed** (57.82s) |
| Frontend Production Build | `Push-Location frontend; npm run build; Pop-Location` | **PASS** (Exit 0) | `tsc -b && vite build`, `0 warnings`, 1935 modules (8.76s); toàn bộ 8 renderer tách thành chunk nạp lười 1.45–2.65 kB gzip; `StudentPortalPages` tách riêng 2.81 kB gzip |
| SQL Server Opt-in Integration | `SqlServer*` (7 bài kiểm thử có sẵn) | **BLOCKED / SKIPPED** | Không có LocalDB QA được cấp quyền ghi tường minh trong phiên; không ghi đè bất kỳ DB sẵn có nào |
| Live DeepTutor / 9Router LLM E2E | Gọi provider thật | **BLOCKED** | Không có phiên DeepTutor/9Router QA được cấp phép ghi; chế độ mặc định khóa live LLM (`EnableLiveLlmGeneration=false`) |
| Browser E2E Video/Screenshot | Playwright / Cypress | **BLOCKED** | `frontend/package.json` chưa cài đặt Playwright/Cypress và chưa có DB QA sống cho luồng `STUDENT` |

## 3. Ma trận xác minh 8 môn học (Nguồn gốc Fixture: Synthetic Approved SQL Fixtures — KHÔNG phải Live DeepTutor Capture)

| # | Môn học | `activityType` | Validator & Schema v1 | Grading Engine (Pass/Fail) | Lazy Frontend Renderer (Keyboard/Form) | Academic Preview → Student Runtime (Mock/InMemory HTTP) | Live SQL + Live DeepTutor E2E | Trạng thái tổng hợp |
|---|---|---|---|---|---|---|---|---|
| 1 | Toán học (`MATH`) | `quadratic_explorer` | **PASS** (kiểm định đỉnh parabol, chặn `MATH_CROPPED_VERTEX`) | **PASS** | **PASS** (`QuadraticExplorerRenderer`, 2.65 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** (chưa có DB/LLM QA) | **PARTIAL** (Đạt toàn bộ unit/UI/HTTP synthetic; chặn live DB/LLM) |
| 2 | Tiếng Anh (`ENGLISH`) | `sentence_builder` | **PASS** (khóa `tokens` & `orderedTokenIds`) | **PASS** | **PASS** (`SentenceBuilderRenderer`, 1.49 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 3 | Ngữ văn (`VIETNAMESE_LITERATURE`) | `text_annotation` | **PASS** (bắt buộc `RUBRIC_GUIDED`, chặn `LITERATURE_UNSAFE_AUTO_GRADING`) | **PASS** (rubric-guided) | **PASS** (`TextAnnotationRenderer`, 1.53 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 4 | Vật lý (`PHYSICS`) | `motion_explorer` | **PASS** (đơn vị SI & $F = m \cdot a$, chặn `PHYSICS_EQUATION_MISMATCH`) | **PASS** | **PASS** (`MotionExplorerRenderer`, 2.02 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 5 | Hóa học (`CHEMISTRY`) | `equation_balancer` | **PASS** (bảo toàn nguyên tử & tối giản GCD, chặn `[6,4,2]`) | **PASS** | **PASS** (`EquationBalancerRenderer`, 1.76 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 6 | Sinh học (`BIOLOGY`) | `anatomy_labeler` | **PASS** (vùng nóng SVG nội tuyến + giấy phép tài nguyên) | **PASS** | **PASS** (`AnatomyLabelerRenderer`, 1.45 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 7 | Lịch sử (`HISTORY`) | `timeline_reconstruction` | **PASS** (bắt buộc nguồn trích dẫn cho mọi sự kiện, chặn `HISTORY_MISSING_CITATION`) | **PASS** | **PASS** (`TimelineReconstructionRenderer`, 1.70 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |
| 8 | Địa lý (`GEOGRAPHY`) | `map_region_explorer` | **PASS** (kiểm định bản đồ/giấy phép, chặn `UNLICENSED_ASSET`) | **PASS** | **PASS** (`MapRegionExplorerRenderer`, 2.15 kB gzip) | **PASS** (synthetic fixture) | **BLOCKED** | **PARTIAL** |

> **Ghi chú trung thực:** Cả 8 môn đều **PASS 100%** ở tầng hợp đồng, validator ngữ nghĩa, chấm điểm phía máy chủ, renderer React tương tác bằng bàn phím, và HTTP API Academic/Student dùng bộ fixture chuẩn (`docs/testing/fixtures/interactive-builder/eight-subjects-fixtures.json`). Trạng thái tổng thể được xếp **`PARTIAL`** thay vì tuyên bố production E2E vì live SQL Server Migration 006 và live DeepTutor/9Router chưa được chạy trên môi trường QA thật.

## 4. Xác minh Bảo mật, RBAC & Vòng đời Job
- **Tước đáp án ẩn (`StripHiddenAnswers`):** `GET /api/student/activities/{id}` không bao giờ lộ `answerKey`, `acceptedSentences`, `expectedAnnotations`, `orderedTokenIds`, `orderedEventIds`, `mapping`.
- **Chống payload độc hại:** Chặn `<script>`, `javascript:`, `eval(`, `__proto__`, `constructor`, `onClick`, URL ngoài trái phép, tài nguyên `COPYRIGHTED_UNLICENSED` (`422 SPEC_VALIDATION_BLOCKED`).
- **Cách ly RBAC & Scope:**
  - `STUDENT` gọi `/api/academic/interactive/*` → `403`.
  - `ACADEMIC_MANAGER` không có vai trò `STUDENT` gọi `/api/student/*` → `403`.
  - Học sinh mở hoạt động chưa `PUBLISHED` hoặc đã `STALE` → `404`.
  - Học sinh thuộc Track B mở hoạt động Track A → `403 FORBIDDEN_SCOPE`.
  - Học sinh B đọc `attemptId` của Học sinh A → `404`.
- **Dry-Run & Anti-Replay & Rate Limit:**
  - `POST /api/academic/interactive/activities/{id}/preview-grade` trả `dryRun: true` và ghi **0** bản ghi vào DB học sinh.
  - `POST /api/student/activities/{id}/attempts` bắt buộc `IdempotencyKey`; gửi lặp trả lại đúng `attemptId` cũ (`idempotentReplay: true`) và chỉ ghi **1** `EvidenceRecord`.
  - `InteractiveRateLimiter` giới hạn tốc độ theo cặp `(studentId, activityId)` (`RateLimiter_EnforcesPerStudentActivityCeiling` PASS).

## 5. Đo lường UX Trước / Sau & Xác nhận Left Sidebar
| Chỉ số UX | Trước thiết kế lại | Sau thiết kế lại (`feat/interactive-builder-left-sidebar`) |
|---|---|---|
| Số mục cấp 1 trên Left Sidebar học thuật | 11 mục trải phẳng (gồm Tổng quan, Học liệu & Quy chế, AI Studio, Chương trình, Câu hỏi, Kiểm duyệt, Trường học, Quy chế, Tổ hợp, Chương trình thi, Khung năng lực) | **4 mục chính** (`Biên soạn học liệu`, `Hoạt động tương tác`, `Kiểm duyệt`, `Tích hợp dịch vụ`) + **1 nhóm `Quản trị nâng cao` thu gọn mặc định** |
| Vị trí thanh điều hướng chính | Thanh bên trái (`<aside>`) | **Giữ nguyên thanh bên trái (`<aside>`)**; thanh `<header>` trên cùng **0** liên kết điều hướng ngang chính (chỉ chứa breadcrumb, nút thu gọn/mobile drawer, trạng thái dịch vụ, nút mở nhanh Cổng học sinh và hồ sơ/đăng xuất) |
| Số bước từ phê duyệt bài học → duyệt hoạt động tương tác | Không có / rời rạc qua AI Studio cũ | **2 cú nhấp** (`Hoạt động tương tác` → chọn hoạt động → `Chấm thử (Dry-Run)` / `Phê duyệt`) |
| Đường dẫn cũ `/academic/ai-studio` | Gây trùng lặp với Main Flow 1 | Chuyển hướng an toàn về `/academic` (vẫn bảo toàn `/academic/ai-studio/jobs/:id` để xem lịch sử) |
| Student Portal | Chưa có | Left Sidebar riêng với **3 mục** (`Bài học`, `Hoạt động`, `Tiến độ`), không dùng chung shell quản trị |
| Khả năng tiếp cận (WCAG 2.2 AA mục tiêu) | Hạn chế ở các thẻ tương tác | Điều khiển đầy đủ bằng bàn phím/nút/form (không bắt buộc kéo-thả chuột), `aria-label`, `aria-expanded`, `aria-live="polite"`, không ép buộc hiệu ứng chuyển động |
