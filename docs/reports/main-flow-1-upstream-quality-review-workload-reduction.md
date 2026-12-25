# Báo cáo Main Flow 1 — Nâng chất lượng upstream & giảm tải rà soát

## 1. Thông tin nhiệm vụ

- **Loại:** FEATURE IMPROVEMENT.
- **Phạm vi:** truy vết generation → contract → mapping → persistence → validation → UI cho cuốn mẫu Toán 9 (`bk_0f9cda6c9f`, trang `pg_3f35a435b0`, chương `ch_2aeff61373`, DeepTutor 1.7.7) và sửa các lỗi có bằng chứng ở phía TalentPrep; giảm khối lượng rà soát của Academic Manager bằng khử trùng/nhóm ngoại lệ và tách quyết định bắt buộc khỏi lưu ý.
- **Nhánh/HEAD:** `fix/mainflow1-deeptutor-v3-integration-20261225` tại `a0462b7` + các thay đổi chưa commit của đợt này (8 file, xem mục 3). **Không push** đợt này theo brief.
- **Trạng thái cuối:** **NEEDS_FIX** (xem mục 6 — AC-01 còn blocker đã xác nhận ở upstream; AC-07/AC-08 chưa chứng thực trực tiếp).

## 2. Kết quả nghiệp vụ và nguyên nhân gốc (có bằng chứng)

Luồng chính giữ nguyên 5 bước và giao diện 3 tab. Khác biệt đợt này nằm ở chất lượng dữ liệu đưa vào vòng rà soát và cách đếm/nhóm ngoại lệ.

### 2.1 Taxonomy/skills trống — upstream không phát, không phải consumer làm mất

- Payload thô của cả 5 trang (runtime DeepTutor tại chỗ: `workspace/book/book_bk_0f9cda6c9f/pages/*.json`) chỉ có khóa `id, book_id, chapter_id, title, learning_objectives, content_type, status, order, blocks, links, parent_page_id, error, timestamps` — **không có bất kỳ trường taxonomy/domain/topic/skills nào**. Spine cũng không chứa domain/topic ở bất kỳ nút nào (quét toàn bộ cây).
- Consumer (`DeepTutorContract.ReadTaxonomy`) đọc đúng các khóa đó và báo `TAXONOMY_UNRESOLVED` — không có lỗi mapping phía TalentPrep cho domain/topic.
- Tuy nhiên spine có dữ liệu kỹ năng xác định được: `dependency_evidence.nodes` (8 nút có `id/label/description/chapter_id`) và mỗi chương có `covers` trỏ tới các nút đó. Consumer trước đây bỏ qua hoàn toàn dữ liệu này → 0 kỹ năng.
- Producer (`vendor/deeptutor`, editable install đang chạy) không có trường taxonomy trong `Page`/`Chapter` model (`deeptutor/book/models.py`) và prompt của `spine_agent` chỉ yêu cầu `learning_objectives`. Đây là thiếu hụt của producer, không thể bịa ở consumer.

### 2.2 Anchor chương bị đánh dấu malformed giả — producer đặt KB vào `ref`

- Cả 5 chương substantive đều có anchor mà `kb_name` rỗng nhưng `ref` chứa đúng tên KB (`tpai-a33f…`). Consumer chỉ kiểm tra `kb_name` → toàn bộ tập anchor bị đánh dấu Malformed → `SOURCE_ANCHOR_INVALID` + `CHAPTER_SOURCE_ANCHOR_INVALID` cho mọi bài, dù có anchor hợp lệ.
- Đếm trên spine thô: anchor hợp lệ/chương theo luật cũ là 2/5, 4/7, 3/5, 3/5, 1/3; với fallback `ref` thì 5/5, 7/7, 5/5, 5/5, 3/3.

### 2.3 Bằng chứng trang PDF có sẵn nhưng consumer bỏ qua

- Anchor upstream mang `pdf_page`, `quote`, `span`, `chunk_id`, `document_sha256`. Consumer trước đây chỉ tạo pointer không trang từ anchor; trang thật chỉ đến từ `SourceCoverage.Match` (yêu cầu snippet nguyên văn nằm trong block đã sinh và duy nhất trong PDF) nên gần như trống trên cuốn mẫu (chỉ quiz khớp trang 6).

### 2.4 Coverage nhân 5 lần

