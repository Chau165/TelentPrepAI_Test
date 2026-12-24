# Đối chiếu trước sửa · DeepTutor

Nhánh `codex/blueprint-academic-validation-fixes-20261223`, HEAD `d7bc59d2a8bb325d30f8a71d9dd950667471a22e`. Không thay đổi appsettings.json, tệp công việc cũ hoặc bốn đầu vào. Kết quả chi tiết nằm ở P:/TPAI-integrity-d7bc59d/result. Chỉ số mảng tính từ 0, trang PDF tính từ 1.

|Đầu vào|SHA-256|
|---|---|
|Toán, 7 trang|f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2|
|bk_5c64e74420|dd437b9a835a98b040f31f7896a024e14633a2b462985e84906c2ef698028d19|
|Vật lí, 6 trang|d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18|
|bk_e8de4c4790|87ebd8201223c26a12020e53db8239030788ccbb1d33a66c94348a00632a6f66|

Hai manifest ghi ready. Mỗi mã khớp spine và tên thư mục xuất. Hai PDF khớp byte với đặc tả dù tên tải xuống không có hậu tố. Chưa có bằng chứng trong manifest ràng buộc SHA PDF với KB tại thời điểm sinh. Kiểm tra cục bộ tên KB, trích đoạn, chỉ số chunk và mã sách chỉ phục vụ đối chiếu. Không suy đoán phiên bản mô hình.

## Bằng chứng

- Toán, pages/pg_5a6fc801e7.json#/blocks/5/payload/questions/2, q_3. Câu mở đầu [Generation failed], cả đáp án và giải thích là N/A. Cùng mảng, phần tử 0, q_1. A là 2x²−3x+1=0 và D là 2x²−3x+1=1. Chuyển vế D được 2x²−3x=0. Cả hai đều bậc hai.
- Toán, pages/pg_e8131c7c61.json#/blocks/5/payload/questions/0, q_1. Khóa B cho (5,4) dẫn tới 13 và 14. C cho (6,4) dẫn tới 14 và 16. Giải thích bác B nhưng kết luận sai rằng không có nghiệm đúng.
- Toán trang 6. Không tìm được bản bài A, B, C đủ dữ kiện và yêu cầu. Có bài vé khác và hệ vở/bút khác. Hệ 2x+3y=210, 3x+2y=240 cho x=60, y=30 nghìn đồng. Hệ 2x+3y=21000, 4x+y=23000 không tương đương.
- Vật lí trang 2–5. Các bài A, B, D, F có bản tương đương theo đối chiếu riêng từng vị trí. C chỉ hỏi I dù lời giải tính cả điện trở. Có nhắc điện năng nhưng không tìm thấy yêu cầu đổi đồng thời kWh và J của E và ví dụ 5.
- Hiện diện neo Toán 37/40 khối và Vật lí 10/36. Không câu nào trong 43 câu có neo riêng đáp ứng hợp đồng kiểm chứng. Mọi danh sách prerequisites trống nhưng đồ thị có 1 và 3 cạnh cứng, đều đúng thứ tự trong hai bản xuất. Xóa cạnh khi gặp chu trình tái hiện bằng kiểm thử nhân tạo.
- BlueprintFlow.cs:252 và BlueprintBook.cs:200 tại HEAD cũ gán VERIFIED từ SUPPORTED. BlueprintPublicationPolicy.cs:105,126 chấp nhận NOT_RUN và trạng thái rỗng. Kiểm thử cũ còn yêu cầu lối đi này. LessonPreview.tsx:124–129 đã có xử lý hình, tắt HTML, nhưng hiển thị khóa đáp án chưa xác minh.

Các tệp *-questions.json chứa đủ nội dung từng câu, *-matrix.json ghi nguyên văn trang, đáp án và liên kết tìm thấy. MISSING chỉ nói về tập đối chiếu và phương pháp đã dùng. Không có kết luận rằng nội dung thiếu ở mọi phiên bản hoặc KB không lưu nội dung.
