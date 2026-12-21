# Thiết kế lại UI/UX Thanh bên trái (Left-Sidebar Mandatory Architecture)

## 1. Quyết định UX không thể thương lượng

- **Bảo toàn THANH BÊN TRÁI (Left Sidebar)** cho cả không gian Quản lý học thuật (`WorkspaceShell.tsx`) và cổng Học sinh (`StudentShell.tsx`).
- **Tuyệt đối không lặp lại PR #8**: không chuyển điều hướng chính lên thanh ngang phía trên (`<header>`). Thanh trên cùng chỉ chứa: nút đóng/mở sidebar (desktop collapse + mobile drawer), breadcrumb vị trí hiện tại, nút trạng thái dịch vụ rút gọn, liên kết chuyển nhanh sang Cổng Học sinh, và menu hồ sơ/đăng xuất.

## 2. Kiến trúc thông tin Trước vs Sau (Before vs After)

### Academic Workspace — Trước (11 mục dàn trải trên 4 nhóm)
- `TỔNG QUAN`: Biên soạn học thuật, Tổng quan
- `QUẢN LÝ NÂNG CAO`: Trường học, Kỳ thi & cấu hình, Kho kiến thức, Chương trình học, Nguồn tài liệu
- `BIÊN SOẠN & KIỂM DUYỆT`: AI Studio, Ngân hàng câu hỏi, Hàng đợi duyệt
- `HỆ THỐNG`: Tích hợp dịch vụ

**Vấn đề thực tế trước thiết kế lại:**
- Quá tải nhận thức với **11 đường dẫn cấp 1** hiển thị đồng thời; người dùng dễ nhầm giữa quy trình 5 bước mới (`/academic`) với quy trình thủ công cũ (`Nguồn tài liệu → Chương trình → AI Studio`).
- Chưa có vị trí rõ ràng cho **Hoạt động tương tác** đa môn (AI Interactive Builder).

### Academic Workspace — Sau (4 mục chính trực tiếp + 1 nhóm `Quản trị nâng cao` thu gọn)
1. **`Biên soạn học liệu`** (`/academic`) — quy trình 5 bước DeepTutor chuẩn.
2. **`Hoạt động tương tác`** (`/academic/interactive`) — quản lý hoạt động 8 môn, hàng đợi outbox job, xem trước dry-run, so sánh phiên bản, cảnh báo nguồn cũ `STALE`, duyệt & xuất bản độc lập.
3. **`Kiểm duyệt`** (`/academic/review`) — trung tâm kiểm duyệt hợp nhất (hàng đợi câu hỏi + hàng đợi hoạt động tương tác).
4. **`Quản trị nâng cao`** *(mặc định thu gọn `<button aria-expanded="false">`, tự mở khi đang đứng ở trang con)*:
   - Trường học (`/academic/schools`)
   - Kỳ thi & cấu hình (`/academic/exams`)
   - Kho kiến thức (`/academic/knowledge`)
   - Chương trình học (`/academic/curricula`)
   - Ngân hàng câu hỏi (`/academic/questions`)
   - Nguồn tài liệu lưu trữ (`/academic/sources`)
5. **`Tích hợp dịch vụ`** (`/academic/settings/integrations`) — sức khỏe API, SQL, DeepTutor, 9Router.

### Student Workspace (`/student/*`) — Thanh bên trái riêng biệt (3 mục)
1. **`Bài học`** (`/student`) — danh sách bài học tương tác đã xuất bản trong phạm vi học sinh.
2. **`Hoạt động`** (`/student/activities`) — khám phá & lọc theo 8 môn học, vào trang thực hành `/student/activities/:id`.
3. **`Tiến độ`** (`/student/progress`) — mức độ làm chủ kỹ năng (`MasteryRecord`), chứng cứ học tập (`EvidenceRecord`) và lịch sử lượt làm bài.

## 3. Khung bố cục Responsive (Desktop & Mobile)

```text
Desktop (>= 1024px):
┌──────────────────────┬────────────────────────────────────────────────────┐
│ LEFT SIDEBAR (256px) │ TOP BAR (breadcrumb · trạng thái · hồ sơ — NO NAV) │
│ (thu gọn còn 76px)   ├────────────────────────────────────────────────────┤
│ [TP] TalentPrep      │                                                    │
│                      │  NỘI DUNG CHÍNH (#main-content, max-width 1440px)  │
│ • Biên soạn học liệu │  - Quy trình 5 bước / Interactive Builder / Review │
│ • Hoạt động tương tác│                                                    │
│ • Kiểm duyệt         │                                                    │
│ ▸ Quản trị nâng cao  │                                                    │
│ • Tích hợp dịch vụ   │                                                    │
│ ──────────────────── │                                                    │
│ [AV] Hồ sơ · Thoát   │                                                    │
└──────────────────────┴────────────────────────────────────────────────────┘

Mobile (< 1024px):
- Left sidebar ẩn sang Mobile Drawer (<Drawer>) mở từ nút Menu góc trái thanh topbar.
- Giữ nguyên cấu trúc phân cấp và thứ tự phím Tab.
```

## 4. Di chuyển đường dẫn an toàn (Route Migration)

- `/academic/ai-studio` → chuyển hướng an toàn về `/academic` (`<Navigate to="/academic" replace />`), loại bỏ điểm vào tạo bản nháp AI trùng lặp.
- `/academic/ai-studio/jobs/:id` → **giữ nguyên** để xem lại lịch sử tác vụ sinh bài và liên kết ngược về hồ sơ Blueprint.
- `/academic/overview` → cập nhật nội dung tập trung vào tiến độ Main Flow 1 + Interactive Builder + Kiểm duyệt, không còn đẩy 6 nút CRUD thủ công cũ làm bước chính.
- Tất cả deep link lịch sử (`/academic/schools`, `/academic/exams`, `/academic/knowledge`, `/academic/curricula`, `/academic/questions`, `/academic/sources`) đều hoạt động bình thường không tạo trang trắng.

## 5. Đo lường UX Trước / Sau & Khả năng tiếp cận (WCAG 2.2 AA)

| Chỉ số UX | Trước | Sau | Cải thiện |
|---|---|---|---|
| Số mục cấp 1 hiển thị mặc định trên sidebar | 11 mục | 4 mục chính + 1 nhóm thu gọn | Giảm 55% nhiễu điều hướng |
| Số cú nhấp để mở trình tạo/duyệt hoạt động tương tác | Không có | 1 nhấp từ thanh bên trái | Luồng trực tiếp |
| Số đường dẫn tạo bài AI gây nhầm lẫn | 2 (`/academic` và `/academic/ai-studio`) | 1 duy nhất (`/academic`) | Loại bỏ hoàn toàn phân nhánh trùng lặp |
| Chiều cao thanh trên cùng chiếm bởi menu ngang | 0 (sau revert PR #8) | 0 (giữ nguyên thanh bên trái) | Không lặp lại lỗi PR #8 |
| Hỗ trợ bàn phím & Screen Reader | Cơ bản | Skip link, `aria-expanded`, `aria-current="page"`, nút bàn phím thay thế kéo thả cho cả 8 môn, tôn trọng `prefers-reduced-motion` | Hướng chuẩn WCAG 2.2 AA |
