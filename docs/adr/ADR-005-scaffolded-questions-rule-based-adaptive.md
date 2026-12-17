# ADR-005: Câu hỏi chia bước (Scaffolded) và Adaptive Engine Rule-based cho MVP

- **Trạng thái:** Accepted
- **Ngày:** 01/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
LLM hiện tại có rủi ro ảo giác khi chấm tự do bài chứng minh Toán chuyên nhiều bước; đồng thời đồ án chưa có tập dữ liệu lịch sử lớn để huấn luyện BKT/IRT.

## Quyết định
TPAI tự triển khai Adaptive Engine dạng **rule-based minh bạch** (dựa trên mức thành thạo kỹ năng, đồ thị tiên quyết, hồi quy khi sai liên tiếp và trọng số RuleSet). MVP dùng câu hỏi chia bước có cấu trúc để chấm tự động ổn định; bài chứng minh/tự luận đầy đủ do Giáo viên chấm và xác nhận `Verified Mastery` ở Mô hình B (Mô hình A gắn nhãn `chưa xác minh`).

## Hệ quả
- **Tích cực:** Kết quả chấm đáng tin cậy, dễ giải trình thuật toán trước hội đồng bảo vệ, tạo đường nâng cấp rõ ràng lên BKT/IRT sau đồ án.
- **Đánh đổi:** Cần chuẩn hóa bộ đề pilot từ giảng viên/trung tâm sang định dạng chia bước JSONB.
