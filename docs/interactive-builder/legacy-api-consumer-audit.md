# Kiểm toán toàn bộ API Academic & Quyết định lưu giữ / ngừng hoạt động (Evidence-Driven API Retirement)

Tài liệu này liệt kê **tất cả** route dưới `/api/academic/*`, `/health`, `/ready`, cùng các route mới `/api/academic/interactive/*` và `/api/student/*`, đối chiếu trực tiếp với mã nguồn Frontend, test và dữ liệu SQL trước khi quyết định `KEEP`, `DEPRECATE`, `REMOVE (410 Gone)`, hoặc `REDIRECT/MIGRATE`.

## 1. Bảng kiểm toán đầy đủ từng endpoint

| Route | Phương thức | Caller Frontend hiện hành | Test / Job / Dữ liệu SQL phụ thuộc | Quyết định | Lý do chứng cứ & tác động tương thích |
|---|---|---|---|---|---|
| `/health`, `/ready` | `GET` | `IntegrationsPage`, ops healthcheck | SQL readiness check | **KEEP** | Giám sát hạ tầng cốt lõi |
| `/api/academic/auth/login`, `/api/academic/me` | `POST`, `GET` | `App.tsx`, `academicApi.ts` | `users`, `user_roles`, `roles`, `audit_logs` | **KEEP** | Xác thực & RBAC Quản lý học thuật |
| `/api/academic/flow/wards`, `/schools`, `/places` | `GET` | `Setup.tsx`, `BlueprintPage.tsx` | `SchoolDirectory` embedded data | **KEEP** | Bước 1 quy trình 5 bước Main Flow 1 |
| `/api/academic/flow/`, `/api/academic/flow/{id}` | `GET`, `POST` | `BlueprintPage.tsx` | `academic_flows`, `schools`, `exam_tracks`, `admission_rule_sets` | **KEEP** | Tạo và đọc hồ sơ biên soạn |
| `/api/academic/flow/{id}/sources`, `/sources/{sourceId}` | `GET`, `DELETE` | `BlueprintPage.tsx` | `SourceStagingService`, `learning_materials` | **KEEP** | Bước 2 quản lý tài liệu trong hồ sơ |
| `/api/academic/flow/{id}/revisions` | `POST` | `BlueprintPage.tsx` | `BlueprintBook.Generate` / `Merge` | **KEEP** | Bước 3 & 4 sinh bài DeepTutor và sửa khối |
| `/api/academic/flow/{id}/rule-source/review`, `/citations/review` | `POST` | `BlueprintPage.tsx` | `BlueprintPublicationPolicy` + hook đánh dấu `STALE` | **KEEP** | Cổng rà soát nguồn & trích dẫn |
| `/api/academic/flow/{id}/approve`, `/publish` | `POST` | `BlueprintPage.tsx` | `BlueprintApply.Commit` + hook outbox Interactive Builder | **KEEP** | Hai cổng duyệt và xuất bản độc lập |
| `/api/academic/sources/stage` | `POST` | `BlueprintPage.tsx`, `SourcesPage.tsx` | `SourceStagingService` | **KEEP** | Tải tệp cho Bước 2 Main Flow 1 |
| `/api/academic/sources/{id}/index`, `/status` | `POST`, `GET` | `BlueprintPage.tsx`, `SourcesPage.tsx` | `DeepTutorClient` indexing progress | **KEEP** | Lập chỉ mục KB cho Bước 2 Main Flow 1 |
| `/api/academic/sources`, `/api/academic/sources/{id}/link` | `GET`, `POST` | `SourcesPage.tsx` (lưu trữ nâng cao) | Nguồn thủ công cũ không có `flowId` (`learning_materials`) | **DEPRECATE** | Gắn HTTP header `Deprecation: true` và `X-Migration-Target: /api/academic/flow`; giữ an toàn cho nguồn cũ chưa migrate |
| `/api/academic/generation-jobs`, `/{id}`, `/{id}/lesson-drafts` | `GET` | `BlueprintPage.tsx`, `GenerationJobPage` | Lịch sử job của cả Blueprint flow lẫn classic cũ | **KEEP** | Theo dõi tiến độ sinh bài và kiểm toán lịch sử |
| `/api/academic/curricula/{id}/generate-draft` | `POST` | **KHÔNG còn màn hình sản xuất nào** (sau khi `/academic/ai-studio` redirect về `/academic`) | Chỉ phục vụ AI Studio cũ tách rời Main Flow 1 | **REMOVE → HTTP 410 Gone** | Thay thế hoàn toàn bởi `POST /api/academic/flow/{id}/revisions`. Trả `410 Gone` kèm `code: "ENDPOINT_RETIRED"` và `migrationTarget` để client ngoài (nếu còn) nhận tín hiệu nâng cấp rõ ràng thay vì lỗi mơ hồ |
| `/api/academic/questions/generate-drafts` | `POST` | **Không có caller UI nào** | Trước đây luôn trả cứng `503 BLOCKED` | **REMOVE → HTTP 410 Gone** | Endpoint chết chưa có REST upstream; trả `410 Gone` + `migrationTarget: "/api/academic/questions"` |
| `/api/academic/curricula`, `/{id}/units`, `/{id}/publish`, `/{id}/clone`, `/{id}/lesson-drafts`, `/lessons/{lessonId}` | `GET`, `POST`, `PATCH` | `CurriculaPage.tsx` (trong `Quản trị nâng cao`) | Bảo toàn chương trình/bài học lịch sử không do Blueprint quản lý | **KEEP** | Có sẵn guard `BlueprintFlow.Managed` chặn sửa đè bản thuộc Blueprint |
| `/api/academic/schools*`, `/configuration-summary` | `GET`, `POST`, `PATCH` | `SchoolsPage.tsx` (`Quản trị nâng cao`) | `schools`, `school_exam_offerings` | **KEEP** | Dữ liệu nền tảng cho tuyển sinh và phạm vi trường |
| `/api/academic/rulesets*`, `/tracks*`, `/components*` | `GET`, `POST`, `PATCH` | `ExamsPage.tsx` (`Quản trị nâng cao`) | `admission_rule_sets`, `exam_tracks`, `exam_components` | **KEEP** | Dữ liệu cấu hình kỳ thi & học phần |
| `/api/academic/subjects`, `/domains`, `/topics`, `/skills*`, `/skill-prerequisites` | `GET`, `POST` | `KnowledgePage.tsx` (`Quản trị nâng cao`) | Bảng Taxonomy `Learning` (nền tảng của Interactive Builder & Mastery!) | **KEEP** | Cốt lõi để ánh xạ Skill cho Interactive Builder & Student Mastery |
| `/api/academic/questions`, `/{id}`, `/submit-review`, `/approve`, `/reject` | `GET`, `POST` | `QuestionsPage.tsx`, `ReviewPage.tsx` | `questions`, `question_steps` | **KEEP** | Ngân hàng câu hỏi độc lập với bài giảng DeepTutor |
| `/api/academic/deeptutor/readiness` | `GET` | `IntegrationsPage.tsx` | Probe sức khỏe DeepTutor & 9Router phía máy chủ | **KEEP** | Chẩn đoán tích hợp |
| `/api/academic/interactive/*` | `GET`, `POST`, `PUT` | `AcademicInteractivePage.tsx`, `ReviewPage.tsx` | 6 bảng migration 006 | **NEW (KEEP)** | Quản lý, xem trước dry-run, duyệt, xuất bản hoạt động tương tác |
| `/api/student/*` | `GET`, `POST` | `StudentPortalPages.tsx` | `users`/`roles`, `learning_sessions`, `mastery_records`, `evidence_records`, bảng 006 | **NEW (KEEP)** | Cổng thực hành & tiến độ Học sinh tách biệt hoàn toàn |

## 2. Giới hạn về client ngoài & Chiến lược chuyển đổi an toàn

- Kho mã nguồn public không có dữ liệu truy cập thực tế (access logs) từ môi trường production bên ngoài. Vì vậy, thay vì xóa câm trả `404 Not Found`, hai endpoint bị ngừng hoạt động (`POST /api/academic/curricula/{id}/generate-draft` và `POST /api/academic/questions/generate-drafts`) trả **`410 Gone`** kèm JSON có `code: "ENDPOINT_RETIRED"` và `migrationTarget`.
- **Không xóa bất kỳ bảng SQL, cột SQL hay file migration cũ nào.** Toàn bộ bảng Taxonomy, QuestionBank, Curriculum, Generation Jobs history và AuditLogs đều được bảo toàn nguyên vẹn.
- **Không phá vỡ `GET /api/academic/generation-jobs*`**: `GenerationJobPage` tại `/academic/ai-studio/jobs/:id` vẫn đọc được đầy đủ lịch sử các tác vụ cũ và mới.
