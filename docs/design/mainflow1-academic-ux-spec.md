# Đặc tả UX — Academic Workspace Main Flow 1

## Mục tiêu và người dùng

Quản lý học thuật tạo mới dữ liệu học thuật từ đầu, theo thứ tự có thể hiểu: trường và cấu hình thi, kho kiến thức, chương trình, tài liệu nguồn, bài học/câu hỏi, rồi kiểm duyệt/xuất bản có chủ ý. UI tiếng Việt, dữ liệu thật, không giả định demo A/B/C/D.

## Kiến trúc thông tin

1. **Tổng quan**: số trường, chương trình, nguồn, câu hỏi và job đang chạy; lối tắt tới thao tác tạo.
2. **Cấu hình học thuật**: Trường học → Kỳ thi & cấu hình; Kho kiến thức; Chương trình học; Nguồn tài liệu.
3. **Biên soạn & kiểm duyệt**: AI Studio; Ngân hàng câu hỏi; Hàng đợi duyệt.
4. **Hệ thống**: Tích hợp dịch vụ.

Routes và route guard được liệt kê trong `mainflow1-academic-ux-audit.md`. Route reload trực tiếp giữ URL; token nằm trong `sessionStorage` theo key `tpai-academic-token`.

## Ngôn ngữ thị giác

- Navy/blue theo brand hiện có (`#114499`, `#1d6feb`), nền sáng trung tính, viền nhẹ; không gradient trang trí hoặc shadow nặng.
- Typography system sans-serif, phân cấp heading rõ; nội dung chính tối đa 1440px.
- Bán kính nhất quán: 7–12px cho control/panel; trạng thái dùng nhãn chữ và màu ngữ nghĩa.
- Component dùng Tailwind hiện có; responsive mobile-first, bảng chỉ overflow ngang khi cần.

## Mẫu trang và trạng thái

- Mỗi trang: breadcrumb (khi có), tiêu đề, mô tả ngắn, một hành động chính, sau đó bộ lọc/nội dung.
- Tải/lỗi/empty hiển thị rõ với thao tác thử lại hoặc tạo; mutation khóa nút trong khi chờ và báo thành công chỉ sau response thành công.
- Form có label, dấu bắt buộc, validation gần trường và giữ dữ liệu nhập. Modal đóng bằng Escape, backdrop, nút đóng; trả focus về phần tử trước đó.
- Raw JSON chỉ trong `<details>` chẩn đoán. Nội dung câu hỏi/bài học render văn bản/LaTeX và dữ liệu cấu trúc.
- Không có xóa destructive trong UI hiện tại; không giả nút hủy job hoặc publish lesson.

## Luồng AI Studio

```text
Chọn curriculum DRAFT
  → chọn source đã link + INDEXED
  → deep-preflight Knowledge / Books / embedding / 9Router
  → gửi yêu cầu thật với idempotency key, lưu job ID
  → poll job có giới hạn / khôi phục qua manifest
  → đọc citation + provenance, sửa nội dung lesson DRAFT
  → xuất bản curriculum chỉ sau xác nhận riêng và khi server chấp nhận
```

Trạng thái dùng payload thật `QUEUED`, `RUNNING`, `COMPLETED`, `PARTIAL`, `FAILED`, `BLOCKED`; stage backend hiển thị bằng bản dịch có fallback. Poll 2 giây trong 2 phút đầu, 5 giây tới 10 phút, 10 giây đến trần 20 phút; terminal job ngừng polling. Không hủy job vì backend chưa có endpoint cancel. Hệ thống không cho bỏ preflight hoặc chọn source chưa xác minh INDEXED. Khi tạo job lỗi, UI báo lỗi và tải lại danh sách job để khôi phục nếu backend đã ghi manifest.

## Bố cục responsive và truy cập

- ≥1024px: sidebar trái cố định có thể thu gọn, header sticky, nội dung linh hoạt.
- <1024px: ẩn sidebar desktop, menu drawer trên header.
- ≤640px: form một cột, header/nút xuống dòng, bảng giữ overflow ngang.
- Skip link, focus ring, semantic nav/main/table, label, trạng thái có text, reduced-motion; modal bắt focus/khôi phục focus. Cần smoke thực tế tại 390/768/1440px trước khi xác nhận nghiệm thu.

## Giới hạn chức năng được phản ánh

- RuleSet/Track/Curriculum là đối tượng khác nhau; offering nối trường với track.
- Publish curriculum biến phiên bản thành bất biến; clone tạo DRAFT mới.
- Nguồn staging không phải học liệu đến khi link với skill/unit; `INDEXED` chỉ khi backend có bằng chứng.
- AI question generation hiện `BLOCKED`; review actions chỉ cho câu hỏi đúng trạng thái.
- Probe hệ thống chạy phía backend; không hiển thị secret hoặc gọi provider từ browser.

## Bằng chứng hiện có / chưa kiểm tra

- Có ảnh browser cho trang Ngân hàng câu hỏi tại viewport 1000px và smoke các route desktop ở 785–800px; ảnh lưu ngoài repo theo đường dẫn trong `mainflow1-academic-ux-audit.md`.
- Responsive 390/768/1440px và CRUD trên rollback/scratch DB chưa xác nhận. Không dùng danh sách này làm chứng nhận nghiệm thu đầy đủ.
