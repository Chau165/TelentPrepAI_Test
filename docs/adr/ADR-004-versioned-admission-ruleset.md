# ADR-004: Cấu hình động Quy chế tuyển sinh (Admission RuleSet) có phiên bản

- **Trạng thái:** Accepted
- **Ngày:** 01/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Quy chế tuyển sinh THPT chuyên theo 3 khối (KHTN, KHXH, Ngoại ngữ) đang ở giai đoạn dự thảo lấy ý kiến và cấu trúc đề có thể khác nhau theo từng năm hoặc từng địa phương.

## Quyết định
Lưu `AdmissionRuleSet`, `ExamTrack`, `ExamComponent` và `Weight` như dữ liệu cấu hình có phiên bản. MVP seed sẵn 1–2 bộ RuleSet; với bản Pilot KHTN 2/3 môn, chuẩn hóa trọng số Readiness Score trên các thành phần active và gắn nhãn minh bạch `Pilot (2/3 thành phần)` (BR-13).

## Hệ quả
- **Tích cực:** Không phải sửa mã nguồn khi quy chế thay đổi; giữ nguyên dữ liệu lịch sử của học sinh các khóa trước.
- **Đánh đổi:** Giao diện quản trị draft/publish đẩy sang mức Should để giữ gọn phạm vi MVP.
