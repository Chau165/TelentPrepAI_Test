# Main Flow 1 Academic Workspace — chức năng và API

> **Ghi chú lịch sử (2026-12-20):** Tài liệu này lưu lại kết quả đối chiếu UI/API giai đoạn đầu trước khi hoàn thiện quy trình 5 bước Blueprint và phân hệ Interactive Builder. Hiện tại `/academic` là điểm vào quy trình 5 bước, `/academic/ai-studio` chuyển hướng an toàn về `/academic` (giữ `/academic/ai-studio/jobs/:id` đọc lịch sử), 2 endpoint `POST /curricula/{id}/generate-draft` và `POST /questions/generate-drafts` đã ngừng hoạt động (`410 Gone`), và bổ sung `/academic/interactive` + cổng Học sinh `/student/*`. Xem [ui-ux-left-sidebar-design.md](../interactive-builder/ui-ux-left-sidebar-design.md) và [legacy-api-consumer-audit.md](../interactive-builder/legacy-api-consumer-audit.md).

## Phạm vi

Đối chiếu UI mới với endpoint đã đăng ký trong `AcademicEndpoints` và `AcademicCurriculumEndpoints`; các endpoint GET bổ sung đọc manifests/jobs/câu hỏi được bảo vệ bởi `RequireManagerAsync`. Mọi thao tác ghi tiếp tục dùng API TalentPrep, không gọi DeepTutor/9Router trực tiếp từ trình duyệt.

## Ánh xạ thao tác

| Khu vực / thao tác | API thực | Bảng hoặc lưu trữ | Hỗ trợ và giới hạn |
|---|---|---|---|
| Đăng nhập, xác minh phiên | `POST /api/academic/auth/login`, `GET /api/academic/me` | `users`, `user_roles`, `roles`; token trong `sessionStorage` | Chỉ `ACADEMIC_MANAGER`/`PLATFORM_ADMIN`; 401 đưa về đăng nhập. |
| Tổng quan và số liệu | `GET /api/academic/schools`, `/curricula`, `/sources`, `/generation-jobs`, `/questions` | Bảng nghiệp vụ tương ứng; staging/job ở filesystem cục bộ | Đếm dữ liệu thực, không có dữ liệu biểu diễn. Thẻ nguồn đếm trạng thái chưa index và chưa terminal; thẻ câu hỏi đếm IN_REVIEW. |
| Tạo/sửa trường | `GET/POST /api/academic/schools`, `PATCH /api/academic/schools/{id}` | `schools` | Mã bất biến sau khi tạo; chưa có endpoint xóa. |
| RuleSet | `GET/POST/PATCH /api/academic/rulesets`, `POST /api/academic/rulesets/{id}/publish` | `admission_rule_sets` | Chỉ DRAFT sửa; publish có chủ đích và là trạng thái bất biến. |
| Track, môn thi, offering | `GET/POST /api/academic/tracks`, `/tracks/{id}/components`, `/schools/{id}/offerings`; `GET/POST /api/academic/tracks/{trackId}/components/{componentId}/skills` | `exam_tracks`, `exam_components`, `school_exam_offerings`, `exam_component_skills` | Progressive disclosure; không có thao tác xóa. GET kỹ năng component là API mới, có kiểm tra quyền và xác minh component thuộc track. |
| Kho kiến thức | `GET/POST /api/academic/subjects`, `/domains`, `/topics`, `/skills`; `GET /api/academic/skill-prerequisites`, `POST /api/academic/skills/{id}/prerequisites` | `subjects`, `knowledge_domains`, `knowledge_topics`, `skills`, `skill_prerequisites` | Server kiểm tra khối lớp, độ khó, ngưỡng 0–100 và DAG; giao diện dùng đơn vị phần trăm. |
| Chương trình, cấu trúc, sao chép, xuất bản | `GET/POST /api/academic/curricula`, `GET/POST /api/academic/curricula/{id}/units`, `POST /api/academic/curricula/{id}/clone`, `/publish` | `curriculum_versions`, `curriculum_units` | Chỉ DRAFT nhận unit; PUBLISHED read-only; clone tạo DRAFT. Không tự publish. |
| Bài học | `GET /api/academic/curricula/{id}/lesson-drafts`, `PATCH /api/academic/lessons/{lessonId}` | `lesson_contents`, `curriculum_units` | Chỉ sửa lesson DRAFT trong curriculum DRAFT. Không có approve/publish lesson riêng; JSON content hiển thị phần body, citation và provenance. |
| Staging tài liệu | `POST /api/academic/sources/stage`, `GET /api/academic/sources`, `GET /api/academic/sources/{id}/status` | Manifest/tệp trong thư mục local app data do OS quản lý; không tạo hàng SQL khi stage | Giới hạn/chữ ký file được backend xác thực; UI hiển thị SHA-256, trạng thái và lỗi. `GET /sources` chỉ trả thông tin công khai manifest (không trả đường dẫn/tên tệp lưu nội bộ). |
| Link/index nguồn | `POST /api/academic/sources/{id}/link`, `/index` | `learning_materials` + manifest/job storage | Bắt buộc skill hoặc unit; `INDEXED` chỉ khi bằng chứng DeepTutor đạt. Trạng thái `INDEXING` được thăm dò qua status API ở các màn có dữ liệu status; nguồn còn INDEXING ở AI Studio có thể chờ lượt tải lại danh sách theo chu kỳ 5 giây. |
| AI Studio / phục hồi job | `GET /api/academic/deeptutor/readiness?deep=true`, `POST /api/academic/curricula/{id}/generate-draft`, `GET /api/academic/generation-jobs`, `GET /api/academic/generation-jobs/{id}` | Job manifests bền vững trong filesystem; nội dung thành công lưu `curriculum_units`, `lesson_contents` | Chỉ curriculum DRAFT và source material có manifest INDEXED; adaptive polling theo tuổi job, dừng tối đa sau 20 phút, không có nút cancel vì API không hỗ trợ. Khi POST lỗi, UI xóa idempotency key, báo lỗi và invalidate danh sách job để phục hồi nếu backend đã nhận yêu cầu. Job list là API mới, không làm lộ actor/file system path. |
| Soạn câu hỏi | `GET/POST /api/academic/questions`, `GET /api/academic/questions/{id}` | `questions`, `question_steps`, `learning_materials`, `skills` | Câu hỏi mới DRAFT; API chi tiết mới trả answer/rubric/steps cho manager. AI question generation vẫn trả 503 `BLOCKED`, UI không giả lập. Điểm bước dùng `step=0.01` để giá trị mặc định 1 hợp lệ với `min=0.01`. |
| Kiểm duyệt | `POST /api/academic/questions/{id}/submit-review`, `/approve`, `/reject` | `questions`, `audit_logs` | Chỉ transition hợp lệ theo trạng thái server; review queue mặc định lọc `IN_REVIEW`; gửi duyệt DRAFT/REJECTED. Không có universal review/publish. |
| Tích hợp | `GET /health`, `/ready`, `/deeptutor/readiness` | Trạng thái service/DB, không thay đổi dữ liệu | Secret giữ phía server; probe sâu chỉ do người dùng kích hoạt. |

