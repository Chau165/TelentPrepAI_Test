# Kiểm toán DeepTutor về chất lượng chương trình học

## Phạm vi và baseline

- Nhánh đích được kiểm tra là `main` tại `9143c42e037b4cb3f04da6bb900438abff75d28b`.
- Bản sửa làm việc nằm trong worktree riêng `P:\TelentPrepAI_Test__codex_deeptutor_audit`, nhánh `codex/deeptutor-curriculum-audit`, bắt đầu từ commit trên. Worktree gốc `P:\TelentPrepAI_Test` đang có thay đổi và tệp chưa theo dõi của người dùng nên được giữ nguyên.
- Tại baseline, worktree chính có thêm 12 commit so với `main`. Các tính năng Interactive Builder nằm trong worktree/nhánh đó chưa có trong baseline `main` được audit.
- Không có migration, cơ sở dữ liệu, dịch vụ DeepTutor hay deploy nào được thay đổi trong audit này.

## Tài liệu nguồn

PDF người dùng cung cấp có 7 trang, SHA-256 `F247BC5B729F38DE98F92A26036ACFBD130213B4E413AFA2D8924E49460A81B2`. Nội dung gồm phần mục tiêu học tập dạng bảng và nội dung về hàm bậc hai, phương trình bậc hai, hệ phương trình, bài tập và lời giải. Trích xuất văn bản cục bộ cho kết quả 1.027–1.615 ký tự mỗi trang.

Đối chiếu bằng bộ trích xuất PDF hiện có cho ra 13 dòng ứng viên theo quy tắc hiện tại. Đây chỉ là số ứng viên do heuristic tạo ra, không phải số mục tiêu trong tài liệu, số bài được tạo, hay tỷ lệ bao phủ. Các mục tiêu trong bảng ở trang 2 không được tách thành từng target độc lập bởi bộ nhận diện hiện tại. Không có bản sinh DeepTutor hiện hành gắn với PDF để so sánh đầu ra thực tế.

Một báo cáo cũ trong worktree gốc ghi nhận trạng thái ngày 19-12-2026, gồm 5 bài nháp, 6 trang DeepTutor và trích dẫn ở trạng thái chưa xác minh. Đó là snapshot lịch sử, không phải trạng thái runtime hiện tại. Runtime/KB và dữ liệu DB cần để tái lập snapshot không còn ở các đường dẫn đã ghi trong báo cáo. Vì vậy các quan sát đó không được dùng như kết quả chạy hiện tại.

## Luồng dữ liệu quan sát được

1. Người dùng chọn tài liệu/KB và nhập môn, khối/lớp trong luồng Blueprint. Môn và lớp là metadata đầu vào, không được suy ra độc lập từ nội dung nguồn.
2. DeepTutor được gọi qua `backend/src/TPAI.Module.ExamReadiness/Academic/DeepTutorClient.cs`. Bộ chuyển đổi ứng dụng tạo dữ liệu Blueprint từ phản hồi book/page/chapter, block, anchor và citation.
3. `BlueprintBook.PageTaxonomy` đọc taxonomy do provider trả về. Với trang native chỉ có `learning_objectives`, adapter yêu cầu anchor KB và sự hiện diện của mục tiêu trong chapter, rồi dùng môn làm domain, tiêu đề chapter làm topic và từng objective làm skill có objective trùng tên.
4. `SourceCoverage.Read` trích PDF. `Targets` tìm một số đầu dòng bằng regex. `Evaluate` dò chuỗi nguyên văn hoặc các cửa sổ sáu từ trong block bài học.
5. Blueprint giữ nội dung, taxonomy proposal, coverage, citation review, nguồn và hash trong JSON của academic flow. Chất lượng và phê duyệt được áp dụng trước khi ghi chương trình.
6. `BlueprintApply` tạo/cập nhật Subject → KnowledgeDomain → KnowledgeTopic → Skill và CurriculumUnit, đồng thời tạo prerequisite edges. Chỉ skill đầu tiên của mỗi lesson được gắn vào CurriculumUnit và dùng cho prerequisite của lesson.
7. Quy trình học thuật giữ trạng thái draft/approval/publication và quyết định review citation. Audit không ghi dữ liệu hay duyệt/xuất bản flow.
8. Interactive Builder không nằm trong commit `main` được kiểm tra. Tương thích với mã trong worktree gốc chỉ được đọc tham khảo, chưa xác nhận trên nhánh đích.

## Bằng chứng và giới hạn

Các tham chiếu chi tiết nằm trong [kiểm toán nguyên nhân](01-root-cause-audit.md). Mã nguồn là bằng chứng cho hành vi hiện tại. PDF là bằng chứng về cấu trúc tài liệu mẫu. Snapshot 19-12 là bằng chứng lịch sử. Không có live database, output DeepTutor mới, credentials hay dịch vụ để kiểm chứng E2E.

