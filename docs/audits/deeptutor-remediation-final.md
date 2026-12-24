# Khắc phục kiểm định học liệu DeepTutor

## Kết luận ngày 24/12/2026

**Cho phép thử tương tác nội bộ, không tính điểm. Chặn tự động phê duyệt và triển khai cho học sinh.** Hai bản xuất đều ready về kỹ thuật. Kiểm tra ngoại tuyến chuyển cả hai sang BLOCKED. Không thay đổi ZIP và PDF đầu vào. Không gọi mô hình, không gửi PDF ra ngoài, không thay đổi cơ sở dữ liệu, không xuất bản hoặc đẩy mã.

|Tập|Câu|Sai xác định|Chờ duyệt|Neo trên khối|Câu có bằng chứng riêng đạt chuẩn|Mục bắt buộc đủ đối chiếu|
|---|---:|---:|---:|---:|---:|---:|
|Toán|23|3|20|37/40|0/23|0/6|
|Vật lí|20|0|20|10/36|0/20|4/10|

Mỗi môn có ba nhóm mục tiêu bắt buộc. Bài tập, đáp số, đơn vị và ví dụ đổi điện năng 60 W được chọn làm tiêu chí hồi quy. Cả sáu nhóm mục tiêu chưa xác minh đầy đủ. Bản kiểm kê chọn lọc còn lưu định nghĩa, ví dụ và hình minh họa. Mức tương đương chỉ có giá trị cho nội dung đã kiểm tra trong ZIP đúng SHA, không cấp quyền xuất bản.

## Bằng chứng và nguyên nhân

Xem [đường cơ sở](deeptutor-remediation-baseline.md) và [sổ lỗi](deeptutor-remediation-ledger.json). Tên tệp và dòng dưới đây dùng cây làm việc hiện tại, trừ khi ghi rõ HEAD cũ.

