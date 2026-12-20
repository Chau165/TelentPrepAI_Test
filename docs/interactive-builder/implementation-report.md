# Báo cáo Triển khai — Multi-Subject AI Interactive Builder & Left-Sidebar UX Redesign

## 1. Tổng quan điều hành
Đợt triển khai trên nhánh `feat/interactive-builder-left-sidebar` (tách từ `main` SHA `9143c42e037b4cb3f04da6bb900438abff75d28b`) hoàn thiện trọn vẹn kiến trúc **AI Interactive Builder đa môn học (8 môn)**, **Student Interactive Learning Runtime**, **thiết kế lại thanh điều hướng bên trái (Left Sidebar)** và **ngừng hoạt động có chứng cứ đối với các API sinh AI cũ**, tuân thủ quy trình `/tdd-workflow` (RED → GREEN → REFACTOR).

## 2. Chuỗi Commit triển khai (theo đúng 5 Phase)
1. `c26e5b7` — Phase 1 RED: Bộ kiểm thử `CanonicalLessonSnapshot`, `ActivitySpec v1`, kiểm định 8 môn và outbox.
2. `0ffbee2` — Phase 1 GREEN: Hợp đồng `CanonicalLesson`, `ActivityPlanner`, `ChemistryFormulaParser`, `ActivitySpecValidator`, `DeterministicActivityTemplateGenerator`, `InteractiveDbContext` (6 bảng), `InteractiveOutboxService`, Migration SQL Server `006_interactive_activities.sql`, hook kích hoạt không rollback tại `BlueprintApply.cs` và stale hook tại `BlueprintFlow.cs`.
3. `4408647` — Phase 2/3 RED: Bộ kiểm thử `InteractiveGradingEngine`, cổng xuất bản 5 điều kiện, Dry-Run Preview, cách ly RBAC Student/Academic và `LearningSession`/`EvidenceRecord`/`MasteryRecord`.
4. `13528fd` — Phase 2/3 GREEN: `InteractiveGradingEngine` (8 môn), `InteractiveRuntimePorts` (SQL + InMemory), `AcademicInteractiveEndpoints`, `StudentInteractiveEndpoints`, `IsStudent` trong `AcademicAuthService` (dùng đúng vai trò `STUDENT` có sẵn), stale hook khi sửa bài học tại `AcademicCurriculumEndpoints.cs`.
5. `6094907` — Phase 2 FE RED: Kiểm thử 8 renderer tương tác tĩnh và chặn payload lạ.
6. `9e0a38e` — Phase 2 FE GREEN: `ActivityRendererRegistry.tsx` nạp lười (`React.lazy`) cùng 8 renderer: Toán, Tiếng Anh, Ngữ văn, Vật lý, Hóa học, Sinh học, Lịch sử, Địa lý.
7. `1c844b4` — Phase 2b/3 FE RED: Kiểm thử luồng Academic Interactive Builder và Student Portal.
8. `1608139` — Phase 2b/3 FE GREEN: `AcademicInteractivePage.tsx` (lọc 8 môn, Dry-Run Preview, sửa nháp, diff phiên bản, xác nhận kỹ năng, Outbox Jobs) và `StudentShell.tsx` + `StudentPortalPages.tsx` (Left Sidebar riêng `Bài học`, `Hoạt động`, `Tiến độ`).
9. `50d6f62` — Phase 4 RED: Kiểm thử Left Sidebar 4 mục chính + nhóm `Quản trị nâng cao` thu gọn, cấm menu ngang trên `<header>`, redirect `/academic/ai-studio`, và `410 Gone` cho 2 endpoint sinh AI cũ.
10. `9cfe571` — Phase 4 GREEN: Thiết kế lại `WorkspaceShell.tsx`, gộp hàng đợi kiểm duyệt ở `ReviewPage.tsx`, làm mới `OverviewPage.tsx`, redirect an toàn ở `App.tsx`, ngừng 2 API cũ bằng `410 Gone` và gắn header `Deprecation: true` cho `/api/academic/sources`.
11. `9ae3d52` — Phase 5 REFACTOR: Tách `StudentAuth.tsx` khỏi `StudentPortalPages.tsx` để loại bỏ hoàn toàn cảnh báo chunk của Vite (0 cảnh báo build) và bổ sung kiểm thử giới hạn tốc độ `InteractiveRateLimiter`.