- 13 mục tiêu coverage cấp nguồn được lưu lặp trên cả 5 bài = 65 mục “cần rà soát” trong UI, dù đó là 13 mục duy nhất (đếm trực tiếp trên checkpoint đã lưu). Đây là phình số do lưu trữ, không phải 65 quyết định thật.

### 2.5 Quiz luôn BLOCKER vô điều kiện

- `LessonQuality` gắn `QUIZ_UNVERIFIED/BLOCKER` cho mọi block quiz bất kể cấu trúc/đáp án, và không có đường nào trong UI xử lý được (kể cả khi claim của block đã được kiểm chứng). Cuốn mẫu có quiz ở mọi bài nên mọi bài đều bị chặn cứng.

### 2.6 Hai false-pass ở bộ phân loại đợt trước

- Claim tự động đạt chỉ vì một snippet nguyên văn nằm trong câu paraphrase (“matching excerpt proves whole claim”) và citation tự động đạt vì chứa/quan hệ chứa với snippet (“textual similarity proves location”). Cả hai đã được thu hẹp (mục 3).

## 3. Thay đổi đã thực hiện (toàn bộ phía TalentPrep; không sửa code DeepTutor/vendor)

| File | Thay đổi |
|---|---|
| `Academic/DeepTutorContract.cs` | `EvaluateAnchorShape`: chấp nhận KB đặt trong `ref` khi `kb_name` rỗng (xác định, không bịa). Thêm `SkillsFromSpineCovers`: suy ra skill proposals từ `covers` → `dependency_evidence.nodes` (chỉ khi upstream không gửi kỹ năng tường minh; không tạo domain/topic, không đánh dấu resolved). |
| `Academic/LessonBlock.cs` | `NormalizeAnchor`: chuẩn hóa `kb_name` từ `ref` ngay tại ingestion (dùng cho cả anchor cấp bài/block). |
| `Academic/BlueprintBook.cs` | `PageTaxonomy` nhận spine structure và dùng kỹ năng suy ra; `RefreshContractMetadata` mang kỹ năng suy ra vào bản nháp cũ qua đường “Rà lại metadata” sẵn có (không sinh lại toàn bộ); evidence pointer từ anchor mang `pdf_page` **chỉ khi** manifest của đúng trang đó chứa snippet (xác minh, không tin upstream mù quáng), đồng thời giữ `quote`. |
| `Academic/BlueprintReview.cs` | Thu hẹp false-pass: auto claim chỉ còn khi toàn bộ claim là văn bản nguồn nguyên văn (SOURCE_EXACT) hoặc cổng máy VERIFIED; auto citation đòi khớp nguyên văn snippet. Khử trùng exception COVERAGE theo `(source, pdfPage, label, excerpt)` (BLOCKING thắng khi trùng). Thêm `RequiredHumanDecisionCount`/`AdvisoryCount` tách quyết định bắt buộc khỏi lưu ý. |
| `Academic/LessonQuality.cs` | Kiểm định quiz xác định: thiếu câu hỏi/đáp án hoặc đáp án không nằm trong lựa chọn → BLOCKER; cấu trúc hợp lệ nhưng đáp án chưa kiểm chứng độc lập → REVIEW có thể giải quyết qua claim của block (auto hoặc ngoại lệ người có căn cứ); đã kiểm chứng → không còn issue. |
| `frontend/.../BlueprintPage.tsx` | Mirror các quy tắc trên; header/tổng quan hiện riêng “Quyết định bắt buộc” vs “Lưu ý bao hàm khi phê duyệt”; hàng đợi nhóm theo nguyên nhân chung (loại + mức) với tiêu đề nhóm ×n, vẫn drill-down từng mục. |
| Tests | `BlueprintReviewPolicyTests`: + false-pass thu hẹp, anchor `ref`, quiz theo cấu trúc, khử trùng coverage. `BlueprintTaxonomyResolverTests`: cập nhật chữ ký + test suy ra kỹ năng từ spine mà không bịa domain/topic. |

Hành vi giữ nguyên: upload/KB, sinh sách DeepTutor, 3 tab + sửa bài, phân biệt trang AI/PDF, phân loại công thức, cổng duyệt/coverage manifest, vô hiệu khi sửa, tạo lại từng bài, HTML tùy ý tiếp tục bị vô hiệu, hook Interactive Builder.

## 4. Kiểm chứng thực tế

### 4.1 Trước/sau trên cuốn mẫu (định nghĩa đếm được đối chứng từ dữ liệu đã lưu)

