# Đơn giản hóa quy trình Quản lý học thuật — Admission V3

**Loại:** cải tiến tính năng · **Ngày:** 30/12/2026 · **Trạng thái:** NEEDS_EVIDENCE

Kho `Chau165/TelentPrepAI_Test`, nhánh `feat/admission-architecture-v3`. HEAD ban đầu và tham chiếu `origin/feat/admission-architecture-v3` trong máy cùng ở `bbe4cbd44838ff0c87432987a91f1cf133221f3c`. Đã giữ các thay đổi ngoài phạm vi, kể cả báo cáo V3 cũ và các tệp chưa theo dõi. Tệp dự án kiểm thử có khác biệt xuống dòng từ đầu; phần thay đổi nội dung chỉ thêm gói kiểm thử EF InMemory. Không đẩy nhánh hoặc triển khai lên môi trường sản xuất.

## Kết quả nghiệp vụ

- `/academic` hiển thị các kỳ thi thật, số lựa chọn trường/hướng, học liệu còn thiếu, ngoại lệ của người quản lý và việc cần làm tiếp. Các màn hình quản trị, kiểm duyệt, hoạt động tương tác và tích hợp dịch vụ vẫn có đường truy cập.
- `/academic/setup`: thông tin kỳ thi → bài chung → trường và lớp chuyên → kiểm tra, xác nhận. Có thể tiếp tục quy chế nháp, kể cả hướng chưa gắn trường. Có thể thêm danh mục ngay tại chỗ. Các thao tác thêm trường/môn lưu riêng vào danh mục; nút xác nhận cuối gửi một lệnh lưu cấu hình. Bốn bước thay cho khoảng chín nhóm thao tác kỹ thuật trước đây; chưa đo số lần nhấp.
- `/academic/materials`: gộp theo phiên bản học liệu, phân nhóm bài chung và riêng, hiển thị trường/hướng, nguồn, trạng thái tác vụ, ngoại lệ và liên kết mở hồ sơ. Giữ khối lớp mặc định 9 của màn hình cũ, cho phép thay đổi khi tạo hồ sơ. Trang biên soạn có ngữ cảnh đi thẳng đến Tài liệu. Giữ đường dẫn cũ `?flowId=…` và màn hình độc lập `/academic/materials/author`.
- `/academic/release`: đối chiếu căn cứ, xem lý do chặn và bản xem trước theo từng trường/hướng. Quản lý xác nhận công bố **toàn bộ quy chế**. V3 lưu trạng thái xuất bản ở quy chế; `SchoolExamOffering.IsActive` là trạng thái hoạt động. Chưa có công bố độc lập từng trường. Theo hướng thận trọng, tất cả bài đang áp dụng, kể cả tự chọn, cần học liệu đủ điều kiện trước khi công bố.
- `/student`: học sinh xem chương trình đã công bố, xác nhận mục tiêu hiện tại, mở đúng phiên bản bài học. Chuyển hướng kết thúc mục tiêu cũ và giữ lịch sử. API chỉ trả tiêu đề và nội dung văn bản bài học, không trả hồ sơ kiểm định nội bộ. Bản xem trước dùng cùng dữ liệu chương trình, không cấp quyền xem bản nháp cho học sinh.

## Thay đổi và quyết định

