# DeepTutor và Main Flow 1 · Triển khai

## Đường gọi và nguyên nhân tại base

| Mục | Kết quả | Tệp, ký hiệu và dòng gốc | Nguyên nhân và cách xử lý |
|---|---|---|---|
| P0 | FIXED | AcademicCurriculumEndpoints.cs:MapAcademicCurriculumEndpoints:563,583,594,635,658 · SourceStagingService.cs:CreateJobAsync:160 | Thiếu lọc chủ và kiểm đích, khóa retry thiếu người tạo. Lọc trước khi chiếu dữ liệu, với 404 đồng nhất. Giữ RBAC và loại đích Blueprint khỏi đường đọc cũ. |
| P1-A | FIXED | LessonQuality.cs:ValidChart:177 · LessonFigure.tsx:chart:5 | Cả hai phía đòi labels, bỏ qua tùy chọn không hỗ trợ. Giới hạn dữ liệu, dựng SVG tĩnh theo giá trị x và cung cấp bảng. |
| P1-B | FIXED | GenerationJobDrafts.cs:SelectBlueprintLessons:68 · BlueprintHistory.cs:Read:9 | Đọc JSON trực tiếp làm mất SnapshotIndex. Dùng bộ đọc chuẩn, từ chối chỉ số hỏng và chiều dài lịch sử lệch phiên bản. |
| P1-C | FIXED | GenerationJobDrafts.cs:FilterLessonsForJob:103, ProjectBlueprintDrafts:120 · AcademicCurriculumEndpoints.cs:MapAcademicCurriculumEndpoints:474,594 | Lấy bài hiện hành khi sai sách/trang, suy diễn APPROVED và lấy cả chương trình. Chỉ trả ảnh chụp đúng job, khóa sửa provenance. Truy vấn chống trùng cũ tìm GUID dạng N trong JSON ghi dạng D và không giới hạn chương trình. Dùng lại bộ lọc provenance khi retry. |
| P1-D | FIXED | AiStudioPage.tsx:JobLessonCard:301 · GenerationJobDrafts.cs:ProjectBlueprintDrafts:120 | Thiếu khối và kiểm định, UI chỉ dùng body. Dùng chung LessonPreview và ReviewPanel, tách thông tin nguồn, hiển thị lịch sử chỉ đọc. |
| P1-E | FIXED | BlueprintBook.cs:Merge:72 · BlueprintFlow.cs:ReviewCitations:200 · BlueprintApply.cs:Commit:16 | Đoạn trích trống hoặc lệch giữ nguyên quyết định cũ. Xóa bằng chứng và quyết định phụ thuộc, tính lại độ phủ và yêu cầu rà soát trước duyệt bài sửa. |
| P1-F | BLOCKED | DeepTutorClient.cs:GetKnowledgeHealthAsync:84, GetBooksHealthAsync:85 · AcademicCurriculumEndpoints.cs:readiness:770 | Chỉ kiểm tra đọc dịch vụ thật. Chủ dự án cho phép ghi DeepTutor qua mock. Không kết luận nghiệm thu dịch vụ thật. |
| P2 | FIXED | App.tsx:queryClient:23, RoutedApp:162 · ci.yml:frontend:29 | Cache cấp mô-đun còn sau unmount. Import lạnh và chờ bất đồng bộ cạnh tranh trên máy tải cao. Giới hạn worker, chờ trạng thái, tách màn hình và bổ sung npm test. |

Mã và test được xác nhận tại `e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8`. Commit nguồn `bc4018dd81283fb5abaa26419e0f694125179b62` chỉ thêm bốn báo cáo so với mã đó. Checkout chính trước tích hợp là nhánh `codex/deeptutor-page-recovery` tại `19b9a6bb6e47d0b6604d8fc706c4a60f785434c6`. Fast-forward từ `codex/deeptutor-stabilization-p0-p2` đưa checkout chính tới `bc4018dd81283fb5abaa26419e0f694125179b62`; không có xung đột và không thay đổi `origin/main` tại `676b5153ee2827b25b4e94f6c4c4b18dcbb7a864`.

Nhánh sao lưu trước tích hợp là `codex/backup-pre-deeptutor-stabilization-integration` tại `19b9a6bb6e47d0b6604d8fc706c4a60f785434c6`. Các thay đổi sẵn có `backend/src/TPAI.Api/appsettings.json`, `backend/src/.codegraph/` và `docs/reports/` được giữ nguyên. Worktree Quality được giữ lại. Mã tại checkout chính đã được build và test riêng, kết quả được ghi trong báo cáo kiểm chứng.

Nguồn C# nằm trong `backend/src/TPAI.Module.ExamReadiness/Academic/`. CodeGraph trên `P:/TelentPrepAI_Test/backend/src` dùng để xác định đường gọi, sau đó đối chiếu mã nguồn và kiểm thử trực tiếp tại worktree riêng. Git tree của checkout ban đầu `19b9a6bb6e47d0b6604d8fc706c4a60f785434c6` trùng base. Nhánh gốc `codex/deeptutor-page-recovery` giữ nguyên appsettings.json đã sửa, .codegraph và docs/reports chưa theo dõi. Giữ nguyên worktree Quality đang được Git đánh dấu prunable.