| Chỉ số | Trước | Sau (cùng dữ liệu thô) | Ghi chú |
|---|---|---|---|
| Mục coverage “cần rà soát” | 65 (13×5 bài) | 13 mục duy nhất | Khử trùng theo danh tính mục tiêu nguồn; gate manifest không đổi |
| Kỹ năng/bài | 0 | 9 proposals (1+2+2+2+2 theo chương) từ `covers` | Domain/topic vẫn trống (xem AC-01) |
| Chương có tập anchor bị gắn Malformed | 5/5 | 0/5 (mọi anchor khớp KB sau fallback `ref`) | Đếm anchor hợp lệ: 13→25 trên toàn spine mẫu |
| Số quyết định người dùng phải xử lý | Không tách khỏi 184 exception thô | Tách riêng: bắt buộc vs lưu ý (taxonomy/coverage/tiên quyết) | Số liệu UI cũ (45/81…) dùng định nghĩa khác, không cộng dồn |

### 4.2 Kiểm thử tự động

- Backend (Release): **307 passed, 1 skipped** (`Category!=SqlServerCrud`) — gồm 5 test mới đợt này.
- Frontend: **138 passed (13 files)**; `npm run build` đạt.
- API đang chạy của người dùng: `/health` và `/ready` đều 200 (DB connected), DeepTutor cổng 8001 trả 200 — nhưng đó là binary cũ khởi động trước các sửa đổi đợt này; phiên này không khởi động lại API của người dùng và không có thông tin đăng nhập test-role nên luồng duyệt/xuất bản authenticated không được chứng thực trực tiếp (AC-07/AC-08 NOT RUN).

### 4.3 Acceptance checklist (8 tiêu chí)

| ID | Kỳ vọng | Thực tế | Kết quả | Bằng chứng |
|---|---|---|---|---|
| AC-01 | Bài học có domain/topic/skill/objectives hợp lệ | Objectives có; skills nay suy ra từ spine (9 proposals, đã test). **Domain/topic vẫn trống**: upstream không phát ở bất kỳ đâu và consumer không được bịa; các bài vẫn dính STRUCTURE blocking cho tới khi quản lý chọn domain/topic chuẩn trong tab Học liệu | **FAIL** | Payload thô 5 trang + spine (không có khóa domain/topic); test `Skills_are_derived_from_spine_covers_without_inventing_domain_or_topic` |
| AC-02 | Kiến thức lõi chính xác, nhất quán nguồn | Nội dung mẫu được ghi nhận bởi brief là “mostly correct” với vài lỗi trình bày (thiếu a≠0 ở định nghĩa liên quan, lặp bảng). Đợt này không sinh lại nội dung và không thực hiện đối chiếu nguồn–bài toàn diện; claim paraphrase vẫn ở trạng thái cần rà soát thay vì tự động đạt | **NOT RUN** | Checkpoint đã phân tích; không có báo cáo đối chiếu nguồn toàn bài |
| AC-03 | Bằng chứng truy vết được, không bịa | Anchor `ref` được chuẩn hóa xác định; `pdf_page` của anchor chỉ được tin khi manifest của trang đó chứa snippet; trang AI và công thức vẫn bị loại khỏi tham chiếu nguồn; false-pass containment đã loại bỏ | **PASS** | Đếm anchor trên spine thô (mục 2.2); unit tests anchor + false-pass |
| AC-04 | Câu hỏi chấm điểm được kiểm định đúng mức | Kiểm định cấu trúc xác định (thiếu đáp án/đáp án ngoài lựa chọn → BLOCKER không bypass); quiz hợp lệ chưa kiểm chứng đáp án là REVIEW giải quyết qua claim có căn cứ; đã kiểm chứng thì hết issue | **PASS** | Unit `QuizStructureDeterminesBlockingVersusReviewSeverity` (mức chính sách; chưa phải bằng chứng trực tiếp trên DB) |
| AC-05 | Không còn blocker học thuật thật trong chương trình đã chấp nhận | Chương trình mẫu **chưa được chấp nhận**: vẫn còn STRUCTURE blocking do thiếu domain/topic (AC-01) và cổng coverage manifest nguyên trạng. Không có bypass nào được tạo ra | **NOT RUN** | Phân tích checkpoint + cổng `RequireReady`/`RequireCoverage` không nới lỏng |
| AC-06 | Quản lý không xử lý lỗi kỹ thuật, không rà lại mục đã kiểm chứng đủ | Lỗi kỹ thuật bị loại khỏi hàng đợi người dùng: anchor giả-malformed 5/5 chương → 0; coverage 65 → 13; kỹ năng tự suy ra 0 → 9; số bắt buộc tách khỏi lưu ý + nhóm theo nguyên nhân. Judgement học thuật thật (claim paraphrase, đáp án quiz, domain/topic) vẫn ở lại với người | **PASS** | Mục 4.1 + unit/FE tests (nhóm theo nguyên nhân, đếm bắt buộc/lưu ý) |
| AC-07 | Duyệt/xuất bản qua API + DB thật | **NOT RUN**: API đang chạy là binary cũ; phiên này không có thông tin đăng nhập test-role và không khởi động lại tiến trình của người dùng. Đường duyệt/xuất bản giữ nguyên code cũ vốn có test SQL opt-in (chưa chạy ở đây) | **NOT RUN** | `/health`, `/ready` 200 trên tiến trình cũ |
| AC-08 | Interactive Builder nhận đúng phiên bản đã duyệt + kỹ năng | **NOT RUN** (cùng lý do như AC-07). Code hook không thay đổi; cần kiểm chứng sau khi khởi động lại API bản mới: mở hoạt động từ bài đã duyệt và đối chiếu revision/skills trong DB | **NOT RUN** | Không đổi code handoff đợt này |