## 3. Danh sách tệp thay đổi chính
### Backend (`backend/`)
- **Migration mới (cộng thêm, idempotent):**
  - `backend/migrations/sqlserver/006_interactive_activities.sql`
  - `backend/src/TPAI.Api/Migrations/DatabaseMigrator.cs` (đăng ký migration `006_interactive_activities.sql`)
- **Module Interactive Builder (`backend/src/TPAI.Module.ExamReadiness/Interactive/`):**
  - `InteractiveContracts.cs` — `CanonicalLessonSnapshot`, `CanonicalLessonAdapter`, `InteractiveActivitySpec` v1.0, `ActivityTypeCatalog`, `InteractiveBuilderOptions`.
  - `ActivityPlanner.cs` — Bộ lập kế hoạch đa môn dựa trên taxonomy/mã môn, trả `UNSUPPORTED` khi nội dung không đủ điều kiện.
  - `ChemistryFormulaParser.cs` — Bộ phân tích công thức hóa học xác định (hỗ trợ ngoặc đơn, bảo toàn nguyên tử, tỉ lệ tối giản GCD).
  - `ActivitySpecValidator.cs` — Kiểm định chặt chẽ schema, chống XSS/prototype pollution/callback, bản quyền tài nguyên, 8 bộ kiểm định ngữ nghĩa chuyên môn và `StripHiddenAnswers`.
  - `DeterministicActivityTemplateGenerator.cs` — Sinh mẫu xác định an toàn cho cả 8 môn (luôn gắn `DRAFT`, `REQUIRES_MANUAL_REVIEW`, `usedFallbackTemplate=true`).
  - `InteractiveOutboxService.cs` — Outbox bền vững, khóa chống trùng `deduplication_key`, giới hạn đồng thời, thử lại giới hạn, trần chi phí/token, tích hợp `NineRouterInteractiveSpecProvider` (mặc định opt-in tắt), `InteractiveBuilderBackgroundService`.
  - `InteractiveGradingEngine.cs` — Chấm điểm phía máy chủ cho 8 môn (chặn hóa học chưa tối giản `[6,4,2]`, bắt buộc `RUBRIC_GUIDED` cho Ngữ văn).
  - `InteractiveRuntimePorts.cs` — Cổng xuất bản 5 điều kiện (`ISourcePublicationGate`), ghi bằng chứng học tập (`ILearningEvidenceRecorder`), `IInteractivePrincipalResolver`, `InteractiveRateLimiter`.
  - `AcademicInteractiveEndpoints.cs` & `StudentInteractiveEndpoints.cs` — API cho Quản lý học thuật (`/api/academic/interactive/*`) và Học sinh (`/api/student/*`).
  - `Infrastructure/InteractiveEntities.cs` & `Infrastructure/InteractiveDbContext.cs` — Ánh xạ EF Core tách riêng cho 6 bảng Migration 006 (không làm thay đổi 60 bảng của 4 DbContext lõi).
- **Tích hợp vào luồng hiện hữu:**
  - `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs` — Hook sau commit phê duyệt bài học (try/catch không bao giờ rollback phê duyệt).
  - `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs` & `AcademicCurriculumEndpoints.cs` — Đánh dấu `STALE` khi trích dẫn/nội dung bài học thay đổi; trả `410 Gone` cho 2 endpoint sinh AI cũ; gắn header `Deprecation: true` cho `/api/academic/sources`.
  - `backend/src/TPAI.Module.ExamReadiness/ExamReadinessModule.cs`, `backend/src/TPAI.Api/Program.cs`, `backend/src/TPAI.Module.PlatformWorkspaces/Features/AcademicAuthService.cs`.
- **Kiểm thử Backend:**
  - `backend/src/TPAI.Tests/InteractiveBuilderPhase1Tests.cs`
  - `backend/src/TPAI.Tests/InteractiveGradingAndEndpointsTests.cs`
  - `backend/src/TPAI.Tests/LegacyApiRetirementTests.cs`
  - `backend/src/TPAI.Tests/BlueprintCitationSyncTests.cs` (cập nhật 2 khẳng định cho `410 Gone`).

### Frontend (`frontend/`)
- **Left Sidebar & Routing:**
  - `frontend/src/app/WorkspaceShell.tsx` & `WorkspaceShell.test.tsx`
  - `frontend/src/App.tsx`, `frontend/src/features/review/ReviewPage.tsx`, `frontend/src/features/overview/OverviewPage.tsx`
