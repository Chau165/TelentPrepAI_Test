# Báo cáo Main Flow 1 — Nâng chất lượng upstream & giảm tải rà soát

## 1. Thông tin nhiệm vụ

- **Loại:** BUG FIX / FEATURE IMPROVEMENT.
- **Phạm vi:** truy vết generation → contract → mapping → persistence → validation → UI cho cuốn mẫu Toán 9 (`bk_0f9cda6c9f`, trang `pg_3f35a435b0`, chương `ch_2aeff61373`, DeepTutor 1.7.7) và sửa các lỗi có bằng chứng ở phía TalentPrep; giảm khối lượng rà soát của Academic Manager bằng khử trùng/nhóm ngoại lệ và tách quyết định bắt buộc khỏi lưu ý.
- **Nhánh/HEAD:** `fix/mainflow1-deeptutor-v3-integration-20261225`, HEAD ban đầu `fa5c675`; thay đổi P1 hiện ở working tree, chưa commit/push. Các mục untracked có từ trước (`artifacts/`, `backend/src/.codegraph/`, báo cáo audit cũ, `tatus`) giữ nguyên.
- **Trạng thái correction P1:** **NEEDS_EVIDENCE** — contract/consumer đã sửa, test producer/consumer tự động đạt; chưa có LLM-generated Mathematics artifact thực tế vì runtime 8001 là tiến trình cũ và không được restart trong phiên. **Trạng thái Main Flow 1 tổng thể:** **NEEDS_EVIDENCE**; AC-01 chưa thể PASS trước khi chạy producer mới và xác minh canonical taxonomy trên curriculum thật. AC-07/AC-08 vẫn chờ owner runtime.

## 2. Kết quả nghiệp vụ và nguyên nhân gốc (có bằng chứng)

Luồng chính giữ nguyên 5 bước và giao diện 3 tab. Khác biệt đợt này nằm ở chất lượng dữ liệu đưa vào vòng rà soát và cách đếm/nhóm ngoại lệ.

### 2.1 Taxonomy/skills trống — upstream không phát, không phải consumer làm mất

- Payload thô của cả 5 trang (runtime DeepTutor tại chỗ: `workspace/book/book_bk_0f9cda6c9f/pages/*.json`) chỉ có khóa `id, book_id, chapter_id, title, learning_objectives, content_type, status, order, blocks, links, parent_page_id, error, timestamps` — **không có bất kỳ trường taxonomy/domain/topic/skills nào**. Spine cũng không chứa domain/topic ở bất kỳ nút nào (quét toàn bộ cây).
- Consumer (`DeepTutorContract.ReadTaxonomy`) đọc đúng các khóa đó và báo `TAXONOMY_UNRESOLVED` — không có lỗi mapping phía TalentPrep cho domain/topic.
- Tuy nhiên spine có dữ liệu kỹ năng xác định được: `dependency_evidence.nodes` (8 nút có `id/label/description/chapter_id`) và mỗi chương có `covers` trỏ tới các nút đó. Consumer trước đây bỏ qua hoàn toàn dữ liệu này → 0 kỹ năng.
- Producer runtime package khai báo DeepTutor 1.7.7, editable source URL `file:///P:/TelentPrepAI_Test/vendor/deeptutor`; process 8001 chạy `P:\TalentPrepAI-DeepTutor-Runtime\venv\Scripts\deeptutor.exe serve --host 127.0.0.1 --port 8001` (PID hiện là 10488; PID file 15104 stale). Active path là `book/agents/spine_synthesizer.py` + `prompts/{en,zh}/spine_synthesizer.yaml`, không phải legacy `spine_agent.py`. Raw contract cũ không có taxonomy. Producer prompt/model chưa có taxonomy fields và engine chưa propagate chapter metadata tới page.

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

## 3. Thay đổi đã thực hiện

