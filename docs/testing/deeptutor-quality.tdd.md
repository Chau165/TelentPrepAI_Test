# Kiểm định nội dung DeepTutor trong Main Flow 1

Nhánh `codex/deeptutor-quality` dựa trên `origin/main` tại `d5f5553d91eb56719c8ec4efaa50db4d415e3ec0`. Đối chiếu theo đặc tả TalentPrep_DeepTutor_Quality_Upgrade_Codex.md và PDF Toán 9 do người dùng cung cấp. Không đưa PDF, khóa truy cập hoặc sách nội bộ vào Git. Đã dùng CodeGraph ở backend/src của cây gốc để lần đường gọi và kiểm tra lại trên worktree riêng vì cây gốc đang có sửa đổi.

## Hành trình và nguyên nhân

Quản lý học thuật cần đọc hình và công thức ở bước 4, so sánh phiên bản, sửa một khối, kiểm tra bằng chứng rồi duyệt và xuất bản riêng ở bước 5.

- `BookContentExtractor.CollectBody` duyệt đệ quy vào `code.content`. Hai ca tối giản tái hiện nguyên JSON Chart.js và script trong BodyText. Kiểm tra độ dài có thể tính cả mã.
- `BlueprintBook.Generate`, `BlueprintApply.Commit` và đường tạo giáo trình cũ lưu văn bản, làm mất liên kết giữa loại khối, payload và bằng chứng. Step 4 và Curriculum chỉ chuyển body cho MathPreview.
- `PageTaxonomy` có thể lấy mục tiêu làm tên kỹ năng. Trạng thái ready không xác nhận kiến thức. Trong vendor, _rag_helpers có thể trả rỗng và section._fallback_outline dùng tiếng Anh cho ngôn ngữ khác zh. Chưa có trace để kết luận nhánh này đã chạy trong sách thực tế.
- Giữ nguyên DeepTutor v1.7.7, không sửa mã Python hoặc prompt vendor. Chỉ thay ý định tạo sách từ TalentPrep. Không thêm Builder hoặc Student Viewer.

## Hợp đồng và kiểm soát

