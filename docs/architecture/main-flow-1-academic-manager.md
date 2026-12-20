# Main Flow 1 — Kiến trúc Quản lý học thuật (Academic Manager)

> **Ghi chú lịch sử (cập nhật 2026-12-20):** Tài liệu này lưu lại thiết kế nền ban đầu của Main Flow 1 và lịch sử chứng cứ Gate 0–3. Thực tế hiện hành đã chuyển sang quy trình biên soạn 5 bước (`/api/academic/flow/*`), ngừng 2 endpoint AI cũ (`POST /api/academic/curricula/{id}/generate-draft` và `POST /api/academic/questions/generate-drafts` trả `410 Gone`), đồng thời bổ sung phân hệ **Multi-Subject AI Interactive Builder** & **Student Interactive Runtime** (migration `006_interactive_activities.sql`). Xem tài liệu hiện hành tại [docs/interactive-builder/architecture.md](../interactive-builder/architecture.md) và [docs/interactive-builder/legacy-api-consumer-audit.md](../interactive-builder/legacy-api-consumer-audit.md).
>
> Trạng thái gốc: luồng Main Flow 1 đã được kiểm chứng trên một SQL Server nội bộ; chi tiết host/database, dữ liệu, tài khoản và runtime bị lược bỏ khỏi tài liệu public. Checkout public chưa kèm baseline SQL Server; xem `database/README.md` trước khi tích hợp DB.

## 1. Phân bổ module (giữ modular monolith 4 module)

| Module | Trách nhiệm trong Main Flow 1 | Bảng sở hữu (theo parity thật) |
|---|---|---|
| `TPAI.Module.PlatformWorkspaces` | Định danh/RBAC/kiểm toán: `AcademicAuthService` (đăng nhập, ghi `audit_logs`; bootstrap manager không bật mặc định) | `users`, `roles`, `user_roles`, `permissions`, `role_permissions`, `audit_logs` |
| `TPAI.Module.ExamReadiness` | Điều phối học thuật: trường/offering, RuleSet, track/component, chương trình học, tài liệu/bài học/câu hỏi, staging nguồn, adapter DeepTutor, job manifest ngoài | `schools`, `school_exam_offerings`, `admission_rule_sets`, `exam_tracks`, `exam_components`, `exam_component_skills`, `curriculum_versions`, `curriculum_units`, `learning_materials`, `lesson_contents`, `questions`, `question_steps`, `assessment_templates` |
| `TPAI.Module.Learning` | Phân loại dùng chung (chỉ dữ liệu, không khôi phục AI Tutor học viên) | `subjects`, `knowledge_domains`, `knowledge_topics`, `skills`, `skill_prerequisites` |
| `TPAI.Module.CommerceScheduling` | Giữ đăng ký/biên dịch như cũ; không triển khai đặt lịch/thanh toán | (ngoài phạm vi) |
| `TPAI.SharedKernel` | Nguyên thủy thuần: `PasswordHasher` (PBKDF2-HMAC-SHA256), `SignedTokenService` (HMAC) | — |
| `TPAI.Api` | Composition root: đăng ký 4 module, CORS, `/health`, `/ready`, bootstrap, ánh xạ exception (422/409/500 không lộ stack trace) | — |

ExamReadiness tham chiếu Learning (đã có) và PlatformWorkspaces (bổ sung, không vòng lặp) để dùng chung định danh/RBAC/audit mà không gộp DbContext.

## 2. Xác thực & phân quyền

- Đăng nhập: `POST /api/academic/auth/login` kiểm tra `users.password_hash` (PBKDF2, 210k vòng) + `account_status=ACTIVE`; vai trò lấy từ `user_roles` → `roles` (không có cột `users.role`).
- Chỉ `ACADEMIC_MANAGER` hoặc `PLATFORM_ADMIN` mới dùng được cổng học thuật (401 khi không có/hết hạn token, 403 khi sai vai trò, kiểm tra trên **mọi** mutation).
- Token ký HMAC-SHA256 (`SignedTokenService`), khóa lấy từ `AcademicAuth:SigningKey`/env `ACADEMIC_TOKEN_SIGNING_KEY`, hoặc ở Development được sinh trong OS-managed local app data ngoài repo. Production bắt buộc cấu hình khóa.
- Bootstrap: tắt mặc định. Quy trình database/team được duyệt phải cấp roles và manager; chỉ môi trường LocalDB test disposable mới được dùng cờ opt-in riêng.
- Mọi mutation ghi `audit_logs` (actor, action, entity, metadata JSON đã khử nhạy cảm). Ghi audit là best-effort qua DbContext riêng sau khi nghiệp vụ commit.

## 3. Ánh xạ model và quy tắc dữ liệu

