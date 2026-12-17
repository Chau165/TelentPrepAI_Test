# ADR-003: Đảo luồng sang Mua gói -> Cấp QuotaLedger -> Đặt Slot nguyên tử & 3 BackgroundService cốt lõi

> ADR lịch sử cho scaffold PostgreSQL. Không áp dụng migration hoặc trigger
> PostgreSQL lên ứng dụng SQL Server hiện tại.

- **Trạng thái:** Accepted (Updated)
- **Ngày:** 02/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Thiết kế ban đầu giữ chỗ 10 phút trước khi thanh toán cho cả chuỗi lịch nhiều tuần gây áp lực UX cho phụ huynh và phức tạp hóa xử lý khóa nhiều slot cùng lúc. Tuy nhiên, hệ thống vẫn cần các tác vụ nền để xử lý vắng mặt tự động, hết hạn gói/quota và nhắc lịch học.

## Quyết định
1. **Mô hình Mua gói -> Sổ cái Quota -> Đặt Slot nguyên tử:**
   - Áp dụng mô hình **Mua gói trước -> Cấp lượt vào sổ cái `quota_ledgers` -> Đặt slot từng buổi bằng quota**.
   - Chống overbooking bằng giao dịch PostgreSQL theo **Thứ tự Khóa Toàn cục** (chi tiết tại `ADR-007`) kết hợp ràng buộc `CHECK (booked_count <= capacity)`.
   - Áp dụng cơ chế append-only: `LOCK (-1)` -> `CONSUME (0)` / `FORFEIT (0)` hoặc `REFUND (+1)` để tuyệt đối không trừ lặp lượt và không mất vết kiểm toán.
2. **Loại bỏ job dọn `SlotHold`, giữ đúng 3 `BackgroundService` cốt lõi** (triển khai trong `TPAI.Module.PlatformWorkspaces` thông qua port `ISchedulingMaintenanceService`):
   - **Auto `NO_SHOW` Job:** Tự động chuyển các booking `CONFIRMED` quá giờ bắt đầu 30 phút mà chưa điểm danh sang `NO_SHOW` và ghi nhận `FORFEIT (0)` vào `quota_ledgers`.
   - **Subscription / Quota `EXPIRE` Job:** Quét các `package_entitlements` / `subscriptions` quá hạn, ghi bút toán `EXPIRE` vào `quota_ledgers` và đồng bộ trạng thái hết hạn.
   - **Session Reminder Job:** Gửi thông báo nhắc lịch học trước giờ diễn ra buổi học cho học sinh, phụ huynh và giáo viên/supporter.

## Hệ quả
- **Tích cực:** Loại bỏ hoàn toàn tác vụ dọn `SlotHold` phức tạp; giữ hệ thống gọn nhẹ với đúng 3 `BackgroundService` có trách nhiệm rõ ràng và dễ kiểm toán.
- **Đánh đổi:** Cần cung cấp API xem lịch trống tham khảo trước khi mua gói và đảm bảo idempotency cho cả 3 job chạy định kỳ.