| File | Thay đổi |
|---|---|
| `Academic/DeepTutorContract.cs` | `EvaluateAnchorShape`: chấp nhận KB đặt trong `ref` khi `kb_name` rỗng (xác định, không bịa). Thêm `SkillsFromSpineCovers`: suy ra skill proposals từ `covers` → `dependency_evidence.nodes` (chỉ khi upstream không gửi kỹ năng tường minh; không tạo domain/topic, không đánh dấu resolved). |
| `Academic/LessonBlock.cs` | `NormalizeAnchor`: chuẩn hóa `kb_name` từ `ref` ngay tại ingestion (dùng cho cả anchor cấp bài/block). |
| `Academic/BlueprintBook.cs` | `PageTaxonomy` nhận spine structure và dùng kỹ năng suy ra; `RefreshContractMetadata` mang kỹ năng suy ra vào bản nháp cũ qua đường “Rà lại metadata” sẵn có (không sinh lại toàn bộ); evidence pointer từ anchor mang `pdf_page` **chỉ khi** manifest của đúng trang đó chứa snippet (xác minh, không tin upstream mù quáng), đồng thời giữ `quote`. |
| `Academic/BlueprintReview.cs` | Thu hẹp false-pass: auto claim chỉ còn khi toàn bộ claim là văn bản nguồn nguyên văn (SOURCE_EXACT) hoặc cổng máy VERIFIED; auto citation đòi khớp nguyên văn snippet. Khử trùng exception COVERAGE theo `(source, pdfPage, label, excerpt)` (BLOCKING thắng khi trùng). Thêm `RequiredHumanDecisionCount`/`AdvisoryCount` tách quyết định bắt buộc khỏi lưu ý. |
| `Academic/LessonQuality.cs` | Kiểm định quiz xác định: thiếu câu hỏi/đáp án hoặc đáp án không nằm trong lựa chọn → BLOCKER; cấu trúc hợp lệ nhưng đáp án chưa kiểm chứng độc lập → REVIEW có thể giải quyết qua claim của block (auto hoặc ngoại lệ người có căn cứ); đã kiểm chứng → không còn issue. |
| `frontend/.../BlueprintPage.tsx` | Mirror các quy tắc trên; header/tổng quan hiện riêng “Quyết định bắt buộc” vs “Lưu ý bao hàm khi phê duyệt”; hàng đợi nhóm theo nguyên nhân chung (loại + mức) với tiêu đề nhóm ×n, vẫn drill-down từng mục. |
| Tests | `BlueprintReviewPolicyTests`: + false-pass thu hẹp, anchor `ref`, quiz theo cấu trúc, khử trùng coverage. `BlueprintTaxonomyResolverTests`: cập nhật chữ ký + test suy ra kỹ năng từ spine mà không bịa domain/topic. |

### P1 taxonomy correction (working tree; chưa commit)

| File | Thay đổi |
|---|---|
| `vendor/deeptutor/deeptutor/book/models.py` | Thêm schema tùy chọn `AcademicTaxonomyProposal` và `TaxonomySkillProposal`; `Chapter`/`Page` nhận `taxonomy`, trường `None` bị loại khỏi JSON để payload cũ giữ nguyên hình dạng. Không có canonical ID. |
| `vendor/deeptutor/deeptutor/book/prompts/{en,zh}/spine_synthesizer.yaml` | Cùng một spine planning call đề xuất domain/topic/skills/objectives có căn cứ từ proposal, source chunks, source manifest và concepts; giá trị thiếu chứng cứ phải để rỗng, cấm bịa ID/label. |
| `vendor/deeptutor/deeptutor/book/agents/spine_synthesizer.py` | `_coerce_chapters` chấp nhận và giới hạn schema taxonomy; output cũ không taxonomy vẫn hợp lệ. |
| `vendor/deeptutor/deeptutor/book/engine.py`, `compiler.py`, `api/routers/book.py` | `confirm_spine` truyền taxonomy tới page shell; persistence/API serialize qua Pydantic; `rename_chapter` hỗ trợ cập nhật metadata lên page không ghi đè section do user tạo; compiler có fallback từ chapter; endpoint chapter update có thể áp taxonomy cho draft cũ. |
| `backend/.../DeepTutorContract.cs` | `NormalizePage(..., taxonomyOwner)` đọc taxonomy page trước, rồi fallback chapter; taxonomy thiếu/sai vẫn `UNRESOLVED`. |
| `backend/.../BlueprintBook.cs` | `PageTaxonomy` nối taxonomy chapter cho page; merge trùng tên explicit skill và `covers` skill, giữ objectives/provenance. Canonical domain/topic resolver vẫn yêu cầu match duy nhất trong subject/domain; taxonomy producer chỉ là `PROPOSED`, không tự resolve/approve. |
| Tests | DeepTutor tests cho chapter→page/storage/JSON và metadata update giữ nguyên block body; TalentPrep tests cho subject fixture Khoa học tự nhiên, backward compatibility, malformed taxonomy, dedup/provenance và resolver scope. |