- `school_exam_offerings(school_id, exam_track_id)` duy nhất; không nhân bản region/year/RuleSet/chương trình vào bảng liên kết. Trường được chọn (không phải nơi ở học viên) quyết định track.
- `exam_tracks.rule_set_id` → `admission_rule_sets`; `exam_tracks.curriculum_version_id` nullable (gán chương trình dùng chung hoặc để trống).
- RuleSet: `scope_type ∈ NATIONAL/PROVINCE/SCHOOL`, `status ∈ DRAFT/PUBLISHED/RETIRED`, năm 2020–2100, JSON readiness hợp lệ. Sửa chỉ khi DRAFT; xuất bản đặt `published_at/published_by`.
- Taxonomy: `subjects → knowledge_domains → knowledge_topics → skills`; `skill_prerequisites` kiểm tra không tự tham chiếu, ngưỡng 0–100 và chống chu trình (DAG) trước khi chèn.
- `exam_components` (weight/max_score > 0) + `exam_component_skills(priority_weight > 0)` theo thiết kế thật.
- Chương trình: `curriculum_versions.status ∈ DRAFT/PUBLISHED/ARCHIVED`; sửa/thêm unit chỉ khi DRAFT; xuất bản yêu cầu ≥1 unit; nhân bản tạo phiên bản DRAFT mới (copy-on-write, ánh xạ lại `parent_unit_id`).
- `learning_materials`: bắt buộc thỏa `CK_material_scope` (ít nhất một trong `curriculum_unit_id`, `skill_id` khác null), `material_type ∈ PDF/DOCX/SLIDES/IMAGE/WEB_LINK/OTHER`, `approval_status ∈ DRAFT/IN_REVIEW/APPROVED/REJECTED/ARCHIVED`.
- `lesson_contents` cần `curriculum_unit_id` + (content JSON hợp lệ hoặc media URI).
- `questions`: cần `skill_id` hợp lệ; `origin_type ∈ HUMAN/AI/IMPORT` (tạo thủ công chỉ HUMAN/IMPORT); `question_type ∈ MCQ/SHORT_ANSWER/PROOF_ESSAY/SCAFFOLDED`; `difficulty 1..5`; `answer_key_json`/`rubric_json` là JSON hợp lệ; `question_steps` tham chiếu `questions.id`, `step_no≥1` không trùng trong câu, `max_points>0`.
- Vòng duyệt câu hỏi: `DRAFT/REJECTED → IN_REVIEW → APPROVED|REJECTED`, ghi `approved_by/approved_at` khi duyệt.

## 4. Vòng đời nguồn tài liệu (staging → liên kết → lập chỉ mục)

1. **Stage** (`POST /api/academic/sources/stage`): kiểm tra phần mở rộng + chữ ký tệp thật (PDF/DOCX/PNG/JPG/TXT/MD), giới hạn kích thước (mặc định 25MB), tính SHA-256, lưu tệp tên ngẫu nhiên + `manifest.json` nguyên tử trong thư mục riêng tư (`AcademicStaging:RootPath`, mặc định thư mục local app data của OS, không phải repo). **Chưa có hàng nào trong SQL.** Chống path traversal bằng Guid do server sinh và kiểm tra đường dẫn nằm dưới gốc.
2. **Link** (`POST /sources/{id}/link`): chọn Skill và/hoặc Curriculum Unit đã tồn tại → mới tạo `learning_materials` (DRAFT) với `storage_uri=local-staging://{id}/{file}`, giữ `source_citation` và người tải (`uploaded_by`).
3. **Index** (`POST /sources/{id}/index`): gọi DeepTutor tạo KB `tpai-{materialId}` + tải tệp; đọc `indexing-readiness`. Trạng thái manifest: `STAGED → LINKED → INDEXING → INDEXED | INDEX_FAILED | BLOCKED`.

Manifest staging/job là trạng thái ngoài (filesystem), **không** phải bảng nghiệp vụ SQL và không thay thế `learning_materials`. Chính sách dọn dẹp: tệp stage chưa liên kết có thể xóa thủ công khỏi thư mục staging; liên kết không bao giờ bị tự động đổi hướng.

## 5. Sinh bản nháp AI (khi DeepTutor sẵn sàng) và giới hạn hiện tại

`IAcademicSourceIngestionPort` / `IAcademicContentGenerationPort` → `DeepTutorClient` (HttpClientFactory, timeout/cancellation, đăng nhập service-account từ env, lỗi khử bí mật). `POST /curricula/{id}/generate-draft` (DRAFT only, idempotency key) tạo job manifest; khi thành công mới tạo `curriculum_units` + `lesson_contents` **DRAFT** với provenance DeepTutor và nhãn `Unverified source reference`. Không có đường nào tự động PUBLISHED.

Gate 3 đã được kiểm chứng trên runtime nội bộ với Ollama và 9Router; host, key, data và runtime không được đưa vào bản public. Checkout mới cần cài riêng DeepTutor/Ollama/provider. Nếu dependency chưa sẵn sàng API trả 503/`BLOCKED`; soạn thảo thủ công hoạt động độc lập.

## 6. Bảo mật vận hành

- DeepTutor không kết nối SQL Server của TalentPrep; khóa 9Router chỉ nằm trong cấu hình DeepTutor phía máy chủ, không bao giờ vào bundle trình duyệt hay source.
- Frontend chỉ gọi `/api/academic/*`; readiness DeepTutor/9Router được kiểm tra phía backend (khóa đọc từ env `NINEROUTER_API_KEY`).
- Startup: ở Development, thiếu `ConnectionStrings:DefaultConnection` sẽ dừng với thông báo rõ ràng (tắt tường minh bằng `Database:Required=false`); `Database:ApplyMigrations=false` mặc định, không tự chạy migration phá hủy.
