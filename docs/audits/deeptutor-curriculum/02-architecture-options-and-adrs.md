# Phương án kiến trúc và quyết định đề xuất

## Mục tiêu thiết kế

- Tách môn, domain, topic, skill và objective thành khái niệm riêng có ID ổn định.
- Gắn objective và claim với span/page/block nguồn, hash tài liệu, nguồn sinh và quyết định review.
- Biểu diễn prerequisites theo ID có nghĩa rõ ràng và xác thực DAG.
- Giữ nguyên luồng draft → academic review → approval → publication, phân quyền và tương thích ngược trong thời gian chuyển đổi.
- Không giả định subject hoặc curriculum cụ thể. Chuẩn hóa Unicode/whitespace nhưng không xóa dấu tiếng Việt; lưu locale và alias thay vì làm mất tên gốc.

## Phương án

| Phương án | Lợi ích | Hạn chế/rủi ro |
|---|---|---|
| 1. Chỉ mở rộng Blueprint JSON | Thay đổi nhỏ, rollback đơn giản, không migration. Có thể bổ sung objective ID, provenance và validator. | Objective/evidence vẫn khó truy vấn; liên kết normalized với CurriculumUnit vẫn chỉ một skill; reporting và Interactive Builder cần đọc JSON. |
| 2. Mô hình chuẩn hóa mới ngay | Hỗ trợ truy vấn, tái sử dụng, nhiều skill/lesson, evidence và objective rõ ràng. | Migration/backfill phức tạp; dữ liệu hiện có thiếu objective ID và nguồn span; nguy cơ lệch JSON/DB nếu cutover một bước. |
| 3. Chuyển đổi theo giai đoạn, contract trước rồi schema additive | Khóa contract và validator trước; sau đó dual-write/dual-read; giữ cột cũ đến khi đối chiếu được. | Cần quản lý phiên bản contract và khoảng thời gian có hai biểu diễn. |

## ADR đề xuất

Chọn phương án 3. Đây là khuyến nghị, chưa áp migration. Trước tiên version contract Blueprint và thêm validator subject-agnostic. Kế tiếp thêm bảng objective/evidence và bảng nối CurriculumUnit–Skill theo kiểu additive. Giữ `Skill.LearningObjective`, `CurriculumUnit.SkillId`, `History` và dữ liệu citation hiện tại làm compatibility fields trong migration window. Không xóa hay đổi nghĩa cột cũ trong rollout đầu.

Adapter chỉ được sinh taxonomy fallback có confidence thấp và cờ review. Không tự đổi tên/merge skill đang dùng. Dữ liệu hiện hữu được backfill theo quy tắc tái lập, với report số hàng/ngoại lệ trước commit. Duyệt học thuật vẫn là điều kiện publish. Nếu contract mới không có source hash hoặc anchor hợp lệ, không được ghi nhận claim là source-derived.

## Tương thích với Interactive Builder hiện tại

`CanonicalLessonAdapter` tạo snapshot bất biến từ lesson đã duyệt, gồm skill IDs, danh sách objective dạng chuỗi, citations, source hash và lesson hash. Snapshot phát hiện fallback taxonomy và buộc quản lý học thuật xác nhận skill mapping khi duyệt activity. `InteractiveActivitySpec` giữ snapshot/curriculum/lesson IDs, lesson hash, skill IDs, objective strings và danh sách citation. Validator đối chiếu IDs/hash với snapshot.

Activity contract chưa có objective ID hoặc liên kết claim → objective → source anchor. Citation gate xác nhận source/curriculum/lesson được duyệt và citation có trạng thái review hợp lệ, nhưng không kết luận mỗi claim trong activity được đoạn nguồn hỗ trợ. Một số deterministic templates có nội dung minh họa dựng sẵn. Vì vậy contract mới cần giữ compatibility với các trường hiện hữu, thêm objective/evidence IDs theo version và buộc review nội dung template trước publish.

## Hợp đồng minh họa cho giai đoạn kế tiếp

```json
{
  "schemaVersion": 2,
  "source": { "documentId": "...", "sha256": "...", "locale": "vi-VN" },
  "taxonomy": {
    "subjectId": "...",
    "domain": { "id": "...", "label": "..." },
    "topic": { "id": "...", "label": "..." },
    "skills": [
      {
        "id": "...",
        "label": "...",
        "objectives": [
          {
            "id": "...",
            "text": "...",
            "action": "...",
            "successCriteria": "...",
            "sourceEvidenceIds": ["..."]
          }
        ]
      }
    ]
  },
  "prerequisites": [{ "skillId": "...", "requiresSkillId": "..." }],
  "evidence": [
    { "id": "...", "page": 1, "anchor": "...", "quote": "...", "relation": "SUPPORTS" }
  ],
  "review": { "state": "NEEDS_REVIEW", "reviewerId": null, "reviewedAt": null }
}
```

Contract trên minh họa trường cần có, chưa phải schema API đã được chốt. Production cần quy định ID generation, giới hạn, locale, alias, trạng thái review, citation và migration version trước khi triển khai.
