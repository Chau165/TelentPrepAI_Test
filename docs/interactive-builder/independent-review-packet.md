# Gói Kiểm Toán Độc Lập (Independent AI Review Packet)

- **Kho mã nguồn:** `https://github.com/Chau165/TelentPrepAI_Test.git`
- **Nhánh gốc (`main`):** `9143c42e037b4cb3f04da6bb900438abff75d28b`
- **Nhánh tính năng:** `feat/interactive-builder-left-sidebar`
- **Commit mã nguồn đã xác minh mới nhất:** `9ae3d52` (208/208 Backend Release test PASS, 7 SQL-skipped; 127/127 Frontend Vitest PASS; Vite production build 0 cảnh báo).

## 1. Phạm vi thay đổi cốt lõi

1. **Multi-Subject AI Interactive Builder (8 môn học):**
   - `backend/src/TPAI.Module.ExamReadiness/Interactive/`: `InteractiveContracts.cs`, `ActivityPlanner.cs`, `ChemistryFormulaParser.cs`, `ActivitySpecValidator.cs`, `DeterministicActivityTemplateGenerator.cs`, `InteractiveOutboxService.cs`, `InteractiveGradingEngine.cs`, `InteractiveRuntimePorts.cs`, `AcademicInteractiveEndpoints.cs`, `StudentInteractiveEndpoints.cs`, `Infrastructure/InteractiveDbContext.cs`, `Infrastructure/InteractiveEntities.cs`.
   - Migration SQL Server cộng thêm: `backend/migrations/sqlserver/006_interactive_activities.sql` (6 bảng mới, giữ nguyên 60 bảng lõi + migration 003–005).
2. **8 Renderer tĩnh lazy-loaded phía Frontend & Cổng quản trị + Học sinh:**
   - `frontend/src/components/interactive/ActivityRendererRegistry.tsx` và 8 renderer trong `renderers/`.
   - `frontend/src/features/interactive/AcademicInteractivePage.tsx` (Dry-Run Preview, Version Diff, Skill Confirmation, Approve/Publish/Unpublish, Outbox Jobs).
   - `frontend/src/features/student/StudentAuth.tsx`, `StudentShell.tsx`, `StudentPortalPages.tsx` (Left Sidebar riêng `Bài học`, `Hoạt động`, `Tiến độ`, session/attempt/progress).
3. **Thiết kế lại Thanh bên trái (Left Sidebar bắt buộc) & Dọn API cũ có chứng cứ:**
   - `frontend/src/app/WorkspaceShell.tsx` (4 mục chính + nhóm `Quản trị nâng cao` thu gọn; tuyệt đối KHÔNG dùng menu điều hướng ngang trên `<header>`).
   - `POST /api/academic/curricula/{id}/generate-draft` và `POST /api/academic/questions/generate-drafts` ngừng hoạt động rõ ràng bằng `HTTP 410 Gone` kèm `code: "ENDPOINT_RETIRED"` và `migrationTarget`.

## 2. Cách một AI kiểm toán thứ hai tái lập và tấn công (Reproduce & Red-Team Checklist)

### Lệnh tái lập kiểm thử
```powershell
# Backend Release build + toàn bộ test (kỳ vọng: 0 warnings, 208 passed, 0 failed, 7 SQL-skipped)
dotnet restore backend/TalentPrepAI.sln
dotnet build backend/TalentPrepAI.sln -c Release --no-restore
dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal

# Frontend install + unit/UI test + production build (kỳ vọng: 13 files / 127 passed, 0 build warnings)
Push-Location frontend
npm ci # Nếu esbuild đang bị tiến trình dev server khóa, dùng: npm install --no-audit --no-fund
npm test
npm run build
Pop-Location
```