**Hợp đồng trước:** page có `learning_objectives` nhưng không có domain/topic/skills; spine chapter chỉ có objectives/covers. **Sau:** chapter planning có `taxonomy: {domain, topic, skills:[{name, objectives}]}`; chapter/page API dùng cùng shape, objectives gốc vẫn ở `learning_objectives`. Field tùy chọn cho tương thích sách cũ. Model output là proposal, không phải canonical ID hay approval.

Hành vi giữ nguyên: upload/KB, sinh sách DeepTutor, 3 tab + sửa bài, phân biệt trang AI/PDF, phân loại công thức, cổng duyệt/coverage manifest, vô hiệu khi sửa, tạo lại từng bài, HTML tùy ý tiếp tục bị vô hiệu, hook Interactive Builder.

## 4. Kiểm chứng thực tế

### 4.1 Trước/sau trên cuốn mẫu (định nghĩa đếm được đối chứng từ dữ liệu đã lưu)

| Chỉ số | Trước | Sau (cùng dữ liệu thô) | Ghi chú |
|---|---|---|---|
| Mục coverage “cần rà soát” | 65 (13×5 bài) | 13 mục duy nhất | Khử trùng theo danh tính mục tiêu nguồn; gate manifest không đổi |
| Kỹ năng/bài | 0 | 9 fallback proposals (1+2+2+2+2 theo chương) từ `covers` trên payload legacy | Không phải live taxonomy output; domain/topic legacy vẫn trống |
| Chương có tập anchor bị gắn Malformed | 5/5 | 0/5 (mọi anchor khớp KB sau fallback `ref`) | Đếm anchor hợp lệ: 13→25 trên toàn spine mẫu |
| Số quyết định người dùng phải xử lý | Không tách khỏi 184 exception thô | Tách riêng: bắt buộc vs lưu ý (taxonomy/coverage/tiên quyết) | Số liệu UI cũ (45/81…) dùng định nghĩa khác, không cộng dồn |

### 4.2 Kiểm thử tự động

- Backend (baseline trước taxonomy correction): **307 passed, 1 skipped** (`Category!=SqlServerCrud`); không chạy lại toàn suite trong phiên này.
- Frontend: **138 passed (13 files)**; `npm run build` đạt.
- API đang chạy của người dùng: `/health` và `/ready` đều 200 (DB connected), DeepTutor cổng 8001 trả 200 — nhưng đó là binary cũ khởi động trước các sửa đổi đợt này; phiên này không khởi động lại API của người dùng và không có thông tin đăng nhập test-role nên luồng duyệt/xuất bản authenticated không được chứng thực trực tiếp (AC-07/AC-08 NOT RUN).

### 4.3 P1 producer/consumer checks