## Quyết định và tương thích

- Sau RequireManagerAsync, AccessibleAsync lọc CreatedBy và phân biệt Flow.OwnerId với CurriculumVersion.CreatedBy. ID hồ sơ đầu tiên có thể là ID chương trình. Tách đích bằng cờ nullable trên manifest mới, kiểm tra bảng quản lý và nhãn BP- cũ. Không cấp quyền đọc xuyên chủ cho PLATFORM_ADMIN khi chỉ có quyền RBAC đầu vào. Bảo vệ cả danh sách nguồn, KB, liên kết và sửa bài. Lọc tại API để ngăn lộ tên, lỗi và số lượng.
- BlueprintHistory.Read giải nén tham chiếu trong phạm vi từng tài liệu, đọc cả JSON cũ và nén. Snapshot lỗi trả lỗi học thuật, không tự ghi lại. Manifest mới giữ revision, mã nguồn và SHA-256. Lưu GenerationJobId trên bài mới. Dùng bản chụp ở lần sinh để tránh ghép sai khi ID unit được dùng lại. Job classic cần provenance.generationJobId trong đúng chương trình và đối chiếu sách/trang có trong manifest. Không cho PATCH đổi provenance. Giữ ContentType=TEXT và đường đọc body cũ.
- Chỉ giữ rà soát khi ánh xạ khối và trích dẫn đầy đủ, duy nhất. Khi sửa, xóa quyết định phụ thuộc kể cả ACCEPTED_UNRESOLVED, bỏ resolution và tính lại quality/coverage. Lần duyệt nháp đầu giữ quy trình cũ. Nội dung sửa phải được rà soát lại. Khi xuất bản vẫn kiểm quy chế, từng môn, SHA, nội dung và quyết định. So sánh revision và History ở bước cập nhật để tránh ghi đè rà soát đồng thời. Không thêm migration.
- Chart.js chỉ nhận JSON <=128000 ký tự, type và data. Line/bar dạng nhãn dùng 1–100 nhãn số hoặc chuỗi ngắn, mỗi dãy cùng độ dài. Line/scatter không có labels dùng 1–100 điểm x,y cho từng dãy, cho phép độ dài khác nhau. Tối đa 8 dãy, nhãn <=40, số hữu hạn trị tuyệt đối <=10⁹. Không nhận options, mã thực thi, kiểu hỗn hợp hay khóa tùy ý. SVG cố định, gốc tọa độ thực, nối theo thứ tự đầu vào. Đoạn mẫu không chứng minh đường cong liên tục. Giữ yêu cầu kiểm tra trực quan VISUAL. Dùng chung LessonPreview thay vì thêm thư viện.
- Tách route ở biên đã xác thực, có trạng thái tải và lỗi. ReviewPage nhập QuestionsPage nên cần tách cả hai để tránh kéo KaTeX vào trang đăng nhập. Giao diện vẫn cần tải mô-đun dùng chung khi mở bài lần đầu.

## Tệp đã thay đổi

| Đường dẫn | Mục đích |
|---|---|
| `.github/workflows/ci.yml` | P2 · CI, vòng đời cache và tải trang |
| `backend/src/TPAI.Module.ExamReadiness/Academic/AcademicCurriculumEndpoints.cs` | P0, P1-C/D · phân quyền và liên kết job |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs` | P1-B/C/E · phiên bản, duyệt và trích dẫn |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs` | P1-B/C/E · phiên bản, duyệt và trích dẫn |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs` | P1-B/C/E · phiên bản, duyệt và trích dẫn |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintHistory.cs` | P1-B/C/E · phiên bản, duyệt và trích dẫn |
| `backend/src/TPAI.Module.ExamReadiness/Academic/GenerationJobDrafts.cs` | P0, P1-C/D · phân quyền và liên kết job |
| `backend/src/TPAI.Module.ExamReadiness/Academic/LessonQuality.cs` | P1-A/E · biểu đồ, kiểm định |
| `backend/src/TPAI.Module.ExamReadiness/Academic/SourceStagingService.cs` | P0, P1-C/D · phân quyền và liên kết job |
| `backend/src/TPAI.Tests/BlueprintCitationSyncTests.cs` | Kiểm thử hồi quy backend và tích hợp |
| `backend/src/TPAI.Tests/GenerationJobDraftsTests.cs` | Kiểm thử hồi quy backend và tích hợp |
| `backend/src/TPAI.Tests/LessonQualityTests.cs` | Kiểm thử hồi quy backend và tích hợp |
| `backend/src/TPAI.Tests/MainFlow1AcademicTests.cs` | Kiểm thử hồi quy backend và tích hợp |
| `backend/src/TPAI.Tests/NativeDeepTutorTests.cs` | Kiểm thử hồi quy backend và tích hợp |
| `frontend/src/App.test.tsx` | P2 · CI, vòng đời cache và tải trang |
| `frontend/src/App.tsx` | P2 · CI, vòng đời cache và tải trang |
| `frontend/src/components/LessonFigure.tsx` | P1-A/E · biểu đồ, kiểm định |
| `frontend/src/components/LessonPreview.test.tsx` | P1-A/E · biểu đồ, kiểm định |
| `frontend/src/components/LessonPreview.tsx` | P1-D · đọc bài và kiểm định |
| `frontend/src/features/ai-studio/AiStudioPage.test.tsx` | P1-D · đọc bài và kiểm định |
| `frontend/src/features/ai-studio/AiStudioPage.tsx` | P1-D · đọc bài và kiểm định |
| `frontend/src/features/blueprint/BlueprintPage.test.tsx` | P2 · CI, vòng đời cache và tải trang |
| `frontend/src/features/blueprint/BlueprintPage.tsx` | P1-B/C/E · phiên bản, duyệt và trích dẫn |
| `frontend/src/features/curricula/CurriculaPage.tsx` | P1-D · đọc bài và kiểm định |
| `frontend/src/lib/format.ts` | P1-D · đọc bài và kiểm định |
| `frontend/vite.config.ts` | P2 · CI, vòng đời cache và tải trang |
| `docs/testing/deeptutor-stabilization-implementation.md` | Hồ sơ đánh giá |
| `docs/testing/deeptutor-stabilization-validation.md` | Hồ sơ đánh giá |
| `docs/testing/deeptutor-stabilization-review-packet.md` | Hồ sơ đánh giá |
| `docs/testing/deeptutor-stabilization-evidence.json` | Hồ sơ đánh giá |

