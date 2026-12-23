# Đánh giá và kiểm định học thuật Blueprint

## Phạm vi đã triển khai

- Native DeepTutor không còn tự gán Subject thành Domain hoặc Chapter thành Topic. Bản chưa có taxonomy rõ ràng giữ trạng thái `UNRESOLVED` và bị chặn trước khi duyệt. `BlueprintApply` chỉ liên kết Domain/Topic khớp duy nhất danh mục hiện có.
- Skill và learning objective được tách trong contract versioned `LessonContent.ContentJson`. Interactive adapter ưu tiên đọc objective riêng. Objective giữ Skill IDs và source evidence; không tự sinh tiêu chí đánh giá.
- Skill prerequisite chỉ được lưu từ ánh xạ tường minh giữa hai skill, có evidence và dấu vết duyệt. Quan hệ tự tham chiếu, trùng và chu trình bị từ chối.
- Coverage phân biệt text match với review quyết định. Academic Manager đánh giá source alignment, instructional coverage và academic correctness, rồi gắn block evidence. Sửa nội dung mở lại coverage của toàn bộ source.
- Claim review tách `MachineResult` khỏi quyết định người duyệt. Publication chỉ nhận claim `SUPPORTED` với nguồn/trang/đoạn và citation `VERIFIED`. `ACCEPTED_UNRESOLVED` vẫn có thể lưu ở bước review nhưng không qua publication gate.
- Blueprint UI có thao tác xác nhận taxonomy, đánh giá ba chiều coverage, ánh xạ skill prerequisite và kiểm tra claim evidence.

## Kiểm thử

- Unit/regression tests bao phủ fallback taxonomy, phân tách objective, map prerequisite/cycle, coverage dimensions và invalidation, claim evidence, citation/publication.
- Test giao diện xác nhận các quyết định taxonomy, coverage và prerequisite được gửi trong revision payload.
- Backend `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore` đạt 239 passed, 8 skipped.
- Frontend `npm test -- --run` đạt 129/129; `npm run build` thành công.

## Giới hạn còn lại

- Không tạo migration hoặc sửa dữ liệu SQL. Tám test tích hợp SQL bị skip và chưa có kiểm tra schema/live DB trong phiên này.
- Candidate list taxonomy chưa được nạp vào màn Blueprint. Manager có thể nhập lựa chọn, còn bước Apply xác nhận tên với canonical catalog hiện có. Nếu Domain/Topic chưa tồn tại, cần tạo qua quy trình quản trị taxonomy hiện có trước khi duyệt Blueprint.
- LearningObjective và mapping skill–objective đang nằm trong JSON versioned của LessonContent. Chưa thêm bảng `LearningObjective` hoặc quan hệ `LessonSkill`; nhiều skill ở mức exam component vẫn dùng quan hệ hiện có.
- Kiểm định tính đúng học thuật và claim là quyết định có kiểm toán của người quản lý. Không có bộ chứng minh toán tự động hoặc golden suite đầy đủ cho ba chủ đề Toán 9 được yêu cầu trong tài liệu thiết kế.
- CodeGraph được dùng để truy vết call path và file liên quan. Công cụ trả nguồn theo truy vấn, tối đa 12 file mỗi lượt, nên không đọc toàn bộ `backend/src`.