- Giữ ContentType TEXT để tương thích. ContentJson phiên bản 1 có title, body, blocks, sourceAnchors, provenance và quality. Blueprint lưu thêm kb, coverage, originalTaxonomy và resolution. Mỗi khối có id, type, status, title, payload, sourceAnchors, text, error và editedText. Các trường gốc kind, kb_name, ref, snippet được giữ trong anchor. Liên kết tệp dùng sourceId, sha256, book, page của bài. ID trang AI không phải số trang PDF.
- Mỗi trang tối đa 100 khối, 512.000 ký tự JSON khối, mỗi khối 128.000 ký tự. Lịch sử giữ nguyên mảng phiên bản, chỉ lưu khối giống hệt một lần trong cùng tài liệu JSON. BlueprintHistory mở rộng SnapshotIndex khi đọc. Giới hạn ghi 16 triệu ký tự. Không cần migration mới. Trình đọc cũ ngoài ứng dụng đọc History trực tiếp sẽ cần hiểu tham chiếu này. Không thể khôi phục payload vốn đã mất ở bản body cũ.
- Chỉ lấy lời giảng từ các trường cho phép. Quản lý sửa từng khối văn bản bằng lớp nội dung riêng, giữ payload gốc. Sửa khối section thay phần lời giảng hiển thị của toàn khối. Trích dẫn liên kết qua snippet/ref bị đặt lại, thay metadata bài đặt lại toàn bộ. Khóa bài giữ nguyên nội dung. Sửa bằng AI chỉ theo yêu cầu cho một bài chưa khóa, chưa có quyết định trích dẫn hay giải trình. Tối đa 3 trang cho đề xuất và 1–3 lần thử cùng khóa job theo AcademicStaging__MaxRepairAttempts. Đổi yêu cầu hoặc phiên bản tạo khóa khác. Không có vòng tự động gọi lại mô hình để sửa mọi lỗi.
- BLOCKER buộc sửa trước khi duyệt hoặc xuất bản. REVIEW cần người quản lý lưu giải trình riêng trong phiên bản, kèm người và thời gian từ máy chủ. INFO chỉ cung cấp bối cảnh. Trạng thái BLOCKED, NEEDS_REVIEW, PASS phản ánh bộ quy tắc. Giải trình không làm thay đổi trạng thái bằng chứng. VERIFIED và ACCEPTED_UNRESOLVED vẫn chịu quy tắc trích dẫn riêng. API giáo trình cũ chặn lỗi trọng yếu và từ chối thao tác trên hồ sơ thuộc Blueprint. Đường cũ chưa có đầy đủ quy trình giải trình của Blueprint.
- PdfPig đọc tối đa 150 trang, 40.000 ký tự mỗi trang. Đối chiếu sau chuẩn hóa hoa thường và khoảng trắng. AcademicStaging__MinimumEvidenceLength mặc định 16, giới hạn 16–200. Chỉ gắn trang cho đoạn đúng KB, có trong khối và duy nhất trong PDF. SOURCE_DERIVED chỉ xác nhận phần trùng văn bản. AI_ENRICHMENT phụ thuộc nhãn rõ ràng. UNSUPPORTED cần rà soát. Tài liệu tự biên soạn không được coi là văn bản tuyển sinh chính thức.
- Ma trận dò tiêu đề mục, ví dụ, mục tiêu, bài tập theo mẫu tiếng Việt, tối đa 80 mục. COVERED là trùng đoạn đã trích, PARTIAL là trùng cụm, MISSING là chưa tìm được, NOT_VERIFIABLE là thiếu dữ liệu đối chiếu. Không có OCR hoặc chứng minh tương đương ngữ nghĩa. Phải kiểm tra thủ công khi trích xuất thiếu, đổi cách viết hoặc công thức bị tách dòng.
- Hai màn hình dùng chung LessonPreview cho Markdown, GFM, KaTeX, section, callout, quiz, flash_cards và code. LessonFigure dựng lại SVG tĩnh theo danh sách cho phép, biểu đồ line/bar từ số hữu hạn, sơ đồ Mermaid cạnh đơn dạng danh sách mũi tên. Không hỗ trợ toàn bộ cú pháp hoặc tùy chọn Chart.js. HTML tương tác bị tắt, không iframe, không chạy JS. Lỗi và khối lạ dùng thông báo, dữ liệu kỹ thuật chỉ mở khi chủ động xem chi tiết. Nhận diện mã trong văn bản cũ theo mẫu nên có thể ẩn cả đoạn trộn lời giảng với mã hoặc bỏ sót cú pháp lạ.

## Bằng chứng TDD và nghiệm thu

Các mốc đỏ trên nhánh gồm 405a76e (2 lỗi lộ mã và 1 lỗi giao diện), 478414e (sửa khối), d7bacc7 (lịch sử), 69e91fe (toán và LaTeX), fc35665 (KB và ngôn ngữ). Mốc xanh 47e1238.

