# ADR-002: Cô lập lõi AI qua Hexagonal Adapter (`OpenAICompatibleTutorAdapter`) kèm Fallback tĩnh theo từng bước

- **Trạng thái:** Accepted (Updated)
- **Ngày:** 02/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Các API thực tế, độ ổn định, chi phí inference và khả năng phục vụ đa người dùng của dịch vụ LLM bên ngoài (`ckey.vn` / DeepSeek / OpenAI-compatible endpoints hoặc `HKUDS/DeepTutor`) có thể biến động hoặc gián đoạn mạng. Đồng thời, trong quá trình làm bài kiểm tra đầu vào (`PLACEMENT`) hoặc thi thử (`MOCK_EXAM`) đang ở trạng thái `IN_PROGRESS`, học sinh không được phép sử dụng trợ lý AI.

## Quyết định
1. **Hexagonal Port & Adapter:** Toàn bộ tương tác AI đi qua interface `IAITutorPort` đặt trong `TPAI.Module.Learning`. TPAI sở hữu hoàn toàn mô hình dữ liệu học tập chuẩn (`EvidenceRecord`, `MasteryRecord`, `AiConversation`, `AiUsageLog`).
2. **Adapter tương thích OpenAI:** Cài đặt `OpenAICompatibleTutorAdapter` sử dụng `HttpClient` streaming (SSE) tới `LLM_BASE_URL` với `LLM_API_KEY` và `LLM_MODEL` (hỗ trợ ckey.vn / DeepSeek / OpenAI).
3. **Ngưỡng Timeout & Fallback theo từng bước:**
   - **Soft timeout:** 6–8 giây (mặc định 8 giây) để nhận phản hồi streaming đầu tiên.
   - **Hard timeout:** 15 giây cho toàn bộ lượt gọi API.
   - Khi xảy ra lỗi HTTP (503, 429, 5xx) hoặc vượt ngưỡng timeout, adapter tự động chuyển về `static_hint_latex` của **đúng bước hiện tại** trong `questions.steps_jsonb` (lấy qua `IQuestionProvider` theo cơ chế Dependency Inversion), không làm gián đoạn luồng luyện tập.
4. **Exam Lock Guard:** Mọi yêu cầu gọi AI Tutor đều kiểm tra trạng thái bài thi của học sinh; nếu có `PLACEMENT` hoặc `MOCK_EXAM` đang `IN_PROGRESS`, hệ thống từ chối với mã lỗi `EXAM_LOCK_ACTIVE` (HTTP 423 Locked).

## Hệ quả
- **Tích cực:** Dễ dàng thay đổi nhà cung cấp LLM qua cấu hình biến môi trường; trải nghiệm demo và học tập luôn an toàn kể cả khi nhà cung cấp AI gặp sự cố; bảo toàn tính nghiêm túc của kỳ thi thử/đầu vào.
- **Đánh đổi:** Ngân hàng câu hỏi bắt buộc chuẩn hóa `steps_jsonb` chứa `static_hint_latex` cho từng bước giải.