| Khu vực | Tệp, hành vi |
|---|---|
| Điều hướng và giao diện | `frontend/src/App.tsx`, `app/WorkspaceShell.tsx`, `features/admissions/{Admissions,SetupWizard,ProgramView}.tsx`, `workflow.ts`, `features/exams/ExamsPage.tsx`. Dùng lại thành phần giao diện và xác thực sẵn có. |
| Biên soạn | `features/blueprint/BlueprintPage.tsx`, `blueprint.css`; `backend/src/TPAI.Module.ExamReadiness/Academic/{BlueprintFlow,BlueprintApply}.cs`. Mở lại hồ sơ dùng chung, giữ kiểm tra quyền sở hữu, phiên bản, trích dẫn, kiểm định và duyệt theo nhóm. Xuất bản nhóm học liệu không tự đổi trạng thái quy chế. Không sửa mô hình, prompt hoặc tác vụ AI. |
| Thiết lập | `Academic/AdmissionSetup.cs`, `AcademicEndpoints.cs`. `POST /api/academic/admissions` yêu cầu quyền quản lý, dùng giao dịch SQL Server `Serializable` chung với ngữ cảnh môn học. Kiểm tra quan hệ, nhận diện đề, phạm vi và xung đột khi bản nháp thay đổi. Tái sử dụng liên kết đang có; chỉ tạo học liệu mới khi chưa có liên kết hoạt động. Hệ số, thứ tự và tính bắt buộc thuộc từng liên kết. Gửi lại bản đã lưu trả xung đột để người dùng mở lại cấu hình. |
| Mức sẵn sàng | `Academic/AdmissionWorkspace.cs`, `Infrastructure/{ExamReadinessDbContext,SqlServerEntityConfigurations}.cs`. `GET /api/academic/admissions` lấy dữ liệu thực. `POST /api/academic/rulesets/{id}/publish` kiểm tra lại trong giao dịch. Dùng lại chính sách nguồn quy chế và chọn học liệu chính, chặn hồ sơ chưa hoàn tất, nội dung thiếu duyệt hoặc trích dẫn chưa đạt. Ghi rõ giá trị `false` cho bài tự chọn khi DB có mặc định bắt buộc. |
| Học sinh | `Interactive/{StudentInteractiveEndpoints,InteractiveRuntimePorts}.cs`, `frontend/src/features/student/StudentPortalPages.tsx`, `lib/interactiveApi.ts`. `GET /api/student/programs`, `POST /api/student/programs/{offeringId}/select` và truy vấn phiên bản theo `offeringId` + `curriculumId`. Kiểm tra lại phạm vi cả khi mở trực tiếp. Hoạt động tương tác gắn tuyển sinh cũng phải thuộc chương trình đã công bố. |

**Lưu nháp:** bản chưa xác nhận lưu bằng `localStorage`, tách theo người dùng và quy chế, một bản mới trên mỗi trình duyệt. Không đồng bộ giữa máy. Sau xác nhận, dữ liệu V3 nằm trên máy chủ. Chỉ sửa cấu hình nháp chưa có hồ sơ biên soạn; giữ các liên kết đã lưu, không xóa chương trình cũ. Các hướng trùng tên dùng chung cách tính điểm; cần tên phân biệt nếu khác cách tính. Chỉ chọn học liệu đã liên kết với đúng đề vì V3 không có bằng chứng tương thích cho một phiên bản bất kỳ cùng tên môn. Đơn vị ra đề lưu ở từng bài. Chính sách xác minh quy chế hiện hỗ trợ cấp tỉnh và trường; không tự đặt điều kiện dự tuyển, ngưỡng điểm hoặc công thức ngoài mô hình.

**Cơ sở dữ liệu UAT:** `backend/migrations/sqlserver/008_academic_flow_component_identity.sql` thay khóa duy nhất `(SchoolId, TrackId, Subject, Grade)` bằng `(SchoolId, TrackId, ExamComponentId, Grade)`. Nhờ vậy hai đề Toán chung và chuyên có thể có hồ sơ riêng. Trước khi áp dụng trên `TalentPrepAI_Review_3NF`, đã kiểm tra nhật ký 007, cấu trúc chỉ mục, khóa ngoại, số dòng, liên kết thiếu và khóa trùng. Đã tạo bản sao `COPY_ONLY, CHECKSUM` với hậu tố `2EB6E04E-FFDE-4EA8-8674-771AA676A6C6.bak`, `RESTORE VERIFYONLY WITH CHECKSUM` hợp lệ. Đã áp dụng trong giao dịch, ghi nhật ký 008 và kiểm tra chỉ mục mới; `academic_flows` có 0 dòng cả trước và sau. Không tạo bản sao DB để chạy thử, không ghi dữ liệu tuyển sinh mẫu vào DB chủ dự án.

## Bằng chứng kiểm thử