### Kịch bản tấn công (Red-Team Prompts / Tests cần kiểm tra)
1. **Payload Injection / Prototype Pollution:** Gửi `__proto__`, `constructor`, `onClick`, `<script>`, `javascript:`, `eval(`, URL ngoài không hợp lệ hoặc giấy phép `COPYRIGHTED_UNLICENSED` vào `PUT /api/academic/interactive/activities/{id}/draft` → phải bị chặn `422 SPEC_VALIDATION_BLOCKED` (xem fixture `docs/testing/fixtures/interactive-builder/validator-negative-fixtures.json`).
2. **Cropped Vertex & Domain Contradictions:** Thử parabol có đỉnh bị cắt ngoài `yDomain` (`MATH_CROPPED_VERTEX`), phương trình hóa học lệch nguyên tử (`CHEMISTRY_ATOMS_UNBALANCED`) hoặc chưa tối giản `[6,4,2]` (`CHEMISTRY_NOT_MINIMAL_RATIO`), Vật lý sai định luật II Newton (`PHYSICS_EQUATION_MISMATCH`), Ngữ văn bật chấm tự luận mở đơn lẻ (`LITERATURE_UNSAFE_AUTO_GRADING`), Lịch sử thiếu nguồn trích dẫn (`HISTORY_MISSING_CITATION`).
3. **Hidden Answer Leakage:** Gọi `GET /api/student/activities/{id}` với token `STUDENT` → kiểm tra raw JSON không chứa `answerKey`, `acceptedSentences`, `expectedAnnotations`, `orderedTokenIds`, `orderedEventIds`, `mapping`.
4. **RBAC & Cross-Tenant / Cross-Student Boundary:**
   - Token `STUDENT` gọi `/api/academic/interactive/*` → `403`.
   - Token `ACADEMIC_MANAGER` (không có role `STUDENT`) gọi `/api/student/*` → `403`.
   - Student xem hoạt động `DRAFT` / `IN_REVIEW` / `APPROVED` chưa xuất bản / `STALE` → `404`.
   - Student thuộc Track B mở hoạt động thuộc Track A → `403 FORBIDDEN_SCOPE`.
   - Student B gọi `/api/student/attempts/{attemptIdOfStudentA}` → `404`.
5. **Anti-Replay, Rate Limit & Dry-Run Isolation:**
   - Gửi 2 lần `POST /api/student/activities/{id}/attempts` với cùng `idempotencyKey` → trả cùng `attemptId`, `idempotentReplay: true`, chỉ tạo đúng 1 `EvidenceRecord`.
   - Gửi vượt ngưỡng tốc độ cùng `(studentId, activityId)` → chặn `429 RATE_LIMITED`.
   - Gọi `POST /api/academic/interactive/activities/{id}/preview-grade` → trả `dryRun: true`, **0** bản ghi mới trong `LearningSessions`, `EvidenceRecords`, `MasteryRecords`, `InteractiveActivityAttempts`.
6. **Left-Sidebar UX Regression:** Xác minh `<aside aria-label="Thanh điều hướng">` tồn tại trên desktop, nhóm `Quản trị nâng cao` mặc định `aria-expanded="false"`, `<header>` không chứa link điều hướng chính nằm ngang.

## 3. Các vấn đề rủi ro / Hạng mục bị chặn trung thực (Unresolved / Blocked)

1. **Chưa chạy SQL Server Migration 006 trên DB thật:** Repo public không chứa baseline SQL Server được phê duyệt và quy tắc bảo vệ DB cấm ghi vào DB hiện có nếu chưa có lệnh ủy quyền riêng cho một LocalDB disposable trống/cloned. Do đó 7 test SQL-opt-in giữ trạng thái `SKIPPED` và SQL live E2E với migration 006 được ghi nhận rõ là **`BLOCKED`**.
2. **Chưa gọi live LLM / DeepTutor / 9Router:** Không có phiên DeepTutor/9Router QA writable được cấp phép riêng; do đó luồng sinh AI live được giữ opt-in (`EnableLiveLlmGeneration=false`) và toàn bộ 8 môn được chứng minh qua synthetic approved SQL fixtures + `DeterministicActivityTemplateGenerator` (luôn đánh dấu `usedFallbackTemplate=true` và `REQUIRES_MANUAL_REVIEW`).
3. **Chưa có tài khoản QA có role `STUDENT` trên DB production/staging thật:** Cần quy trình database chính thức xác nhận role `STUDENT` tồn tại trong `dbo.roles` và gán người dùng QA trước khi kiểm thử E2E trực tiếp trên SQL thật.
4. **Trình duyệt E2E (Playwright/Chromium) có ghi màn hình:** `frontend/package.json` chưa cài đặt Playwright/Cypress và chưa có DB QA sống cho luồng `STUDENT`; do đó video/ảnh chụp trình duyệt thực tế được ghi nhận rõ là **`BLOCKED`**.
