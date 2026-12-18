# Main Flow 1 • Báo cáo triển khai và kiểm thử

## Phạm vi

Thực hiện trên main tại 0c4b549, giữ các thay đổi có sẵn. Git cục bộ không nhận diện SHA 0ac645382c66793089816b73e8700458f7d9c0ba. CodeGraph tại backend/src đã đồng bộ 47 tệp C# sau sửa.

- Mở /academic để cấu hình trường, môn, khối, kỳ thi và nguồn quy chế. Mỗi hồ sơ tạo một kỳ thi và quy chế nháp cho một môn. Màn hình tổng quan cũ ở /academic/overview, các màn hình quản lý riêng vẫn dùng được.
- Tải giáo trình ở bước 2. Mỗi tệp dùng một KB theo ID nguồn. Sinh từng nguồn để bổ sung bài vào cùng bản thiết kế. Không dùng giáo trình để tạo quy chế. Có thể mở lại hồ sơ và thử lại thao tác sau lỗi dịch vụ.
- Xem cấu trúc và bài học, sửa trực tiếp hoặc yêu cầu AI viết lại bài đang chọn. Lưu thao tác khóa trước khi yêu cầu sửa. Chỉ quản lý sở hữu hồ sơ có quyền áp dụng và xuất bản. Bước áp dụng tạo bản nháp trong giao dịch chung của hai DbContext. Bước xuất bản kiểm tra lại tài liệu, quy chế, chương trình và bài học.
- Mã trang trỏ đến sách DeepTutor. Không suy ra số trang PDF từ thứ tự trang AI. Quan hệ tiên quyết chỉ được nối theo ID hoặc tên chương khớp duy nhất. Kỹ năng mới mặc định độ khó 1 và quan hệ tiên quyết mới dùng ngưỡng 0,7. Mỗi môn có trọng số 1. Các giá trị này cần được đối chiếu với quy định học thuật khi sử dụng.

## Kích hoạt và dữ liệu

Dùng bản API và frontend cùng phiên bản. Cần schema SQL Server qua migration 003 rồi áp dụng 004 bằng cơ chế DbUp hiện có trên LocalDB thử nghiệm được phép. Không chạy đồng thời script thủ công và DbUp trên cùng một database. Migration 004 thêm academic_flows và school_directory_profiles, giữ CK_material_scope và không thay đổi các bảng nghiệp vụ cũ. Không tự động áp dụng lên database review. Cấu hình AcademicStaging__RootPath riêng theo môi trường và DeepTutor__BaseUrl ở máy chủ.