| Kịch bản | Kỳ vọng | Kết quả thực tế | Đánh giá |
|---|---|---|---|
| Kiểm thử trước triển khai | Chỉ ra phần còn thiếu | `cc3dbe7`: CS0117 cho kiểm tra quyền hiển thị và nội dung; Vitest thiếu mô-đun `workflow`. Sau triển khai các ca này đạt. | PASS |
| Tình huống TP.HCM 2027, hai trường Lê Hồng Phong và Nguyễn Thị Minh Khai | 2 hướng, 5 bài, 8 liên kết, 2 lựa chọn trường, 5 học liệu | `AcademicWorkflowTests`: lưu qua `SaveAdmissions`, đọc lại ở ngữ cảnh EF InMemory khác: **2 / 5 / 8 / 2 / 5**, sáu hệ số 1 và hai hệ số 2. Gửi lại bị từ chối, không nhân đôi. | PASS |
| Duyệt và quyền học sinh | Chặn thiếu nội dung, cho phép sau quyết định, chặn sai hướng | Dữ liệu bài duyệt mô phỏng; hàm công bố trả 409 khi thiếu, sau đó lưu người công bố. Máy chủ HTTP kiểm thử dùng JWT thử nghiệm và bộ phân giải tài khoản giả lập: quản lý 403, bản nháp 404, công bố trả 2 hướng × 4 bài, chọn lặp không nhân đôi, đúng phiên bản 200, sai phiên bản 404. Trích dẫn chưa xác minh hoặc bài chuyển nháp làm chương trình biến mất. | PASS |
| Giao diện thiết lập | Giữ nháp, thêm danh mục, xác nhận một lần, hỗ trợ không chuyên | `Admissions.test.tsx`, `workflow.test.ts`: Vitest với API mô phỏng kiểm tra quay lại, tháo và dựng lại màn hình, thêm trường/môn, hướng chưa gắn trường, kế thừa bài chung và mở hồ sơ đúng ngữ cảnh. | PASS |
| Biên soạn và hồi quy | Làm mới không gửi lệnh tạo tác vụ, giữ các cổng kiểm định | `BlueprintPage.test.tsx`, `Setup.test.tsx`, `BlueprintReviewPolicyTests`, `BlueprintPublicationPolicyTests`, `AutomaticAcademicValidationTests`, kiểm thử trích dẫn và Interactive Builder đạt. | PASS |
| UAT thật, chỉ đọc và yêu cầu không hợp lệ | Đăng nhập quản lý, phát hiện thiếu, chặn trái quyền | Backend 8080 `/health`, `/ready` 200. Chrome qua frontend 5173: 1 quy chế 2027, 2 trường, 5 môn, 2 hướng chưa chọn trường, 0 bài và 0 hồ sơ. Bốn lý do chặn và nút công bố vô hiệu. Quản lý gọi API học sinh 403; ẩn danh đọc chương trình hoặc gửi cấu hình 401; quản lý gửi cấu hình rỗng 422. | PASS |
| Giao diện thực | Không tràn chiều ngang, tiếp tục đúng bản nháp | Chrome DevTools: tổng quan và thiết lập ở 390 px; thiết lập và duyệt ở 1442 px; duyệt ở 502 px. Mở lại đúng năm 2027, không cho tiếp tục nếu thiếu căn cứ và đơn vị ra đề. | PASS |
| Ghi, hoàn tác và tranh chấp đồng thời trên SQL Server | Không ghi dở hoặc nhân đôi | Không chạy bộ SQL có tạo/xóa dữ liệu. EF InMemory không chứng minh khóa, deadlock hoặc rollback SQL. | NOT RUN |
| UAT từ tạo bài đến tài khoản học sinh thật | Đọc bài đã được chủ dự án duyệt | Chưa có dữ liệu đã duyệt hoặc phiên học sinh được cấp cho lượt này. Không tự đặt quy chế, tạo hồ sơ mẫu, chạy lại DeepTutor hay công bố thay chủ dự án. | NOT RUN |

Lệnh: `dotnet build backend/src/TPAI.Api -c Release --no-restore`, `dotnet test backend/src/TPAI.Tests -c Release --no-build --filter …` với các nhóm nêu trên, `AdmissionArchitectureV3Tests` trừ ca SQL tạo dữ liệu, `SqlServerModelInventoryTests` và bốn ca thuần của `BlueprintCitationSyncTests`: **230 đạt, 0 lỗi**. Trong `frontend`: `npm.cmd run build` (TypeScript + Vite) đạt; `npm.cmd test -- Admissions.test.tsx workflow.test.ts App.test.tsx WorkspaceShell.test.tsx BlueprintPage.test.tsx Setup.test.tsx AiStudioPage.test.tsx`. Không đo tỷ lệ bao phủ mã. `git diff --cached --check` sạch.

## Kết luận

Đã triển khai ba luồng và kiểm tra bằng các lớp bằng chứng trên. Giữ trạng thái **NEEDS_EVIDENCE** cho đến khi có căn cứ, đề và học liệu thật được phép sử dụng, phiên học sinh hợp lệ và phép thử đồng thời SQL an toàn. Khi có dữ liệu, tiếp tục từ quy chế 2027 hiện hữu, đối chiếu từng hướng và xác nhận quyền truy cập sau quyết định công bố của chủ dự án.