- **8 Renderer & Thư viện Interactive:**
  - `frontend/src/lib/interactiveTypes.ts`, `frontend/src/lib/interactiveApi.ts`
  - `frontend/src/components/interactive/ActivityRendererRegistry.tsx` & `ActivityRendererRegistry.test.tsx`
  - `frontend/src/components/interactive/renderers/` (8 tệp: `QuadraticExplorerRenderer`, `SentenceBuilderRenderer`, `TextAnnotationRenderer`, `MotionExplorerRenderer`, `EquationBalancerRenderer`, `AnatomyLabelerRenderer`, `TimelineReconstructionRenderer`, `MapRegionExplorerRenderer`)
- **Cổng Học thuật & Cổng Học sinh:**
  - `frontend/src/features/interactive/AcademicInteractivePage.tsx` & `InteractiveWorkflows.test.tsx`
  - `frontend/src/features/student/StudentAuth.tsx`, `StudentShell.tsx`, `StudentPortalPages.tsx`

### Tài liệu & Bộ dữ liệu kiểm thử (`docs/`)
- `docs/interactive-builder/`: `architecture.md`, `canonical-lesson-contract.md`, `activity-spec-v1.schema.json`, `activity-types-matrix.md`, `jobs-lifecycle-and-security.md`, `ui-ux-left-sidebar-design.md`, `legacy-api-consumer-audit.md`, `implementation-report.md`, `validation-report.md`, `independent-review-packet.md`, `evidence.json`.
- `docs/testing/fixtures/interactive-builder/`: `eight-subjects-fixtures.json`, `validator-negative-fixtures.json`.
- `docs/testing/interactive-builder-multisubject-left-sidebar.tdd.md`.
- Cập nhật ghi chú lịch sử ở `docs/architecture/main-flow-1-academic-manager.md` và `docs/design/mainflow1-academic-ux-audit.md`.

## 4. Tóm tắt Schema mới (Migration `006_interactive_activities.sql`)
Migration 006 hoàn toàn **cộng thêm (additive)**, kiểm tra tiền điều kiện các bảng nền tảng trước khi chạy trong một transaction, **không sửa hay xóa bất kỳ bảng nào trong 60 bảng lõi** và **không tự động chạy khi ứng dụng khởi động**:
1. `dbo.canonical_lesson_snapshots` — Bản chụp bất biến của bài học đã phê duyệt (FK tới `academic_flows`, `users`, `schools`, `exam_tracks`, `curriculum_versions`, `curriculum_units`, `lesson_contents`, `subjects`; chỉ mục duy nhất `(flow_id, lesson_content_id, lesson_content_hash)`).
2. `dbo.interactive_activities` — Thực thể hoạt động tương tác, vòng đời `DRAFT → IN_REVIEW → APPROVED → PUBLISHED / UNPUBLISHED / STALE / BLOCKED / REJECTED`, cờ `is_stale`, phạm vi `school_id`/`exam_track_id`.
3. `dbo.interactive_generation_jobs` — Hàng đợi outbox bền vững với chỉ mục duy nhất `UQ_interactive_jobs_dedup_key(deduplication_key)`, `lease_owner`, `lease_expires_at`, theo dõi token và chi phí ước tính.
4. `dbo.interactive_activity_versions` — Lịch sử phiên bản bất biến chứa `spec_json`, `public_spec_json` (đã tước đáp án) và `validation_report_json`.
5. `dbo.interactive_activity_reviews` — Nhật ký kiểm toán phê duyệt/từ chối/xuất bản/gỡ xuất bản/đánh dấu stale.
6. `dbo.interactive_activity_attempts` — Lượt làm bài của học sinh gắn với `IdempotencyKey` chống replay và liên kết tới `LearningSession` / `EvidenceRecord`.

## 5. Điểm hạn chế và tồn đọng trung thực
1. **Chưa chạy migration 006 trên SQL Server thật:** Do không có cơ sở dữ liệu LocalDB QA được cấp quyền ghi riêng trong phiên này và chính sách an toàn cấm ghi vào các DB hiện hữu.
2. **Chưa kích hoạt gọi LLM / DeepTutor / 9Router trực tiếp:** Mặc định `EnableLiveLlmGeneration=false`; luồng sinh trực tiếp cần môi trường QA DeepTutor/9Router được ủy quyền riêng.
3. **Chưa chạy trình duyệt E2E (Playwright) ghi hình/chụp màn hình trực tiếp:** Repo hiện chưa cấu hình Playwright/Cypress và chưa có DB QA sống cho vai trò `STUDENT`.
4. **Cần kiểm tra vai trò `STUDENT` và dữ liệu học sinh thử nghiệm trên môi trường staging SQL** trước khi mở QA E2E diện rộng.