- RED: consumer test ban đầu thất bại vì producer chapter taxonomy chưa được đọc (`Expected Vật lý; Actual empty`). Sau mapping correction, taxonomy test group đạt.
- Producer: `P:\TalentPrepAI-DeepTutor-Runtime\venv\Scripts\python.exe -m pytest tests/book/test_spine_synthesizer.py tests/book/test_engine_stage_transitions.py -q` → **29 passed**. Bao gồm contract coercion, backward compatibility, page creation/storage/JSON và metadata refresh không thay block body.
- Consumer: `dotnet test src/TPAI.Tests/TPAI.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~BlueprintTaxonomyResolverTests|FullyQualifiedName~BlueprintReviewPolicyTests|FullyQualifiedName~DeepTutorObjectivesContractTests|FullyQualifiedName~BlueprintPublicationPolicyTests" --logger "console;verbosity=minimal"` → **41 passed, 0 failed**. NuGet vulnerability feed warning NU1900 do mạng; không ảnh hưởng test/build.
- Runtime API contract: schema Pydantic của Chapter/Page liệt kê `taxonomy`; live API 8001 không restart và không được dùng làm bằng chứng output mới. **Live LLM artifact NOT RUN.** Không có raw JSON do producer mới sinh; test fixture không được ghi nhầm thành bằng chứng runtime.
- TAX-01–TAX-07: **chưa thể báo PASS theo từng ID**. Checkout không có định nghĩa/expected evidence cho bảy mã này; không gán test fixtures vào ID bằng suy luận. Automated regression coverage được liệt kê độc lập ở trên; mọi live/runtime acceptance còn chờ owner và checklist TAX gốc.
- `git diff --check` đạt. `IMPLEMENTATION_REPORT_TEMPLATE.md` không có trong checkout (đã tìm toàn repo); report giữ cấu trúc consolidated hiện có.

### 4.4 Acceptance checklist (8 tiêu chí)

| ID | Kỳ vọng | Thực tế | Kết quả | Bằng chứng |
|---|---|---|---|---|
| AC-01 | Bài học có domain/topic/skill/objectives hợp lệ | Producer contract/prompt và consumer mapping đã hỗ trợ taxonomy; consumer test fixture đọc domain/topic/skills nhưng vẫn đánh dấu PROPOSED. Chưa có output LLM mới trên Toán 9, chưa resolve được từng proposal với canonical subject/domain/topic/skills đang có, nên cấu trúc thật và blocker UI của sách mẫu chưa được chứng minh loại bỏ. | **NOT RUN** | 41 test consumer regression + 29 test producer regression; không có live producer JSON. Giữ blocker đến owner runtime acceptance. |
| AC-02 | Kiến thức lõi chính xác, nhất quán nguồn | Nội dung mẫu được ghi nhận bởi brief là “mostly correct” với vài lỗi trình bày (thiếu a≠0 ở định nghĩa liên quan, lặp bảng). Đợt này không sinh lại nội dung và không thực hiện đối chiếu nguồn–bài toàn diện; claim paraphrase vẫn ở trạng thái cần rà soát thay vì tự động đạt | **NOT RUN** | Checkpoint đã phân tích; không có báo cáo đối chiếu nguồn toàn bài |
| AC-03 | Bằng chứng truy vết được, không bịa | Anchor `ref` được chuẩn hóa xác định; `pdf_page` của anchor chỉ được tin khi manifest của trang đó chứa snippet; trang AI và công thức vẫn bị loại khỏi tham chiếu nguồn; false-pass containment đã loại bỏ | **PASS** | Đếm anchor trên spine thô (mục 2.2); unit tests anchor + false-pass |
| AC-04 | Câu hỏi chấm điểm được kiểm định đúng mức | Kiểm định cấu trúc xác định (thiếu đáp án/đáp án ngoài lựa chọn → BLOCKER không bypass); quiz hợp lệ chưa kiểm chứng đáp án là REVIEW giải quyết qua claim có căn cứ; đã kiểm chứng thì hết issue | **PASS** | Unit `QuizStructureDeterminesBlockingVersusReviewSeverity` (mức chính sách; chưa phải bằng chứng trực tiếp trên DB) |
| AC-05 | Không còn blocker học thuật thật trong chương trình đã chấp nhận | Chương trình mẫu **chưa được chấp nhận**: vẫn còn STRUCTURE blocking do thiếu domain/topic (AC-01) và cổng coverage manifest nguyên trạng. Không có bypass nào được tạo ra | **NOT RUN** | Phân tích checkpoint + cổng `RequireReady`/`RequireCoverage` không nới lỏng |
| AC-06 | Quản lý không xử lý lỗi kỹ thuật, không rà lại mục đã kiểm chứng đủ | Lỗi kỹ thuật bị loại khỏi hàng đợi người dùng: anchor giả-malformed 5/5 chương → 0; coverage 65 → 13; kỹ năng tự suy ra 0 → 9; số bắt buộc tách khỏi lưu ý + nhóm theo nguyên nhân. Judgement học thuật thật (claim paraphrase, đáp án quiz, domain/topic) vẫn ở lại với người | **PASS** | Mục 4.1 + unit/FE tests (nhóm theo nguyên nhân, đếm bắt buộc/lưu ý) |
| AC-07 | Duyệt/xuất bản qua API + DB thật | **NOT RUN**: API đang chạy là binary cũ; phiên này không có thông tin đăng nhập test-role và không khởi động lại tiến trình của người dùng. Đường duyệt/xuất bản giữ nguyên code cũ vốn có test SQL opt-in (chưa chạy ở đây) | **NOT RUN** | `/health`, `/ready` 200 trên tiến trình cũ |
| AC-08 | Interactive Builder nhận đúng phiên bản đã duyệt + kỹ năng | **NOT RUN** (cùng lý do như AC-07). Code hook không thay đổi; cần kiểm chứng sau khi khởi động lại API bản mới: mở hoạt động từ bài đã duyệt và đối chiếu revision/skills trong DB | **NOT RUN** | Không đổi code handoff đợt này |

