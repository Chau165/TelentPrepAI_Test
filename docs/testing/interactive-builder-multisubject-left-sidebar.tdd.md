# TDD Evidence Report — Multi-Subject AI Interactive Builder & Left-Sidebar UX Redesign

## 1. Source Specification
- Yêu cầu triển khai: `TalentPrep_Interactive_Builder_Multisubject_LeftSidebar_Antigravity.md` (áp dụng quy trình `/tdd-workflow`, bảo toàn nhánh tính năng tại `P:\TelentPrepAI_Test`).
- Baseline trước triển khai: `main` SHA `9143c42e037b4cb3f04da6bb900438abff75d28b`.

## 2. User Journeys Verified
1. **Academic Approval → Durable Outbox → DRAFT Interactive Activity:** Khi Quản lý học thuật phê duyệt bài học trong Main Flow 1 (`BlueprintApply.Commit`), hệ thống chụp bản `CanonicalLessonSnapshot` bất biến từ SQL đã commit và xếp hàng tác vụ `InteractiveGenerationJob` (có `deduplication_key` chống trùng, không bao giờ rollback phê duyệt nếu Interactive Builder lỗi).
2. **Multi-Subject Safe Generation & Validation (8 môn học):** Hệ thống lập kế hoạch và kiểm định nghiêm ngặt `ActivitySpec v1.0` cho Toán, Tiếng Anh, Ngữ văn, Vật lý, Hóa học, Sinh học, Lịch sử, Địa lý; chặn tuyệt đối payload XSS, prototype pollution, khóa thực thi, asset không bản quyền, parabol bị cắt đỉnh, phương trình hóa học mất cân bằng/chưa tối giản, chấm luận Ngữ văn đơn lẻ bằng AI, sự kiện Lịch sử thiếu nguồn.
3. **Academic Preview, Review & Publication Gates:** Quản lý học thuật xem trước và chấm thử ở chế độ Dry-Run (không tạo dữ liệu học sinh), xác nhận ánh xạ kỹ năng khi DeepTutor fallback mục tiêu, phê duyệt độc lập và chỉ xuất bản được khi chương trình/bài học/trích dẫn nguồn đều đạt chuẩn.
4. **Student Interactive Learning Runtime:** Học sinh đăng nhập bằng vai trò `STUDENT`, thao tác thanh bên trái riêng (`Bài học`, `Hoạt động`, `Tiến độ`), nhận `publicSpec` đã tước sạch đáp án ẩn, tương tác thật ở cả 8 môn học, nộp bài với `IdempotencyKey` chống replay và ghi nhận vào `LearningSession`, `EvidenceRecord`, `MasteryRecord`.
5. **Left-Sidebar UX Redesign & Evidence-Driven API Retirement:** Thanh bên trái học thuật gọn còn 4 mục chính + nhóm `Quản trị nâng cao` thu gọn (tuyệt đối không dùng thanh điều hướng ngang trên `<header>`), `/academic/ai-studio` chuyển hướng an toàn về `/academic` (giữ lịch sử `/academic/ai-studio/jobs/:id`), và 2 endpoint legacy dư thừa (`POST /curricula/{id}/generate-draft`, `POST /questions/generate-drafts`) trả `410 Gone`.

## 3. RED → GREEN → REFACTOR Checkpoint Matrix

| Giai đoạn | Checkpoint RED | Checkpoint GREEN / REFACTOR | Lệnh xác minh | Kết quả thực tế |
|---|---|---|---|---|
| Phase 1 (Backend Core) | `c26e5b7` — compile-time RED (thiếu namespace `Interactive` & contract) | `0ffbee2` — CanonicalLesson, 8-subject ActivitySpec validator, outbox, migration 006 | `dotnet test backend/TalentPrepAI.sln -c Release` | RED: compile error CS0234/CS0246 → GREEN: **196 passed, 0 failed, 7 SQL-skipped** |
| Phase 2/3 (Backend Grading & APIs) | `4408647` — compile-time RED (thiếu `InteractiveGradingEngine`, gates & endpoints) | `13528fd` — GradingEngine 8 môn, RBAC Academic/Student, dry-run, idempotency, evidence | `dotnet test backend/TalentPrepAI.sln -c Release` | RED: compile error CS0246 → GREEN: **206 passed, 0 failed, 7 SQL-skipped** |
| Phase 2 (Frontend 8 Renderers) | `6094907` — import RED (thiếu `ActivityRendererRegistry`) | `9e0a38e` — Lazy-loaded registry + 8 renderer tương tác 8 môn | `npx vitest run src/components/interactive/ActivityRendererRegistry.test.tsx` | RED: 1 failed suite → GREEN: **9 passed, 0 failed** |
| Phase 2b/3 (Frontend Academic & Student) | `1c844b4` — runtime RED (thiếu `/academic/interactive` và `/student`) | `1608139` — Academic Interactive Builder UI + Student Portal với Left Sidebar | `npx vitest run src/features/interactive/InteractiveWorkflows.test.tsx` | RED: 2 failed tests → GREEN: **2 passed, 0 failed** |
| Phase 4 (Left Sidebar + Legacy API 410) | `50d6f62` — runtime RED (sidebar cũ 11 mục; legacy API trả 401 thay vì 410) | `9cfe571` — Left Sidebar 4 mục + nhóm nâng cao thu gọn + 2 API cũ `410 Gone` | `dotnet test -c Release` & `npm test && npm run build` | RED: 2 UI fail + 1 API fail → GREEN: **207 backend passed + 127 frontend passed + Vite production build** |
| Phase 5 (Refactor & Final QA) | Cảnh báo Vite mixed static/dynamic import cho `StudentPortalPages.tsx` + thiếu test trực tiếp cho `InteractiveRateLimiter` | `9ae3d52` — Tách `StudentAuth.tsx` + thêm `RateLimiter_EnforcesPerStudentActivityCeiling` | `dotnet restore/build/test -c Release` & `npm test && npm run build` | **208 backend passed (0 warnings, 7 SQL-skipped) + 127 frontend passed (13/13 files) + Vite build 0 cảnh báo** |