- scripts/import-school-directory.ps1 dùng PowerShell 7. Dữ liệu có sẵn trong assembly, chạy lại script và build để cập nhật. 31 trường THPT có nhãn tiếng Việt từ Wikidata, theo P17=Q881 và P31=Q9826. Nguồn [Wikidata CC0](https://www.wikidata.org/wiki/Wikidata:Licensing) không đầy đủ địa chỉ, không đại diện toàn quốc. Dùng QID để chống nhập lặp. Những trường này và trường nhập tay đều ở trạng thái UNVERIFIED.
- 34 tỉnh/thành, 3.321 xã/phường theo mốc [Quyết định 19/2025/QĐ-TTg](https://vanban.chinhphu.vn/?docid=214409&pageid=27160), bản dữ liệu [Open Admin Data](https://github.com/open-admin-data/vietnam-administrative-divisions/tree/54cdb052284b02e75dfaa44089ca383aa12c57db), CC BY 4.0. Đã kiểm tra số lượng và tính duy nhất của mã, chưa đối chiếu từng dòng với phụ lục gốc hoặc mọi thay đổi sau mốc này.
- GooglePlaces__ApiKey là biến máy chủ tùy chọn. Chỉ gọi Text Search và Place Details theo thao tác người dùng, có thể phát sinh phí. Gợi ý hiển thị kèm ghi nguồn, không lưu vào danh mục, địa chỉ lưu do quản lý xác nhận độc lập. Cần cấu hình hạn mức, hạn chế khóa và kiểm tra [điều khoản Google Places](https://developers.google.com/maps/documentation/places/web-service/policies) trước khi vận hành. Chỉ kiểm thử trường hợp thiếu khóa.
- DeepTutor cục bộ trả HTTP 200 cho health của Books và Knowledge Bases. Đã đọc tiến độ KB, spine và 7 trang sách có sẵn, gồm một trang hướng dẫn. Chưa tạo sách mới bằng nhà cung cấp AI thật.

## Kiểm thử

- Build Release .NET thành công. 31/31 kiểm thử thuộc BlueprintTests, MainFlow1AcademicTests và Gate3DeepTutorTests đạt, bao gồm CRUD SQL Server.
- npm run build đạt, Vite cảnh báo gói JS chính khoảng 692 kB. 12/12 kiểm thử ở BlueprintPage, App và Sources đạt với --maxWorkers=1 sau khi lần chạy song song gặp lỗi tiến trình Node.
- scripts/test-blueprint-local.py chạy từ thư mục gốc với Python, requests, bản Release và tài khoản vai trò ACADEMIC_MANAGER trong LocalDB dùng riêng. Đặt TPAI_RUN_SQLSERVER_CRUD=1 và TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING theo mẫu an toàn trong script. Script tạo dữ liệu kiểm thử riêng và không xóa bản ghi.
- HTTP qua API thật + LocalDB + DeepTutor mô phỏng đạt. Kiểm tra thiếu đăng nhập, trường nhập tay, tra cứu, sai cặp tỉnh/phường, lập chỉ mục trước khi liên kết, từ chối trang chưa hoàn thành, tiếp tục cùng sách, chống chu trình, hai vòng chỉnh sửa giữ nguyên bài khóa, tệp thay đổi, phiên bản cũ, chặn xuất bản qua API cũ, duyệt và xuất bản lặp. Hồ sơ 2bcd756f-4941-4ad0-8b77-a16338112fa0 có 4 phiên bản, 2 bài, 2 kỹ năng và 1 tài liệu. Quy chế và chương trình đều PUBLISHED.
- Chrome headless đã mở giao diện ở 1280 và 390 px trên API thử nghiệm, mở lại hồ sơ, xem bài và vào bước duyệt. Không thấy tràn ngang ở hai kích thước đã kiểm tra.

## Dọn dữ liệu

Không xóa, không sao lưu hoặc ghi vào TalentPrepAI_Review_3NF. Database này thuộc diện review, không đủ điều kiện dùng một lần. Nhật ký ngày 18/12/2026 liên kết nguồn 5a3ca9ee-b7a9-47e7-92c2-b45ce4b98749, tài liệu 90422ed4-c3a2-4f0f-a0e9-297b27dfc4ad, KB tpai-90422ed4c3a24f0fa0e9297b27dfc4ad và sách bk_3349030e3c. Giữ nguyên staging, job, sách và KB. Trước và sau kiểm tra đều có 1 trường, 1 phiên bản chương trình, 9 đơn vị, 1 tài liệu và 28 bản ghi audit. Bảng academic_flows không tồn tại trên database này.

Đã tạo riêng TalentPrepAI_39b5e82b_Test và TalentPrepAI_00da525d_Test từ script schema nội bộ, không sao chép dữ liệu review. Lần đầu phát hiện lỗi QUOTED_IDENTIFIER khi tạo chỉ mục lọc, đã sửa và xác minh toàn bộ migration trên database thứ hai. Hai LocalDB và các tệp thử nghiệm vẫn được giữ riêng.

## Tệp thay đổi

- backend/migrations/sqlserver/004_academic_flow.sql và backend/src/TPAI.Api/Migrations/DatabaseMigrator.cs.
- backend/src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj cùng thư mục Academic gồm BlueprintFlow.cs, BlueprintBook.cs, BlueprintApply.cs, SchoolDirectory.cs, DirectoryData/{schools.json,wards.txt,SOURCES.md}, AcademicEndpoints.cs, AcademicCurriculumEndpoints.cs, SourceStagingService.cs, BookContentExtractor.cs và DeepTutorClient.cs.
- frontend/src gồm App.tsx, app/WorkspaceShell.tsx, lib/academicApi.ts và features/blueprint/{BlueprintPage.tsx,Setup.tsx,blueprint.css,BlueprintPage.test.tsx}.
- backend/src/TPAI.Tests/BlueprintTests.cs, scripts/import-school-directory.ps1, scripts/test-blueprint-local.py và báo cáo này.