**Ghi nhận sau P1:** 3/8 PASS (AC-03, AC-04, AC-06), 0 FAIL, 5 NOT RUN (AC-01, AC-02, AC-05, AC-07, AC-08). AC-01 chuyển từ FAIL sang NOT RUN vì source code có thể biểu diễn/mapping proposal nhưng chưa có producer output thực tế/canonical resolution evidence; không phải là PASS.

## 5. Blocker còn lại và việc deferred

1. **AC-01 cần bằng chứng runtime/canonical:** producer đề xuất tại chapter-level trong một spine call; page chính thừa hưởng taxonomy. Consumer ưu tiên page metadata, fallback chapter metadata, resolve domain theo subject và topic theo domain hiện có, không tự tạo domain/topic. Approval hiện tại có thể tạo Skill nếu không có skill trùng chính xác dưới topic; việc đổi semantics này không nằm trong correction và cần owner review nếu yêu cầu cấm tuyệt đối auto-create skill. Run một sample Toán bằng runtime mới, lưu response JSON; chạy metadata refresh draft; kiểm tra mọi proposal/canonical relationship và review list. Chưa thực hiện vì API producer đang chạy cũ. Cần checklist TAX-01–TAX-07 gốc để đóng từng mã; tài liệu này không tự suy diễn định nghĩa mã.
2. **Chứng thực trực tiếp (AC-02/05/07/08):** owner dừng tiến trình theo thao tác vận hành đã được phê duyệt, build/start backend mới, cấp tài khoản Academic Manager test-role; sau đó chạy flow nêu mục 7. Không có tài khoản/ủy quyền restart trong phiên này.
3. **Giữ nguyên có chủ đích:** claim paraphrase không có neo nguyên văn vẫn cần người rà soát; đáp án quiz chưa kiểm chứng độc lập vẫn là REVIEW; không nới cổng phủ sóng/duyệt để đạt chỉ số.

## 6. Kết luận và hành động kế tiếp

**NEEDS_EVIDENCE.** Focused taxonomy correction implemented and automated checks pass, but Main Flow 1 is not DONE. AC-01 remains NOT RUN pending real output from corrected producer plus canonical taxonomy verification. Approval/publication/Interactive Builder checks are still owner-controlled. No owner process was stopped/restarted; no database material was changed; no push/deploy occurred.

## 7. Hướng dẫn owner runtime acceptance

