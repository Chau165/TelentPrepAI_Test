# TDD và kiểm thử phục hồi mục tiêu DeepTutor

## Phạm vi

Kiểm tra hợp đồng DeepTutor v1.7.7, hành vi khi thiếu mục tiêu, chặn duyệt, phục hồi lỗi tạm thời, tiếp tục checkpoint và rà metadata trên generation job/sách hiện có. Fixture chỉ lưu metadata đã khử nội dung.

## Tái hiện trước khi sửa

Đã thêm kiểm thử `Incident_empty_objectives_keep_content_as_blocked_review_draft` trước khi thay đổi logic. Fixture HTTP trả `learning_objectives: []` ở chapter và page, trong khi các khối nội dung đã sẵn sàng.

Kết quả đỏ trước sửa

```text
Failed at BlueprintBook.PageTaxonomy
AcademicValidationException: Trang pg_a thiếu căn cứ cho kỹ năng hoặc mục tiêu...
stack passed through BlueprintBook.Generate before a lesson row was saved
```

Điều này tái hiện lỗi gốc và cho thấy `CreatedDraftUnits` không thể phản ánh các trang đã đọc khi mục tiêu thiếu.

## Kiểm thử hồi quy

- Trạng thái trường mục tiêu được phân biệt giữa thiếu, null, rỗng, sai kiểu và có nội dung.
- Wrapper `data.page` được đọc mà không suy diễn mục tiêu từ chapter hoặc objectives của skill.
- Liên kết mục tiêu chỉ thành công khi có ID ổn định trùng hoặc câu chữ trùng chính xác.
- Trang thiếu mục tiêu, sai anchor KB, anchor rỗng và mục tiêu không khớp đều tạo issue blocker, không bị biến thành exception làm mất bản nháp.
- `confirm-spine` gửi `auto_compile=false`.
- Rà metadata trên generation job cụ thể đọc lại sách cũ, cập nhật checkpoint theo revision mới, không tạo book mới và giữ nguyên nội dung cùng các quyết định rà soát đã có.
- Lỗi rate limit được phân loại tạm thời và cho phép retry có kiểm soát.
- `RESUME_CHECKPOINT` giữ ID bài ổn định và không đọc lại trang đã lưu checkpoint.
- Các cổng `LessonQuality`, taxonomy, citation, claim, approval và publication được giữ nguyên.
- Giao diện gửi `REPAIR_METADATA` cùng source ID và generation job ID khi mục tiêu đang chặn.

## Lệnh và kết quả

Build module backend

```powershell
dotnet build backend/src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj --no-restore -v:minimal
```

Kết quả 0 cảnh báo, 0 lỗi.

API backend đầy đủ

```powershell
$out = Join-Path $env:TEMP ('tpai-blueprint-validation-' + [guid]::NewGuid().ToString('N'))
$out += [IO.Path]::DirectorySeparatorChar
dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore "-p:BaseOutputPath=$out" -v:minimal
```

Kết quả 0 cảnh báo, 0 lỗi. Output tạm biệt lập tránh ghi lên assembly đang được tiến trình API sử dụng.

Bộ backend đầy đủ

```powershell
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore -p:BuildProjectReferences=false --logger "console;verbosity=minimal"
```

Kết quả 251 đạt, 8 bỏ qua, 0 lỗi. API đang chạy giữ khóa assembly trong thư mục output của API nên test chạy không build lại project reference. Hash DLL trong thư mục module và thư mục test trùng nhau.

Bộ frontend đầy đủ

```powershell
npm test -- --pool=threads --maxWorkers=1 --no-file-parallelism
```

Kết quả 130 đạt trên 13 file. Pool thread đơn cần thiết vì môi trường từ chối tạo thêm tiến trình worker khi Vitest dùng pool fork.

Build frontend

```powershell
npm run build
```

Kết quả `tsc -b` và Vite production build thành công.

## Giới hạn kiểm thử tích hợp

- 8 test SQL Server bị skip theo điều kiện cấu hình hiện có.
- Không gửi yêu cầu sửa hoặc retry tới book gốc vì PDF và manifest staging cần để xác minh source hash hiện không tồn tại.
- Không chạy DeepTutor live compile, database E2E, approve hay publish.
- Fixture đã lưu hash và trạng thái trường từ phản hồi trực tiếp. Nội dung trang và trích đoạn nguồn không được chép vào test để tránh lưu lại dữ liệu tài liệu gốc.
