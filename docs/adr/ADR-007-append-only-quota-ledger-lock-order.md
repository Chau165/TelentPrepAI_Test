# ADR-007: Sổ cái Quota Append-Only và Thứ tự Khóa Toàn cục (Global Lock Order)

> ADR lịch sử cho scaffold PostgreSQL. Đây không phải hướng dẫn vận hành SQL
> Server hiện tại.

- **Trạng thái:** Accepted
- **Ngày:** 02/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Trong hệ thống đặt lịch có dùng lượt học (`package_entitlements`), nhiều tác nhân có thể cùng tác động vào số dư và trạng thái đặt chỗ của một học sinh tại cùng thời điểm: học sinh đặt/hủy/đổi lịch, giáo viên hủy slot (`ProviderCancel`), điểm danh (`Attendance`), `AutoNoShowJob`, và `QuotaExpireJob`. Nếu không thống nhất mô hình bất biến và thứ tự khóa, hệ thống sẽ gặp deadlock, mất cân đối số dư (double-spend hoặc double-refund), hoặc sai lệch lịch sử đối soát.

## Quyết định
1. **Mô hình Sổ cái Bất biến (Append-Only `quota_ledgers`):**
   - Cấm hoàn toàn mọi lệnh `UPDATE` và `DELETE` trên bảng `quota_ledgers` thông qua trigger PostgreSQL `forbid_ledger_mutation()`.
   - Ràng buộc `CHECK` theo từng loại bút toán (`CREDIT > 0`, `REFUND > 0`, `LOCK < 0`, `EXPIRE <= 0`, `CONSUME = 0`, `FORFEIT = 0`, `CONVERT <> 0`) và yêu cầu `booking_id IS NOT NULL` cho nhóm `LOCK`, `CONSUME`, `FORFEIT`, `REFUND`.
   - Ràng buộc `UNIQUE INDEX` bán phần: `uq_ledger_one_lock` (mỗi `booking_id` tối đa 1 `LOCK`) và `uq_ledger_one_terminal` (mỗi `booking_id` tối đa 1 trạng thái kết thúc `CONSUME`/`FORFEIT`/`REFUND`).
   - Ràng buộc `uq_booking_student_slot` trên `bookings (student_id, slot_id) WHERE status = 'CONFIRMED'`.
2. **Thứ tự Khóa Toàn cục (Global Lock Order) bằng Dapper + Transaction:**
   Mọi luồng ghi `quota_ledgers` (`Book`, `Reschedule`, `Cancel`, `ProviderCancel`, `Attendance`, `AutoNoShowJob`, `ExpireJob`) bắt buộc thực hiện theo đúng 3 bước:
   1. `pg_advisory_xact_lock(hashtextextended(student_id::text, 0))` — tuần tự hóa mọi thay đổi quota của cùng một học sinh.
   2. `SELECT ... FROM slots WHERE id = ANY(@SlotIds) ORDER BY id ASC FOR UPDATE` — khóa các slot theo thứ tự ID tăng dần để loại bỏ deadlock khi đổi lịch.
   3. `SELECT ... FROM package_entitlements WHERE id = @EntitlementId FOR UPDATE` — khóa bản ghi số dư gói trước khi tính toán và ghi sổ cái.
3. **Cập nhật có điều kiện & Đổi lịch Append-Only:**
   - Mọi thao tác chuyển trạng thái từ booking đang hiệu lực bắt buộc dùng điều kiện `WHERE id = @BookingId AND status = 'CONFIRMED'` và kiểm tra `rowsAffected == 1`.
   - Thao tác `Reschedule` không ghi đè bút toán cũ mà đánh dấu booking cũ thành `RESCHEDULED`, ghi thêm `REFUND (+1)` cho `old_booking_id`, tạo `new_booking_id` ở trạng thái `CONFIRMED` và ghi `LOCK (-1)` cho `new_booking_id`.

## Hệ quả
- **Tích cực:** Đảm bảo an toàn tuyệt đối dưới tải đồng thời cao, chống deadlock toán học nhờ thứ tự khóa nhất quán, và bảo toàn 100% dấu vết kiểm toán tài chính/quota.
- **Đánh đổi:** Mọi thao tác chạm tới `quota_ledgers` phải đi qua `IQuotaBookingRepository` (Dapper), không được tự ý cập nhật bằng EF Core trực tiếp.
