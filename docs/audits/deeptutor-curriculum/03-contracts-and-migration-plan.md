# Hợp đồng dữ liệu và kế hoạch migration additive

## Ranh giới hợp đồng

1. **SourceDocument** gồm ID nội bộ, SHA-256, loại media, locale, metadata trích xuất và trạng thái parser. Mỗi lần sinh giữ nguyên hash nguồn bất biến.
2. **TaxonomyProposal** có subject ID, domain/topic IDs hoặc labels, locale, provenance, confidence và phiên bản taxonomy. Label hiển thị không làm khóa duy nhất.
3. **SkillProposal** có skill ID ổn định trong revision, tên/alias và objective IDs. Skill không được tạo bằng cách tự sao chép objective nếu provider không trả skill riêng. Fallback phải gắn `NEEDS_REVIEW`.
4. **LearningObjective** có text, action verb, tiêu chí quan sát được, độ phù hợp lớp, locale, source evidence IDs và trạng thái review. Không buộc Bloom taxonomy cụ thể nếu học liệu không cung cấp.
5. **PrerequisiteEdge** tham chiếu skill ID (hoặc objective ID nếu use case xác định rõ), kiểu quan hệ, rationale/evidence và revision. Validator bắt cạnh thiếu, cạnh trùng và cycle trước persistence.
6. **SourceEvidence** có document hash, trang/anchor/block, quote, relation (`SUPPORTS`, `CONTRADICTS`, `CONTEXT`) và quyết định review. Exact match chỉ là tín hiệu tự động.
7. **ActivityReadiness** tham chiếu lesson/skill/objective/evidence IDs cùng revision/hash. Activity không hợp lệ khi tham chiếu ID cũ hoặc lesson chưa được duyệt theo chính sách.

## Migration đề xuất, chưa chạy

- Thêm bảng `learning_objectives` liên kết skill, với locale, thứ tự và trạng thái, nhưng giữ nguyên chuỗi `Skill.LearningObjective`.
- Thêm bảng nối `curriculum_unit_skills` để một lesson/unit có nhiều skill. Giữ `CurriculumUnit.SkillId` làm cột compatibility.
- Thêm bảng `curriculum_source_evidence` cho objective/lesson evidence, trỏ tới source document ID + hash + page/anchor và trạng thái review. Không lưu credential hoặc signed URL.
- Giữ `SkillPrerequisites` làm normalized edge hiện có. Sửa writer để nhận ID tường minh; không tự mở rộng lesson edge thành mọi skill pair.
- Duy trì JSON Blueprint/History làm audit snapshot có schemaVersion. Không xóa lịch sử cũ.

## Triển khai an toàn

1. Kiểm tra DDL cho Postgres và SQL Server, FK/index, giới hạn Unicode, collation và migration ordering. Không tạo migration phá hủy.
2. Chạy migration additive chỉ trên database test dùng một lần, sau khi test fixture/contract có thể xác định expected row counts.
3. Backfill objective từ chuỗi cũ chỉ khi phân tách newline cho kết quả xác định. Lưu mapping nguồn legacy và không bịa evidence/ID semantic.
4. Tạo report đối chiếu số skill/unit/edge/objective, orphan, duplicate và hash. Rollback bằng cách ngừng dual-write và bỏ đọc bảng mới; chưa drop cột cũ.
5. Chạy dual-write trong transaction, dual-read có fallback, so sánh kết quả trong test. Chỉ sau review mới lập migration riêng để loại bỏ cột compatibility.
6. Giữ nguyên authorization, academic approval, citation reviewer/time/note, publication gate và giao dịch hiện hành.

Không có database credentials hoặc disposable DB trong lần audit này. Migration chưa được tạo/chạy và không có tuyên bố rằng dữ liệu production đã được backfill.

