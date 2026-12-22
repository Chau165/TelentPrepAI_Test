# Backlog triển khai và tiêu chí nghiệm thu

## P0 — trước khi tin cậy curriculum mới

- Chốt typed contract có version cho taxonomy, skill, objective, prerequisite và evidence; từ chối fallback mơ hồ hoặc buộc review.
- Thay `Targets()` heuristic bằng ingestion requirement extractor có source-span provenance và đánh giá được bằng bộ tài liệu đã gán nhãn. Giữ nguyên câu nguồn để reviewer đối chiếu.
- Tạo validator subject-agnostic cho skill/objective granularity, objective measurable, relation integrity, graph cycle và citation/source fidelity.
- Tách source coverage toàn tài liệu khỏi lesson-level coverage. Bắt buộc hiển thị từng target, evidence, trạng thái và lý do trong academic review.
- Thêm dataset đánh giá có tài liệu/đoạn nguồn và expected requirement/taxonomy/evidence được reviewer gán nhãn. Báo precision/recall và tỷ lệ abstain theo môn, không gộp một tỷ lệ duy nhất nếu corpus chưa cân bằng.

## P1 — persistence và liên kết Interactive Builder

- Thêm additive objective/evidence tables và Unit–Skill join; dual-write/read cùng reconciliation report.
- Cho phép reviewer sửa taxonomy/objective/prerequisite mà giữ source version, reviewer, timestamp và lý do.
- Bổ sung objective/evidence IDs vào canonical snapshot và activity spec, liên kết từng claim/activity với nguồn cùng curriculum revision/hash. Chặn stale references.
- Thêm UI xem source coverage, block/anchor, citations, taxonomy path và objective mapping trong academic review.
- Kiểm thử các activity renderer/grader hiện có bằng fixtures nhiều môn; kiểm tra publication gate, authorization và liên kết objective/evidence.

## P2 — đo lường và vận hành

- Theo dõi lỗi parser, unsupported claims, reviewer overrides, unresolved citations và thay đổi sau review theo version.
- Xây review sampling và drift checks khi thay DeepTutor/provider, parser hoặc taxonomy version.
- Chỉ dùng quality gate tự động khi ngưỡng được hiệu chuẩn trên dữ liệu gán nhãn và có audit trail.

## Tiêu chí nghiệm thu

- Một source requirement có thể truy ngược tới page/anchor/hash; coverage không được đánh `COVERED` chỉ nhờ chuỗi nằm trong câu phủ định.
- Mỗi objective là một kết quả quan sát được, được liên kết với skill và ít nhất một lesson/activity khi phù hợp; thiếu evidence được đưa vào review.
- Nhiều skill trong lesson không bị rơi khi ghi curriculum. Prerequisite edge có chủ đích, không cycle, và truy vấn ngược được.
- Cùng một contract/evaluator chạy được cho nhiều subject, locale và độ tuổi mà không bật rule riêng cho một môn.
- Publish chỉ xảy ra sau các phê duyệt học thuật và citation hiện hữu. Migration additive có test trên DB disposable, reconciliation và hướng rollback.
- End-to-end acceptance phải chạy với credentials/service thật, output DeepTutor thật và DB test được phê duyệt. Các điều kiện này chưa được đáp ứng trong audit.
