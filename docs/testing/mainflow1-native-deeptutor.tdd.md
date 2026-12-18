# Luồng 1 · Tiếp tục biên soạn từ sách DeepTutor đã có

Tình huống lấy từ tác vụ thất bại ở bước SPINE_CONFIRMED. Người biên soạn cần nhận lại bản nháp từ PDF đã lập chỉ mục, giữ nguyên sách, trang và nguồn để duyệt.

## Kiểm thử hồi quy

Chạy từ thư mục gốc với .NET và các gói đã khôi phục.

```powershell
dotnet test backend/src/TPAI.Tests -c Release --no-restore -m:1 -p:UseSharedCompilation=false --filter FullyQualifiedName~NativeDeepTutorTests
```

| Phạm vi | Kết quả | Bằng chứng |
|---|---|---|
| Trước sửa | 3 ca lỗi tại bab4f0f, mở rộng thành 6 ca lỗi tại 20c1545 | Trang hợp lệ thiếu trường taxonomy. HTTP 503 khi đọc trang còn có thể kích hoạt biên soạn lại. |
| HTTP mô phỏng qua DeepTutorClient và Generate | 6/6 đạt | Thiếu mục tiêu, sai kho, sai trang, thiếu trích đoạn, mục tiêu ngoài chương, HTTP 503. Sau khi khắc phục, dùng cùng tác vụ, một lần tạo sách, hai lần xác nhận tổng cộng, không biên soạn lại. |
| BlueprintTests, BlueprintPublicationPolicyTests và Gate3DeepTutorTests.BookContent | 16/16 đạt | Kiểm tra trích xuất, khóa bài, quan hệ tiên quyết, định danh, duyệt trích dẫn và điều kiện xuất bản. |
| DeepTutor cục bộ, kiểm thử tạm LocalResumeProbe.RealResume | 1/1 đạt sau sửa, trước sửa lỗi taxonomy | Đọc đúng bốn trang, 12 đề xuất, trích dẫn UNVERIFIED, bản sao tác vụ chuyển COMPLETED. |

## Phạm vi kiểm chứng thật

Đã sao chép riêng PDF và hai bản ghi trạng thái nguồn, tác vụ vào vùng tạm. Gọi BlueprintBook.Generate với môn Toán, lớp 9, phiên bản 0 qua DeepTutorClient thật trên cổng 8001. Chỉ cho phép GET và đăng nhập. Đối chiếu mã sách, thứ tự trang, SHA-256 nguồn, nội dung, trích dẫn và số kỹ năng. Không ghi SQL, không sửa tác vụ gốc, không gọi mô hình sinh lại trang. Chưa thử luồng trình duyệt, tạo sách từ đầu hoặc lưu phiên bản vào cơ sở dữ liệu.

Đã kiểm tra lại từ bản trích Git 366d2ca với kiểm thử tạm bổ sung. Chạy dotnet vstest trên TPAI.Tests.dll bản Release với bộ thu Code Coverage định dạng Cobertura, chỉ chọn các nhóm trên. Trong hai tệp nghiệp vụ, 33/38 dòng thực thi thuộc phần thêm hoặc thay đổi đã chạy (86,8%). Chưa phủ nhánh sai chủ tác vụ hoặc kho trong bản ghi, sai sách ở cấu trúc, đổi danh sách trang, chuyển tiếp taxonomy có sẵn trong bộ chuyển đổi và giữ danh sách kỹ năng khi viết lại một bài.

Miền lấy từ môn học đã cấu hình, chủ đề từ tên chương. Mỗi kỹ năng đề xuất giữ nguyên câu mục tiêu của trang nếu có trong chương và có trích đoạn từ đúng kho. Đây là kiểm tra nguồn và cấu trúc. Người duyệt vẫn phải đánh giá nội dung và sự phù hợp của từng kỹ năng với tài liệu.
