# Hướng dẫn thành viên nhóm

1. Cài Git, .NET 8 SDK, Node.js, Python 3.11 và LocalDB/SQL Server cục bộ; tạo
   database riêng có hậu tố `_Local`, `_Test`, `_Scratch` hoặc `_Disposable`.
   Không dùng database populated/review.
2. Clone `https://github.com/Chau165/TelentPrepAI_Test.git`; DeepTutor đã được
   vendored, không cần `git submodule`.
3. Copy `.env.example` thành `.env.local`; tự đặt SQL connection, mật khẩu
   và API key 9Router riêng. Không gửi
   file secrets qua chat hoặc commit.
4. Cài Ollama riêng hoặc đặt `OLLAMA_MODELS` trỏ đến model store sẵn có; bootstrap không tải binary/model nếu không được yêu cầu rõ.
5. Kiểm tra schema baseline SQL Server được nhóm phê duyệt. Hiện repository
    chưa phát hành DDL baseline đầy đủ; không bật migration 003 trước khi có
   baseline hợp lệ. Không có baseline và account được provision thì ứng dụng
   Manager chưa thể đăng nhập/chạy đầy đủ; API-only development có thể đặt
   `Database__Required=false` một cách tường minh.
6. Smoke DB mặc định không kết nối database. Read-only smoke xác nhận catalog
   LocalDB `_Test` rỗng, rồi chỉ biên dịch truy vấn model; nó không đọc bảng
   nghiệp vụ. Dùng `ApplicationIntent=ReadOnly`; không dùng baseline populated.
   CRUD smoke riêng biệt có tính phá hủy. Chạy `scripts/doctor-local.ps1`, sau đó
   `scripts/bootstrap-local.ps1`.
7. Điền URL DeepTutor, Ollama và 9Router được cấp trong `.env.local`; endpoint
   ngoài máy cục bộ phải dùng HTTPS. Provision roles và manager ban đầu theo quy
   trình được duyệt. Bootstrap chỉ ghi cấu hình DeepTutor vào runtime home mới
   thuộc checkout và giữ nguyên home đã tồn tại. Cài Ollama model chỉ khi được phép.
   Runtime/model/knowledge base không nằm trên GitHub.
8. Chạy `scripts/start-local.ps1`; xác minh API `/health`, `/ready`, DeepTutor
   health, Ollama model và 9Router model bằng credentials của chính bạn.
9. Chạy `scripts/test-local.ps1`; dừng bằng `scripts/stop-local.ps1`.

Checkout cung cấp source TalentPrep, migration SQL Server additive, DeepTutor source,
docs và scripts. Nó không cung cấp SQL Server, dữ liệu thật, baseline ban đầu
chưa được duyệt, tài khoản 9Router, Ollama binary/model, DeepTutor
Knowledge Base hay uploaded documents.