1. Trong vendor/deeptutor/deeptutor/book, blocks/quiz.py:70 từng chỉ cần danh sách không rỗng sau khi lọc lỗi. integrity.py:106,137 kiểm tra từng câu, mã, số lượng và đáp án. Các câu trắc nghiệm, nhiều lựa chọn, điền khuyết, số, đúng sai, khái niệm, ghép cặp, ngắn và tự luận có quy tắc riêng. Sai hoặc thiếu làm hỏng cả khối, dùng lại blocks/base.py:47 và compiler.py:332 để thử lại có giới hạn, mặc định thêm một lần. engine.py:1724 rà lại trang khi kết thúc, tách compilation_status và academic_status. READY vẫn là tín hiệu kết thúc kỹ thuật kể cả trang lỗi. Dữ liệu cũ chưa qua bước này vẫn cần kiểm tra ở nơi tiêu thụ.
2. integrity.py:65 dùng phân số chính xác cho một số mẫu biệt thức, định luật Ohm, điện trở song song và điện năng. Bộ kiểm tra bậc đa thức chuyển vế, bộ kiểm tra hệ thế từng cặp vào cả hai phương trình. Phạm vi hữu hạn, không dùng eval. Khóa đúng hình thức vẫn cần duyệt. Các dạng ngoài mẫu, lời giải tự do, phương trình tổng quát và mâu thuẫn tinh tế chưa được chứng minh. Không cấp VERIFIED từ tự nhận xét của mô hình.
3. Trong backend/src/TPAI.Module.ExamReadiness/Academic, BlueprintFlow.cs:252 ghi quyết định người quản lý và lịch sử riêng. BlueprintBook.cs:56,140 giữ MachineResult, hạ nhãn VERIFIED cũ thiếu chứng cứ và không tạo lịch sử ngoại lệ giả. BlueprintPublicationPolicy.cs:102–149 cùng BlueprintApply.cs:31,64 kiểm tra ở lần duyệt và khi xuất bản. SUPPORTED đơn lẻ không mở khóa. Ngoại lệ HUMAN_EXCEPTION chỉ dành cho NOT_RUN có người duyệt, thời điểm, nguồn, trang, trích đoạn, ghi chú và lịch sử khớp. INCORRECT không thể vượt qua bằng ngoại lệ này. LessonQuality.cs:34 chặn toàn bộ quiz chưa có chứng nhận từng câu, kể cả khi tắt cờ provenance. Điều này đồng thời chặn quiz hợp lệ hiện chưa có kênh cấp chứng nhận. Giao diện features/blueprint/BlueprintPage.tsx:327,1346 yêu cầu thao tác riêng. Dữ liệu ở History và ContentJson, không cần thêm bảng. Chưa có đường tự động nhận kết quả PASS độc lập từ Python vào .NET. Ngoại lệ là quyết định quản lý, không phải bằng chứng máy.
4. SourceCoverageManifest.cs:149,243,344 nhận diện mục tiêu, đánh dấu cắt ngắn và đánh giá lại khối sau sửa. RequireCoverage kiểm tra mã nguồn, sách, băm, phiên bản, mục bắt buộc và loại trừ có kiểm toán. Bản đối chiếu ngoại tuyến có thể nhận ra biến thể đúng trong khi cổng .NET vẫn chỉ nhận COVERED hoặc loại trừ có lý do. Không dùng kết quả ngoại tuyến để sửa lịch sử. Nhận diện dựa vào tiêu đề và dòng PDF có thể bỏ sót mục tiêu dạng bảng, công thức xuống dòng và đáp án tách trang. Chưa đảm bảo mọi PDF đều có danh mục đầy đủ.
5. LessonBlock.cs:19 và BookContentExtractor.cs:87 hợp nhất ba bí danh neo theo cấp. BlueprintBook.cs:182,216 không dùng chồng lấn vài từ để chứng minh toàn bộ câu. integrity.py:145 yêu cầu trích nguyên văn khớp tài liệu, trang, KB, chunk, phạm vi và SHA. Một số chunk dùng chung đường dẫn nên không coi định danh trùng là bằng chứng. Trong *-claims.json mỗi câu hỏi là một đơn vị, khối khác được xét gộp. Không đếm đồ thị điều hướng vào nội dung bắt buộc. Tỷ lệ xác minh trên khối văn bản, phần bài, ghi chú, hình, tương tác và thẻ lần lượt là 0/4, 0/9, 0/7, 0/5, 0/4, 0/5 với Toán và 0/2, 0/10, 0/6, 0/5, 0/4, 0/4 với Vật lí. Đây là tiêu chuẩn đối chiếu nghiêm ngặt. Chưa tách mọi mệnh đề trong một đoạn hoặc suy ra nguồn AI chỉ từ thiếu neo.
6. agents/spine_synthesizer.py:332,361,640,688 không còn xóa cạnh cứng để phá vòng. Giải tên khớp duy nhất hoặc ID, chặn tự trỏ, đích thiếu, trùng tên, quan hệ lạ và chu trình. Giữ quan hệ mềm ở dependency_evidence, lưu prerequisite_ids, sắp thứ tự ổn định theo cạnh nguồn trước đích. Việc gán khái niệm chưa được chương nào nhận vẫn dùng tương đồng từ cũ. Hai ZIP không có vi phạm thứ tự cạnh đã khai báo. Chưa chứng minh đủ mọi tiên quyết cần thiết hoặc mọi thao tác đổi thứ tự sau biên dịch.
7. frontend/src/components/LessonPreview.tsx:113 giữ kết xuất Markdown, KaTeX không tin cậy và hình theo danh sách cho phép hiện có. Đã ẩn đáp án, chẩn đoán quiz và mã HTML. frontend/integrity.html và src/IntegrityPreview.tsx đọc JSON phiên bản 1 cục bộ, không cần tài khoản. Chỉ dùng hai bài do người triển khai đối chiếu với PDF để luyện tập, không ghi điểm. Lưu trạng thái đúng/sai trong phiên, không lưu câu nhập, không gửi đo lường. Trình đọc vendored web/app/(workspace)/learning/books/components/blocks/BlockRenderer.tsx:161,190 chuyển quiz và HTML sang nội dung tĩnh. Chưa xây dựng riêng ứng dụng web vendored hoặc xác minh tất cả luồng chấm điểm ngoài trình đọc. API record_quiz_attempt vẫn nhận is_correct cho tiến độ, không dùng làm bằng chứng học thuật.

## Đối chiếu PDF

