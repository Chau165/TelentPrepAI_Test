# Checklist Chạy Thử Nghiệm (PoC / Spike) DeepTutor — Tuần 1–2

Mục tiêu: Kiểm chứng thực tế mã nguồn `HKUDS/DeepTutor` trước khi khóa thiết kế `AITutorPort` (ADR-002).

## 1. Cài đặt & Triển khai
- [ ] Clone `https://github.com/HKUDS/DeepTutor` và chạy thành công trong Docker container cục bộ.
- [ ] Xác định các biến môi trường bắt buộc (LLM API key, model hỗ trợ, embedding model, database/vector store nội bộ).
- [ ] Đo thời gian khởi động và mức tiêu thụ RAM/CPU tối thiểu.

## 2. Kiểm tra API & Tích hợp đa người dùng
- [ ] Liệt kê chính xác các HTTP/WebSocket endpoint sẵn có (hỏi đáp, gợi ý từng bước, sinh câu hỏi, quản lý phiên).
- [ ] Kiểm tra cơ chế tách biệt ngữ cảnh giữa nhiều học sinh (`session_id` / `learner_id`) để tránh rò rỉ dữ liệu chéo.
- [ ] Kiểm tra khả năng truyền ngữ cảnh bài tập + bước học sinh đang sai qua payload API.

## 3. Chất lượng sư phạm Tiếng Việt & Toán chuyên (LaTeX)
- [ ] Thử nghiệm 5 bài Toán nâng cao lớp 9 (đại số, hình học, số học) bằng tiếng Việt: kiểm tra độ chính xác và khả năng xuất công thức LaTeX chuẩn cho KaTeX.
- [ ] Thử nghiệm prompt guardrail: yêu cầu chỉ gợi ý từng bước, **không** đưa ngay đáp án cuối.
- [ ] Thử nghiệm 3 bài Đọc hiểu KHTN: kiểm tra khả năng giải thích lập luận logic từ ngữ liệu mới.

## 4. Hiệu năng, Chi phí & Fallback
- [ ] Đo độ trễ trung bình và P95 cho mỗi lượt gợi ý (mục tiêu < 15 giây; vượt ngưỡng kích hoạt fallback về `static_hint_latex`).
- [ ] Ước lượng số token đầu vào/đầu ra và chi phí trung bình cho 1 phiên luyện tập 20 phút.
- [ ] Quyết định Go / Adapt / Replace vào cuối Tuần 2 (nếu DeepTutor quá nặng hoặc thiếu API, chuyển `AITutorPort` sang wrapper LLM trực tiếp + RAG trên học liệu đã duyệt).