## 4. Test Specification (Human-Readable Guarantees)

| # | Đảm bảo kiểm chứng | File kiểm thử | Loại | Kết quả |
|---|---|---|---|---|
| 1 | `CanonicalLessonAdapter` giữ nguyên SQL IDs, SHA-256 hash, provenance và gắn cờ `OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION` | `backend/src/TPAI.Tests/InteractiveBuilderPhase1Tests.cs` | Unit | PASS |
| 2 | `ActivitySpecValidator` kiểm định 8 môn và chặn XSS, `__proto__`, `onClick`, unlicensed assets, cropped vertex, unbalanced chemistry, single-LLM essay, uncited history | `backend/src/TPAI.Tests/InteractiveBuilderPhase1Tests.cs` | Unit | PASS |
| 3 | `InteractiveOutboxService` chống trùng bằng deduplication key, retry có giới hạn, báo `BLOCKED` trung thực khi tắt fallback, không auto-publish và gắn cờ `STALE` khi nguồn đổi | `backend/src/TPAI.Tests/InteractiveBuilderPhase1Tests.cs` | Unit | PASS |
| 4 | `InteractiveDbContext` ánh xạ đầy đủ 6 bảng Migration 006 không làm ảnh hưởng 60 bảng lõi | `backend/src/TPAI.Tests/InteractiveBuilderPhase1Tests.cs` + `SqlServerModelInventoryTests.cs` | Unit | PASS |
| 5 | `InteractiveGradingEngine` chấm chính xác pass/fail cho cả 8 môn, bắt lỗi hệ số hóa học chưa tối giản `[6,4,2]` và giữ `RUBRIC_GUIDED` cho Ngữ văn | `backend/src/TPAI.Tests/InteractiveGradingAndEndpointsTests.cs` | Unit | PASS |
| 6 | HTTP Integration kiểm chứng RBAC Student/Academic (403), cross-track (403), cross-student attempt (404), ẩn bản DRAFT/STALE (404), tước `answerKey`, dry-run preview không ghi DB, idempotency anti-replay, rate limit và ghi `LearningSession`/`EvidenceRecord`/`MasteryRecord` | `backend/src/TPAI.Tests/InteractiveGradingAndEndpointsTests.cs` | Integration | PASS |
| 7 | Hai endpoint AI cũ (`POST /curricula/{id}/generate-draft`, `POST /questions/generate-drafts`) trả `410 Gone` kèm `ENDPOINT_RETIRED` và `migrationTarget` | `backend/src/TPAI.Tests/LegacyApiRetirementTests.cs` | Integration | PASS |
| 8 | Cả 8 renderer tĩnh lazy-loaded (Toán, Anh, Văn, Lý, Hóa, Sinh, Sử, Địa) tương tác thật bằng bàn phím/form và từ chối `activityType` không xác định | `frontend/src/components/interactive/ActivityRendererRegistry.test.tsx` | Component | PASS |
| 9 | Giao diện Academic Interactive Builder chạy Dry-Run Preview, yêu cầu xác nhận kỹ năng trước khi duyệt; Cổng Học sinh hiển thị Left Sidebar riêng, nộp bài và xem Tiến độ | `frontend/src/features/interactive/InteractiveWorkflows.test.tsx` | Integration UI | PASS |
| 10 | Left Sidebar mới giữ `<aside>` 4 mục + nhóm `Quản trị nâng cao` thu gọn, `<header>` không có menu ngang chính, `/academic/ai-studio` redirect an toàn về `/academic` | `frontend/src/app/WorkspaceShell.test.tsx` | Integration UI | PASS |

## 5. Known Gaps / Honest Blocked Scope
- 7 bài kiểm thử `SqlServerCrud` / `SqlServerReadOnly` giữ trạng thái `SKIPPED` vì không có LocalDB QA được ủy quyền ghi tường minh trong phiên này (tuân thủ chính sách bảo vệ CSDL).
- Chưa chạy live DeepTutor/9Router LLM E2E do không có phiên dịch vụ QA writable được cấp phép riêng.
- Chưa có video/ảnh chụp trình duyệt Playwright vì repo chưa cấu hình Playwright/Cypress và chưa có môi trường DB QA sống cho luồng `STUDENT`.