**Ghi nhận:** 3/8 PASS (AC-03, AC-04, AC-06), 1 FAIL (AC-01), 4 NOT RUN (AC-02, AC-05, AC-07, AC-08).

## 5. Blocker còn lại và việc deferred

1. **AC-01 (blocker chính, phía producer):** DeepTutor phải phát domain/topic (và nên phát cả skills tường minh trên trang). Vị trí chính xác: `vendor/deeptutor/deeptutor/book/models.py` (thêm trường taxonomy cho `Page`/`Chapter`), prompt/schema trong `book/agents/spine_agent.py` và luồng tạo trang trong `book/engine.py`/`page_planner.py`; phía TalentPrep chỉ cần đọc thêm khóa mới trong `ReadTaxonomy`. Việc sửa prompt cần sinh lại **một trang** để chứng minh trước khi áp dụng hàng loạt — chưa thực hiện trong đợt này vì ngoài phạm vi sửa đổi đã kiểm chứng được tại chỗ.
2. **Chứng thực trực tiếp (AC-02/05/07/08):** cần (a) khởi động lại API bằng bản build mới (dừng tiến trình `TPAI.Api` đang chạy trước — đây cũng là nguyên nhân lỗi khóa DLL đã gặp), (b) một tài khoản Academic Manager test-role, (c) thực hiện: mở chương trình Toán 9 mẫu → chạy “Rà lại metadata” để nhận kỹ năng suy ra → đặt domain/topic chuẩn cho 5 bài → xử lý hàng đợi → duyệt → xuất bản → kiểm tra Interactive Builder nhận đúng revision. Các bước này không được thay bằng thao tác DB trực tiếp.
3. **Giữ nguyên có chủ đích:** claim paraphrase không có neo nguyên văn vẫn cần người rà soát; đáp án quiz chưa kiểm chứng độc lập vẫn là REVIEW; không nới cổng phủ sóng/duyệt để đạt chỉ số.

## 6. Kết luận và hành động kế tiếp

**NEEDS_FIX.** Phần TalentPrep đã loại bỏ các lỗi kỹ thuật có bằng chứng (anchor, coverage phình, kỹ năng mất, quiz kẹt cứng, false-pass) và giảm thật số việc của quản lý, nhưng tiêu chí AC-01 chưa đạt vì domain/topic không tồn tại ở upstream, và các tiêu chí cần chứng thực trực tiếp (AC-02/05/07/08) chưa có bằng chứng trong phiên này — không thể tuyên bố DONE.

Hành động nhỏ nhất tiếp theo: (1) thêm taxonomy vào contract producer trong `vendor/deeptutor` và sinh thử **một** trang để chứng minh; (2) khởi động lại API bản mới bằng tài khoản test-role và đi hết luồng duyệt–xuất bản–Interactive Builder trên chương trình mẫu, bổ sung bằng chứng vào đúng báo cáo này. Sau khi AC-01..AC-08 đều có bằng chứng đạt, mới chuyển sang Web Interactive.