**Trạng thái/điều kiện:** source tree `P:\TelentPrepAI_Test\vendor\deeptutor` được runtime venv cài dạng editable (`direct_url.json` xác nhận), nhưng process 8001 đang chạy source cũ. Chỉ owner restart; không gửi credential trong report. Test backend build tạo `backend/src/TPAI.Api/bin/Release/net8.0/TPAI.Api.dll`; lệnh khởi chạy phải dùng chính startup/profile/env/connection string hiện hành của owner, chưa hardcode vì checkout không có profile vận hành đủ căn cứ.

1. Đóng/dừng DeepTutor 8001 qua launcher đang sở hữu nó (PID file hiện stale: ghi 15104, process listener đã quan sát PID 10488; xác minh lại ngay trước thao tác). Lệnh service đã kiểm chứng: `P:\TalentPrepAI-DeepTutor-Runtime\venv\Scripts\deeptutor.exe serve --host 127.0.0.1 --port 8001`. Không restart live process từ agent.
2. Sau khi owner dừng `TPAI.Api` theo quy trình vận hành, build: `dotnet build P:\TelentPrepAI_Test\backend\src\TPAI.Api\TPAI.Api.csproj -c Release --no-restore`. Khởi động lại bằng cùng launch profile/environment/connection string mà owner hiện dùng; lệnh chính xác để start chưa được chứng minh trong checkout, không thay bằng profile đoán.
3. Xác minh DeepTutor import path/version: `P:\TalentPrepAI-DeepTutor-Runtime\venv\Scripts\python.exe -c "import deeptutor; import importlib.metadata as m; print(m.version('deeptutor')); print(deeptutor.__file__)"`. Mong đợi `1.7.7` và `P:\TelentPrepAI_Test\vendor\deeptutor\deeptutor\__init__.py`.
4. Sách Toán mẫu cũ không được thay đổi tự động khi restart. Tạo một draft/test book mới từ đúng source/KB. `POST /api/books/confirm-proposal` chỉ xác nhận proposal và sinh spine; lưu raw response JSON gồm `spine.chapters[*].taxonomy`, sau đó dùng `POST /api/books/confirm-spine` trên draft test để tạo page shells, rồi xác minh `GET /api/books/{book_id}/spine` và page endpoints trả taxonomy page kế thừa. Nếu chỉ thử consumer trên book draft hiện có, `PATCH /api/books/{book_id}/chapters/{chapter_id}` nhận `taxonomy` đã được Academic Manager/source evidence xác nhận; thao tác tăng revision. Không chạy `rebuild_book` trên sách mẫu vì xóa page/reset progress. Owner chạy TalentPrep “Rà lại metadata” trên draft, đối chiếu body/block/revision trước-sau và xác nhận bản APPROVED không bị ghi đè; không sửa SQL trực tiếp.
5. Trong Academic Manager, mở generation job/book Toán test; xem Domain, Topic, từng Skill + objective, trạng thái taxonomy và STRUCTURE blocker. Đối chiếu từng label với canonical domain của subject Toán và canonical topic của domain. Chỉ xác nhận AC-01 khi mọi proposal đúng, skills không lệch topic/grade và mọi blocker STRUCTURE đã biến mất nhờ dữ liệu hợp lệ; proposal không tự approval.
6. Tiếp tục checklist hiện hữu: AC-02 source review; AC-03 evidence; AC-04 quiz; AC-05 blockers; AC-06 workload; AC-07 approve→publish qua API/DB thật; AC-08 mở Interactive Builder và xác minh published revision/skills. Không coi unit tests là bằng chứng end-to-end; chỉ đổi từng AC sau khi có artifact/request/response/DB-backed evidence.

Lệnh backend test taxonomy/regression đã chạy trong phiên: `dotnet test src/TPAI.Tests/TPAI.Tests.csproj -c Release --no-restore --filter "FullyQualifiedName~BlueprintTaxonomyResolverTests|FullyQualifiedName~BlueprintReviewPolicyTests|FullyQualifiedName~DeepTutorObjectivesContractTests|FullyQualifiedName~BlueprintPublicationPolicyTests" --logger "console;verbosity=minimal"` (41 passed).