## Routes

| Route | Trang |
|---|---|
| `/academic` | Tổng quan; không token thì đăng nhập |
| `/academic/schools` | Trường học |
| `/academic/exams` | RuleSet, track, components, offerings |
| `/academic/knowledge` | Taxonomy và prerequisite |
| `/academic/curricula` | Danh sách, tạo, clone |
| `/academic/curricula/:id` | Cấu trúc và bài học |
| `/academic/sources` | Upload, link, index, provenance |
| `/academic/ai-studio` | Quy trình tạo bài 5 bước và lịch sử job |
| `/academic/ai-studio/jobs/:id` | Theo dõi/khôi phục job, xem/sửa bài DRAFT |
| `/academic/questions` | Soạn và tìm câu hỏi |
| `/academic/review` | Hàng đợi câu hỏi IN_REVIEW |
| `/academic/settings/integrations` | Health/readiness cơ bản và deep |

## Không làm

Không khôi phục Student/Commerce/Booking UI/API; không tạo schema/migration, không xóa từ UI, không publish tự động, không sinh câu hỏi AI giả. Search/filter hiện là client-side trên danh sách API hiện có; API GET phân trang vẫn giữ nguyên để không đổi contract.

## Evidence và kiểm thử

- Frontend: `npm run build --prefix frontend` PASS; `npm test --prefix frontend -- --reporter=dot` PASS (7/7).
- Backend: `dotnet build backend/TalentPrepAI.sln --no-restore --verbosity quiet` PASS, 0 warning/error; `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --verbosity quiet` PASS (28/28; GET endpoints mới được xác minh qua API smoke, chưa có integration test riêng).
- Internal API and browser smoke covered the Academic Manager routes against a non-public local environment. Counts, account IDs, job IDs, screenshots and database details are intentionally excluded.
- Login rendering and keyboard tab/focus checks were visually verified in the browser. Lighthouse accessibility scored 0.95 and flagged low contrast on the login eyebrow. Responsive 390/768/1440px checks remain unverified because the connected desktop browser fixed its viewport at 1000px.
- Form điểm bước trước có `min=0.01`, `step=0.1`, mặc định 1 khiến `validity.stepMismatch`; sửa thành `step=0.01`, test đảm bảo giá trị mặc định valid.
- Modal bug: `onClose` không ổn định làm effect chạy lại mỗi lần render, khôi phục focus giữa lúc nhập form. Đã ổn định callback qua ref; regression test xác nhận focus và nhập vẫn liên tục.
- Failed login attempts correctly returned HTTP 401 during internal smoke. No account credentials or session tokens are stored in this repository.
- CRUD thật/rollback DB, SQL inventory/cleanup, snapshot và báo cáo before/after chưa làm. Không có thay đổi SQL từ bước này.