- Toán trang 6. A cho 8, 0, 8 và A(2,8) thuộc đồ thị. B cho nghiệm 2, 5, tổng 7, tích 10, bình phương hiệu 9. C cho 60 và 30 nghìn đồng. Không thấy bộ yêu cầu tương ứng trong nội dung đã kiểm tra. Không lấy bài chung chủ đề thay cho bài gốc.
- Vật lí. A ở pg_00cd4a15b4 khối 6 câu 2 cho 2 A. B ở pg_f7a1085612 khối 3 cho 8 V. C ở pg_ac597c87a7 khối 5 câu 4 có 15 Ω và 2 A nhưng chỉ hỏi dòng điện. D cùng khối câu 3 cho 4 Ω. F ở pg_744817682a khối 5 câu 2 cho 24 W. E cần 0,3 kWh và 1 080 000 J. Ví dụ 5 cần 0,12 kWh và 432 000 J. Cả hai phép đổi chưa được bao phủ.
- scripts/audit_integrity.py ghi đường dẫn, hàm băm, metadata có sẵn, chỉ số chunk khớp nguyên văn, vị trí trang, khối và câu. Không có mã mô hình trong manifest. Khi thiếu liên kết, danh sách rỗng. scripts/check_integrity_exports.py so sánh đủ 43 câu với bản xem trước và kiểm tra kết quả kỳ vọng. Các tệp preview là bản trích ngoại tuyến có cảnh báo, vẫn chứa khóa gốc để điều tra. Không phát cho học sinh.

## Kiểm thử và giới hạn

|Lệnh hoặc phạm vi|Kết quả cuối|
|---|---|
|pytest tests/book và 11 tệp tests/api/test_book_*.py|382 đạt, 2 cảnh báo. Khi thoát còn tác vụ thu hồi bộ nhớ chưa hoàn tất.|
|dotnet test backend/src/TPAI.Tests --no-restore -m:1|277 đạt, 9 bỏ qua do điều kiện SQL, gồm 6 đồng bộ trích dẫn, 1 tiên quyết, 1 Main Flow và 1 đọc thử|
|npm test -- --config P:/TPAI-integrity-d7bc59d/slow.config.mjs|135 đạt trên 13 tệp. Giữ cấu hình gốc, thêm thời gian chờ 30 giây cho ca và 10 giây cho truy vấn UI. Lần mặc định có 5 lỗi chờ.|
|npm run build trong frontend|Thành công|
|node --test vendor/deeptutor/tests/book-render-safety.test.mjs|2/2 kiểm tra tĩnh. Chuyển mã TypeScript riêng BlockRenderer không có lỗi cú pháp.|
|Playwright Chromium, 1100 px cho Toán, 390 px cho Vật lí|11 trang, nhập sai/đúng, Enter, làm lại, kiểm tra tràn ngang và yêu cầu mạng ngoài đều đạt. Chưa kiểm chứng chính xác mọi hình mạch điện, tương tác cảm ứng thật hoặc hành trình qua SQL.|
|python vendor/deeptutor/scripts/check_integrity_exports.py P:/TPAI-integrity-d7bc59d/result|Cả hai đạt. Không đo độ phủ dòng mã.|

Đã chạy kiểm thử thất bại trước các sửa chính. Một số ca cấu trúc ban đầu thất bại do thiếu hàm mới. Các kiểm thử cũ cho phép xóa cạnh hoặc duyệt NOT_RUN được chuyển sang kỳ vọng mới và dữ liệu ngoại lệ rõ ràng. Không phải mọi thay đổi phụ đều có lần chạy đỏ riêng. Lượt Python toàn dự án dừng ở khoảng 4% vì thiếu bộ nhớ, đã hiện lỗi chưa phân loại. Lượt API với thư mục trống thiếu agents.yaml, sau đó dùng thư mục thử nghiệm đã khởi tạo. Cài tách biệt pytest 8.3.5, pytest-asyncio 0.25.3, pytest-timeout 2.3.1 và Playwright 1.61.1 trong P:/TPAI-integrity-d7bc59d. Không chỉnh môi trường dùng chung.

Sinh sách trực tiếp **NOT_RUN** vì chưa xác nhận mô hình được phép nhận PDF. Không có kết quả chất lượng sau sinh mới. Không chạy migration, không mở PR. Bước tiếp theo là tích hợp bằng chứng từng câu và danh mục gốc có xác nhận vào luồng duyệt, kiểm thử với cơ sở dữ liệu dùng một lần, sau đó sinh lại trong môi trường mô hình được phê chuẩn. Trước đó giữ cả hai sách ở trạng thái chặn.

Để xem thử, chạy npm run dev trong frontend, mở /integrity.html và chọn một tệp *-preview.json trong thư mục result. Để tái lập, chạy python vendor/deeptutor/scripts/audit_integrity.py PDF ZIP THƯ_MỤC cho từng cặp theo đường dẫn trong *-before-after.json, rồi chạy check_integrity_exports.py với thư mục đó. Danh sách tệp thay đổi trong changed-files.txt của gói bằng chứng.
