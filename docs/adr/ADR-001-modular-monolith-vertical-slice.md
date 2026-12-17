# ADR-001: Chọn kiến trúc Modular Monolith theo 4 Vertical Slices

> ADR lịch sử của scaffold PostgreSQL ban đầu. Workspace Academic Manager hiện
> tại dùng SQL Server; quyết định cũ không mô tả deployment/database hiện hành.
> Tài liệu gốc cũng nhắc đến nhóm sinh viên và đồ án; đây là ngữ cảnh lịch sử,
> không phải thông tin về chủ sở hữu hoặc cấu trúc nhóm hiện tại.

- **Trạng thái:** Accepted
- **Ngày:** 01/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Nhóm gồm 4 sinh viên triển khai đồ án trong 14 tuần. Luồng đặt lịch yêu cầu giao dịch ACID chặt chẽ giữa `slots`, `bookings`, `package_entitlements` và `quota_ledgers`. Nếu tách microservices quá sớm sẽ phát sinh chi phí DevOps, giao tiếp mạng và giao dịch phân tán không cần thiết.

## Quyết định
Xây dựng một Backend **Modular Monolith** duy nhất dùng chung PostgreSQL, chia rõ 4 module độc lập theo Vertical Slice (`learning`, `commerce_scheduling`, `exam_readiness`, `platform_workspaces`). Mỗi thành viên sở hữu trọn vẹn API, giao diện và unit test cho slice của mình.

## Hệ quả
- **Tích cực:** Đảm bảo giao dịch nguyên tử đơn giản, triển khai nhẹ bằng Docker Compose, 4 thành viên làm song song ít xung đột git.
- **Đánh đổi:** Cần tuân thủ kỷ luật không truy vấn trực tiếp bảng thuộc module khác mà gọi qua service interface để sẵn sàng tách service sau này.