| Kiểm tra | Kết quả và giới hạn |
|---|---|
| `dotnet test backend/src/TPAI.Tests --no-restore --filter FullyQualifiedName~LessonQualityTests` và các lần chạy toàn bộ | 39 ca mới. Có kiểm tra giữ khối khi đồng bộ trích dẫn, từ chối sửa mã khối, lưu lịch sử, khóa và giải trình. |
| `dotnet test backend/src/TPAI.Tests --no-restore --filter FullyQualifiedName~PageRecoveryTests` | 11/11 sau khi hỗ trợ payload.text thiếu type. Lần đầu chạy rộng phát hiện 7 lỗi hồi quy. |
| `dotnet test backend/TalentPrepAI.sln --no-restore` | 103 đạt, 4 bỏ qua, 0 lỗi. Đặt TPAI_QUALITY_PDF tới PDF gốc để chạy kiểm tra thật. Không đặt biến thì dùng dữ liệu tổng hợp. |
| `dotnet test backend/src/TPAI.Tests --no-build --collect:"XPlat Code Coverage"` với test adapter coverlet.collector 6.0.2 cục bộ | 314/334 dòng phân biệt trên 5 tệp C# mới, 94,0%. Không đại diện toàn bộ backend. |
| `npm ci --ignore-scripts --no-fund --no-audit`, `npm test`, `npm run build` trong frontend | 35/35, build đạt. Bundle JS 895,42 kB, gzip 262,74 kB. Vite cảnh báo vượt 500 kB. |
| `npm test -- --coverage --coverage.include=src/components/LessonPreview.tsx --coverage.include=src/components/LessonFigure.tsx` | Dùng @vitest/coverage-v8 4.1.12 tạm thời. Dòng 96/98, nhánh 123/143. |
| Chromium headless qua Playwright, trang thử Vite cục bộ | Rộng 375 px, đủ 5 điểm, KaTeX hiển thị, Tab và Enter mở chi tiết, không tải ngoài, không iframe hoặc chạy script thử. Chỉ kiểm tra thành phần, chưa đăng nhập chạy đủ 5 bước. |
| sqlcmd trên LocalDB riêng với các bảng nền tối thiểu | 004 và 005 chạy thành công. CSDL thử QualityTest_63e33687c2974240bc4708ff63a541bf được giữ lại. Chưa chạy SQL CRUD, đọc catalog và 2 ca xuất bản nhiều môn/rollback do thiếu lược đồ SQL Server đầy đủ được cô lập. Không dùng DB hiện có. |

### Kết quả học thuật

Đọc được 7 trang PDF. Trang 3 kiểm tra bảng y = 0,5x², M(2,2) thuộc và N(2,3) không thuộc. Trang 4 kiểm tra nghiệm 2 và 3, dấu của biệt thức và cảnh báo thiếu điều kiện Vi-ét. Trang 5 xác nhận cặp 15 và 5 nghìn đồng. Ví dụ sai ngoài PDF cho 5×9+3×3 = 54 khác 51 nên bị chặn, kể cả khi có lời đính chính tiếp sau. Trang 6 bộ đọc thực nhận diện ba bài A/B/C về hàm số, phương trình và giá vé. Cả ba được ghi MISSING ở bài thử không chứa chúng. Không kết luận về độ phủ của sách AI thật. Kỹ năng ghi metadata bị chặn.

Đạt trong phạm vi kiểm thử đối với trích xuất, hiển thị an toàn các mẫu, lưu khối, kiểm tra toán theo mẫu, phân loại sai rõ ràng, truy nguồn và tương thích dữ liệu cũ. Đạt một phần đối với chất lượng học thuật toàn bài, độ phủ nguồn và kiểm soát phát hành đầu cuối. Bộ kiểm tra không phải hệ đại số tổng quát. Một số lỗi định dạng chỉ được phát hiện khi hiển thị. Chưa kiểm chứng sinh sách qua dịch vụ thật, chất lượng mô hình sau đổi prompt, SQL đầy đủ và toàn bộ luồng có xác thực.

## Tệp liên quan

- Trong backend/src/TPAI.Module.ExamReadiness/Academic có AcademicCurriculumEndpoints.cs, AcademicOptions.cs, BlueprintApply.cs, BlueprintBook.cs, BlueprintFlow.cs, BlueprintHistory.cs, BookContentExtractor.cs, GradeNineMath.cs, LessonBlock.cs, LessonQuality.cs, SourceCoverage.cs và SourceStagingService.cs. Dự án TPAI.Module.ExamReadiness.csproj thêm PdfPig.
- Frontend có package.json, package-lock.json, components/LessonFigure.tsx, LessonPreview.tsx, LessonPreview.css và hai trang BlueprintPage.tsx, CurriculaPage.tsx dưới src/features.
- Kiểm thử tại backend/src/TPAI.Tests/LessonQualityTests.cs, frontend/src/components/LessonPreview.test.tsx và frontend/src/features/blueprint/BlueprintPage.test.tsx.
