# Bằng chứng TDD — TalentPrep MainFlow 1

Nguồn yêu cầu là `C:\Users\Surface\Downloads\TalentPrep_MainFlow1_Fix_Prompt.md`. Chạy trong worktree `P:\talentprep-ai-target-push`, trên nhánh `codex/talentprep-mainflow-current`.

## RED → GREEN

- Bài đã khóa: `BlueprintTests.Two_rounds_keep_locks_and_server_provenance` thất bại khi yêu cầu lưu bỏ cờ khóa; sau khi sửa `Merge`, kiểm thử đạt.
- Giao diện bỏ khóa: kiểm thử ban đầu thấy checkbox vẫn bật; sau khi khóa checkbox cho bài đã khóa, bộ kiểm thử trang đạt.
- Attribution Places: kiểm thử thiếu `translate="no"` thất bại; sau khi giữ nguyên nhãn `Google Maps`, kiểm thử Setup đạt.
- Migration SQL 005: kiểm thử LocalDB phát hiện tham chiếu cột mới trước khi biên dịch lại batch và thứ tự sửa `SourceId` trước chỉ mục. Migration đã được chạy hai lượt trên bản sao. DbUp sau đó áp dụng 005 và khởi động lại mà không tăng số dòng journal.

## Xác minh

| Phạm vi | Lệnh hoặc thao tác | Kết quả |
|---|---|---|
| Backend | `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --verbosity quiet` | 43 đạt, 2 bỏ qua, 0 lỗi |
| Backend Release | `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --configuration Release --no-restore --verbosity quiet` | Đạt, 0 cảnh báo, 0 lỗi |
| Frontend | `npm test -- --run` | 18/18 đạt |
| Frontend build | `npm run build` | Đạt; bundle JS 701.93 kB, cảnh báo vượt ngưỡng 500 kB |
| Nhập danh mục | `python -m unittest scripts.test_school_directory_import -v` | 6/6 đạt, gồm 5.000 bản ghi |
| API/SQL | `python scripts/test-blueprint-local.py` trên LocalDB bản sao, DeepTutor giả lập | Đạt; nhiều nguồn, ba môn, xuất bản từng phần bị chặn, xuất bản chung đạt |
| SQL migration | Sao lưu, `RESTORE VERIFYONLY`, phục hồi bản sao, chạy 005 lặp, khởi động DbUp lặp | Đạt trên các bản sao; dữ liệu legacy được giữ và năm học được điền từ RuleSet |

## Chặn và khoảng trống

- DeepTutor trực tiếp là **BLOCKED / NOT VERIFIED** vì không có cấu hình thông tin xác thực trong môi trường. Kiểm thử API dùng máy chủ giả.
- Không truy cập hay thay đổi `TalentPrepAI_Review_3NF`. Baseline cài mới chuẩn chưa có. Bản 58 bảng sẵn có chỉ có 1 role, trong khi migrator yêu cầu baseline đã xác minh có 7 role, nên migration mới dừng an toàn trước DDL.
- Hai kiểm thử SQL tự động bị bỏ qua vì chưa có cấu hình tích hợp SQL được cấp cho bộ kiểm thử. Coverage phần trăm và kiểm thử trình duyệt Playwright/mobile-desktop chưa được đo.
- Chưa nhập dữ liệu Hải Phòng vì trang công bố ghi không có giấy phép. API Sơn La yêu cầu thông tin đăng nhập. Danh mục hiện tại vẫn được giữ UNVERIFIED.