## Commit triển khai

- 15079bef66bf451fee6f062dd7be3359ecef6e89 Enforce actor and target ownership for generation, sources and curriculum routes
- 957288b75d7c321acc2263ad845fee86925d60a0 Resolve original job snapshots and exact provenance, require fresh citation reviews after edits
- 2eeb0048f87e124481caa432765124fafe0bd8f9 Validate and render bounded XY series and share the structured lesson reader and audit UI
- fb8d10b63a6e58a1ad1994c940061ab6f3913e10 Split reading routes, isolate session caches and run deterministic Vitest checks in CI
- e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8 Isolate co-authored drafts and exercise PDF to publication with SQL and a mock provider

## Rủi ro còn lại

- LIVE_E2E chưa thực hiện. Kiểm tra danh mục mô hình không chứng minh sinh bài hay embedding thành công.
- Khóa tạo manifest trong một tiến trình. Chưa có bằng chứng loại trừ mọi cuộc đua giữa nhiều tiến trình hay hai worker cùng gọi nhà cung cấp.
- Manifest cũ không có khóa job trong bài Blueprint chỉ đối chiếu được theo hồ sơ, sách, tập trang và lần đầu xuất hiện. Trường hợp thiếu định danh bắt buộc trả rỗng.
- Bản lịch sử luôn chỉ đọc và mang trạng thái DRAFT. Trạng thái lưu thật được xem ở chương trình. Không sửa hồi tố lịch sử hoặc quyết định cũ.
- Bộ dựng biểu đồ từ chối tùy chọn và định dạng ngoài danh sách cho phép. Chưa đánh giá mọi biến thể từ nhà cung cấp.
- Thời gian Vitest phụ thuộc tải máy. Ba lần chạy không bảo đảm hết mọi lỗi thời gian.

## Tích hợp checkout chính

- Nhánh sửa lỗi trong checkout chính là `codex/deeptutor-page-recovery`. SHA trước tích hợp `19b9a6bb6e47d0b6604d8fc706c4a60f785434c6`, SHA sau fast-forward `bc4018dd81283fb5abaa26419e0f694125179b62`.
- SHA mã cuối cùng chạy test là `e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8`. So sánh `e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8..bc4018dd81283fb5abaa26419e0f694125179b62` xác nhận commit `bc4018dd81283fb5abaa26419e0f694125179b62` chỉ thêm bốn tệp báo cáo, vì vậy phần mã được kiểm chứng giữ nguyên.
- Base GitHub `main` là `676b5153ee2827b25b4e94f6c4c4b18dcbb7a864`. PR hiện có [#5](https://github.com/Chau165/TelentPrepAI_Test/pull/5) vẫn là đích đánh giá, ở trạng thái draft cho review độc lập. Không có merge vào `main`.
- Nhánh sao lưu `codex/backup-pre-deeptutor-stabilization-integration` vẫn trỏ tới `19b9a6bb6e47d0b6604d8fc706c4a60f785434c6`. Các tệp bẩn không liên quan được giữ nguyên. Worktree chính và staging còn nguyên; worktree Quality vẫn hiện diện nhưng Git đánh dấu prunable.
- GitHub Actions run 50492192425 trên SHA 6780c995949e87d8c98e9f85ce73dc56830d2379 đạt cả hai job. Chi tiết tại https://github.com/Chau165/TelentPrepAI_Test/actions/runs/50492192425. Mã chạy test vẫn là e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8; SHA này chỉ chứa báo cáo.
