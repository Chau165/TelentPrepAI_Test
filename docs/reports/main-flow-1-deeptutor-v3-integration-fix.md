# Báo cáo sửa lỗi tích hợp DeepTutor V3 trong Main Flow 1 (TalentPrep AI)

## 1. Tổng quan

- **Loại tác vụ:** Sửa lỗi tích hợp tập trung (Bug Fix) — Main Flow 1 × DeepTutor V3 (gồm cả lỗi **42%** tại `PROPOSAL_CONFIRMED` và lỗi tiếp nối **77%** tại `COMPILING_PAGES 2/4`).
- **Phạm vi:** Điều tra, sửa nguyên nhân gốc và xác minh end-to-end thực tế trên hồ sơ Toán 9 của Quản lý học thuật (`c2342bf3-2274-435a-8acb-554d1e8a6310`), giữ nguyên cổng học thuật, điều kiện duyệt/xuất bản và các chỉnh sửa sẵn có trong working tree.
- **Nhánh Git cục bộ:** `fix/academic-integrity-remediation-20261224`
- **Commit nền cục bộ:** `bde53320696c693bc6d665e382a5c033dd5d01f7` (đối chiếu với commit GitHub đã rà soát `eff6c48742bd8f356ecfa861588ee472c5b0cdbf`, PR #12).
- **Trạng thái cuối cùng:** **`DONE`** (chính hồ sơ gốc `c2342bf3-2274-435a-8acb-554d1e8a6310` đã đạt `Revision = 1`, `COMPLETED / CONTENT_RETRIEVED`, `source_coverage = 14/14`, `academic_obligations = 17/17`, `NEEDS_REVIEW`, `ApprovedAt = NULL`, `PublishedAt = NULL`, sẵn sàng vào màn hình Bản thiết kế AI & Rà soát bài học).

> Lưu ý: Tệp mẫu `IMPLEMENTATION_REPORT_TEMPLATE.md` không có trong checkout cục bộ; báo cáo tuân theo đầy đủ cấu trúc tại Mục 11 (lần 1) và Mục 9 (lần 2).

## 2. Tổng hợp 2 lỗi thực tế & nguyên nhân gốc đã xác nhận

### Lỗi 1 — Dừng tại `PROPOSAL_CONFIRMED` (`42%`, đã sửa ở đợt trước)
- **Triệu chứng ban đầu:** Job `146614de-cde7-487d-ab17-e98a809dbb4b` (`bk_75536e1775`) dừng tại `PROPOSAL_CONFIRMED` với `"DeepTutor chưa cung cấp đủ nội dung hợp lệ."` và banner `"Đã xảy ra lỗi nội bộ."` (HTTP 500).
- **Nguyên nhân gốc đã chứng minh:**
  1. `BlueprintBook.Generate` gọi `ValidateSpineForConfirmation` (bắt buộc `page_ids` không rỗng) **trước** `POST /api/books/confirm-spine`, trong khi DeepTutor V3 trả `page_ids: []` sau `confirm-proposal` và chỉ tạo `page_ids` ở bước `confirm-spine`.
  2. Runtime venv `P:\TalentPrepAI-DeepTutor-Runtime\venv` trỏ sai về bản checkout cũ ngày 17/12 (`C:\Users\Surface\AppData\Local\TalentPrepAI\DeepTutor`), thiếu `source_manifest.py`, `block_recovery.py` và các bản vá `vendor/deeptutor` (`bde5332`).
  3. `BlueprintBook.cs` chỉ đọc `prerequisites`, bỏ sót `prerequisite_ids`.
  4. `BlueprintBook.cs` và `BlueprintFlow.cs` nuốt `DeepTutorContractException` (trả HTTP 500 thay vì HTTP 422), còn `DeepTutorClient.ReadJsonOrThrowAsync` làm mất `operation` và chi tiết JSON an toàn.

### Lỗi 2 — Dừng tại `COMPILING_PAGES 2/4` (`77%`, đã sửa ở đợt này)
- **Triệu chứng:** Khi người dùng chạy lại trên hồ sơ `c2342bf3-2274-435a-8acb-554d1e8a6310` (tái sử dụng job `146614de-cde7-487d-ab17-e98a809dbb4b` / sách cũ `bk_75536e1775`), luồng vượt qua `42%`, biên soạn 2 trang đầu, rồi dừng với:
  `Không xác định duy nhất chương tiên quyết: phuong_trinh_bac_hai`.
- **Bằng chứng thực tế trong `book_bk_75536e1775/spine.json`:**

| Chương (`id`) | `order` | `content_type` | `title` | `covers` | `prerequisite_ids` | `prerequisites` | `page_ids` | Trạng thái trên đĩa |
|---|---:|---|---|---|---|---|---|---|
| `ch_b309bfc4b6` | 0 | `overview` | `Cách đọc cuốn sách này` | `null` | `[]` | `[]` | `["pg_257e40d2d8"]` | `ready` (3 blocks) |
| `ch_467dcb90fd` | 1 | `practice` | `Hàm số y = ax²` | `["ham_so_bac_hai"]` | `[]` | `[]` | `["pg_1fd611e6db"]` | `ready` (9 blocks, **checkpoint #1**) |
| `ch_c48db412e5` | 2 | `derivation` | `Phương trình bậc hai một ẩn` | `["phuong_trinh_bac_hai"]` | `[]` | `[]` | `["pg_4e3e7d4318"]` | `ready` (8 blocks, **checkpoint #2**) |
| `ch_52fd828fd2` | 3 | `derivation` | `Hệ thức Vi-ét` | `["he_thuc_viet"]` | `[]` | **`["phuong_trinh_bac_hai"]`** | `["pg_585ddf2331"]` | `ready` (7 blocks, chưa checkpoint) |
| `ch_57198fee10` | 4 | `practice` | `Giải hệ phương trình` | `["he_phuong_trinh", "kiem_tra_loi_giai"]` | `[]` | `[]` | `["pg_c1b18e6319"]` | `pending` (0 blocks) |

- **Đối chiếu `concept_graph.edges` của `bk_75536e1775`:** xác nhận đúng quan hệ học thuật `phương_trình_bậc_hai_một_ẩn` → `hệ_thức_vi_ét` (`relation: "depends_on"`).
- **Nguyên nhân gốc đã xác minh:**
  1. **Thiếu phân giải alias `covers` tường minh trong C#:** Do `bk_75536e1775` được sinh Proposal/Spine từ runtime cũ ngày 17/12 (khi `spine_synthesizer.py` chưa có bước phân giải `covers` sang `prerequisite_ids`), `ch_52fd828fd2` giữ nguyên slug khái niệm `"phuong_trinh_bac_hai"` trong `prerequisites` và `prerequisite_ids: []`. Bộ phân giải cũ ở `BlueprintBook.cs` chỉ khớp exact `id` hoặc exact `title`, nên khớp **0** chương và ném lỗi. (Trong `vendor/deeptutor/deeptutor/book/agents/spine_synthesizer.py` dòng 823–858 có ghi chú và logic phân giải qua `covers`.)
  2. **Kiểm tra tiên quyết quá muộn:** `BlueprintBook.Generate` giải `prerequisites` **bên trong** vòng lặp `foreach (var (ch, page) in pages)`, sau khi đã tốn thời gian compile `pg_1fd611e6db`, `pg_4e3e7d4318`, và cả `pg_585ddf2331`.
  3. **Thiếu kiểm tra tự tham chiếu / vòng phụ thuộc** ở cấp chương trước khi compile trang (dù `SkillGraph.FindCyclePath` đã tồn tại sẵn trong repo).
  4. **Chẩn đoán gộp chung:** Không phân biệt được không tìm thấy / mơ hồ nhiều chương / ID cũ `ch_*` / trỏ `overview` / tự tham chiếu / vòng lặp / thiếu trang đích.
  5. **Thiếu `source-manifest.json` trên sách cũ `bk_75536e1775` và ngõ cụt UX trên Bước 2:**
     - Vì `bk_75536e1775` được tạo trước khi chuyển runtime về `vendor/deeptutor`, nó không có `source-manifest.json` (`exploration.json` có `source_manifests: 0`, `spine.json` có `source_manifest: {}`). Khi trang cuối compile xong, cổng học thuật fail-closed của DeepTutor (`engine.py`) đặt `ACADEMIC_BLOCKED` (`source_manifest_missing`), và TalentPrep từ chối đúng HTTP 422.
     - Trên [BlueprintPage.tsx](file:///p:/TelentPrepAI_Test/frontend/src/features/blueprint/BlueprintPage.tsx), nút `"Sinh bản thiết kế AI"` luôn gọi `mode: "AUTO"` (tái sử dụng cùng `IdempotencyKey` → lặp lại `bk_75536e1775`), nên đã bổ sung nút **`Sinh lại sách mới`** (`REGENERATE_NEW_VERSION`) khi `stoppedFlowJob` bị `ACADEMIC_BLOCKED`.

## 3. Các tệp và symbol đã thay đổi

| Tệp | Symbol / Thay đổi chính |
|---|---|
| [DeepTutorContract.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/DeepTutorContract.cs) | `ValidateProposedSpine` / `ValidateSpineForConfirmation` (đợt 1); thêm `Diagnostic` trên `DeepTutorContractException`; thêm `ValidateChapterPrerequisites`, `ResolveChapterPrerequisites`, `ResolveChapterPrerequisitesCore`, `MatchPrerequisiteChapter`, `AmbiguousPrerequisite`, `NormalizeAlias` (ưu tiên `prerequisite_ids` → `prerequisites`; khớp tất định theo `id` → `title` → `covers` tường minh → `normalized_title` không dấu/hoa-thường/separator; cấm fuzzy/first-match; chặn `overview`, tự tham chiếu, chu trình DAG bằng `SkillGraph.FindCyclePath`, và thiếu trang đích). |
| [BlueprintBook.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs) | Gọi `ValidateProposedSpine` + `ValidateChapterPrerequisites` trước `ConfirmSpineAsync`; `IsSpineAlreadyConfirmedUpstream` tránh gọi trùng `confirm-spine`; gọi `ResolveChapterPrerequisites` **trước** `job.Stage = "COMPILING_PAGES"` và vòng lặp biên soạn trang; ánh xạ `requires` trực tiếp từ kết quả đã phân giải; ghi `LastError`/`LastErrorCode`/`LastOperation`/`LastHttpStatus`. |
| [DeepTutorClient.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/DeepTutorClient.cs) | Optional `ILogger<DeepTutorClient>? logger = null`, mở rộng `DeepTutorUpstreamException`, `ExtractSafeDiagnostic` chỉ trích trường JSON an toàn đã redact, truyền `METHOD /path`. |
| [SourceStagingService.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/SourceStagingService.cs) | Thêm các trường nullable tương thích ngược `LastErrorCode`, `LastOperation`, `LastHttpStatus` trên `GenerationJobManifest`. |
| [AcademicCurriculumEndpoints.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicCurriculumEndpoints.cs) | Xuất thêm `LastErrorCode`, `LastOperation`, `LastHttpStatus` trong `PublicJob`. |
| [BlueprintFlow.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs) | Bắt `DeepTutorContractException` trả HTTP `422` kèm `[CODE] message` và log `diagnostic` đã redact; bắt `DeepTutorUpstreamException` trả HTTP `503` kèm status + operation. |
| [BlueprintPage.tsx](file:///p:/TelentPrepAI_Test/frontend/src/features/blueprint/BlueprintPage.tsx) | Hiển thị nút phụ **`Sinh lại sách mới`** (`generationMode: 'REGENERATE_NEW_VERSION'` kèm `generationRequestId` mới) khi `stoppedFlowJob.lastError` chứa `ACADEMIC_BLOCKED`, tránh người dùng kẹt vòng lặp idempotency với sách cũ. |
| [AcademicIntegrityRepairTests.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Tests/AcademicIntegrityRepairTests.cs) | Thêm test `Proposed_spine_*` (Toán 9, Tiếng Anh 9), `Resolve_chapter_prerequisites_handles_bk_75536e1775_covers_alias_and_non_math_fixtures` (Toán 9 `bk_75536e1775`, Sinh học 9 `bk_c378117f3f`, Tiếng Anh 9), và `Resolve_chapter_prerequisites_rejects_missing_ambiguous_overview_self_cycle_and_missing_page`. |
| [PageRecoveryTests.cs](file:///p:/TelentPrepAI_Test/backend/src/TPAI.Tests/PageRecoveryTests.cs) | Thêm `Two_stage_spine_lifecycle_*`, `Contract_failure_preserves_*`, `Upstream_json_error_preserves_*`, `Invalid_chapter_prerequisite_fails_before_any_page_compilation`, và `Covers_alias_prerequisite_resolves_deterministically_during_generation`. |
| Runtime venv | Đã cài editable `vendor/deeptutor` (`bde5332`) vào `P:\TalentPrepAI-DeepTutor-Runtime\venv`. |

*(Các thay đổi giao diện chọn trường có sẵn ở `Setup.tsx`, `blueprint.css`, `Setup.test.tsx` được giữ nguyên.)*

## 4. Hành vi trước và sau sửa lỗi

| Hạng mục | Trước | Sau |
|---|---|---|
| Kiểm tra spine trước `confirm-spine` | Từ chối `page_ids: []` (`SPINE_SHAPE_INVALID`) | Chấp nhận `page_ids: []`, vẫn kiểm tra cấu trúc và tiên quyết sớm |
| Phân giải `prerequisites` dạng slug trong `covers` (vd `phuong_trinh_bac_hai`) | Khớp 0 chương, throw `"Không xác định duy nhất chương tiên quyết"` | Khớp tất định duy nhất qua `id` → `title` → `covers` → `normalized_title`; không fuzzy, không hardcode tên môn/chương |
| Thời điểm kiểm tra tiên quyết | Trong vòng lặp compile trang (lỗi muộn ở 77% sau khi compile 2–3 trang) | **Trước** `COMPILING_PAGES` và trước `ConfirmSpineAsync` (không compile trang nào nếu sai) |
| Kiểm tra lỗi đồ thị chương | Không chặn `overview`, tự tham chiếu, chu trình trước khi compile | Chặn đầy đủ `CHAPTER_PREREQUISITE_INVALID`, `_SELF`, `_CYCLE` (qua `SkillGraph.FindCyclePath`), `_MISSING`, `_AMBIGUOUS`, `_PAGE_MISSING` |
| Xử lý `ACADEMIC_BLOCKED` trên UI Bước 2 | Chỉ có `"Sinh bản thiết kế AI"` (lặp lại job/book cũ) | Bổ sung nút **`Sinh lại sách mới`** (`REGENERATE_NEW_VERSION`) giữ nguyên lịch sử job cũ |

## 5. Kết quả xác minh thực tế Main Flow 1

### A. Tái sử dụng checkpoint & resume trực tiếp job lỗi gốc `146614de-cde7-487d-ab17-e98a809dbb4b` (`bk_75536e1775`)
Gọi `POST /api/academic/flow/c2342bf3-2274-435a-8acb-554d1e8a6310/revisions` với `generationMode: "RESUME_CHECKPOINT"`:
- **Tái sử dụng checkpoint thành công (bằng chứng `task-214.log`, kết nối `127.0.0.1:55951`):**
  - `pg_1fd611e6db` (*Hàm số y = ax²*, Lesson `80dfb429-...`, `req=[]`): **0 GET, 0 compile** (dùng lại checkpoint #1).
  - `pg_4e3e7d4318` (*Phương trình bậc hai một ẩn*, Lesson `c84c5896-...`, `req=[]`): **0 GET, 0 compile** (dùng lại checkpoint #2).
  - `pg_585ddf2331` (*Hệ thức Vi-ét*, Lesson `23e63641-...`): **0 compile**, phân giải thành công `"phuong_trinh_bac_hai"` → `c84c5896-fa2d-d0c3-547d-00ba1d9c7727` (`pg_4e3e7d4318`), lưu **checkpoint #3** (`createdDraftUnits: 2 → 3`).
  - `pg_c1b18e6319` (*Giải hệ phương trình*): **1** lệnh `POST /api/books/compile-page` (chỉ compile trang pending duy nhất còn lại).
- **Xác nhận cổng học thuật fail-closed:** Sau khi trang cuối xong, DeepTutor đặt `academic_status: "BLOCKED"`, `academic_gate: "ACADEMIC_BLOCKED"`, `academic_blockers: ["source_manifest_missing"]` (đúng như dự đoán vì `bk_75536e1775` sinh bởi runtime cũ ngày 17/12 thiếu `source-manifest.json`), và TalentPrep từ chối nạp với HTTP `422` (không bypass cổng học thuật).

### B. Sinh mới sạch trên CHÍNH hồ sơ gốc `c2342bf3-2274-435a-8acb-554d1e8a6310` (`REGENERATE_NEW_VERSION`)
Giữ nguyên job `146614de` / sách `bk_75536e1775`, chạy `REGENERATE_NEW_VERSION` (`generationRequestId: "regen-c2342bf3-patched-v3-20261225"`) qua `http://localhost:5173`:
- **HTTP:** `200 OK` (`{"id":"c2342bf3-2274-435a-8acb-554d1e8a6310"}`).
- **Job mới:** `ab48193f-03bb-4c6f-ae3b-5bf71639ebad` — **`COMPLETED` / `CONTENT_RETRIEVED`**, `externalBookId: "bk_011d6950ca"`, `pageCount: 4`, `createdDraftUnits: 4/4`, `lastError: null`, `lastErrorCode: null`.
- **DeepTutor `bk_011d6950ca`:** `status = ready`, `page_count = 5` (1 overview + 4 bài học), `chapter_count = 4`, `compilation_status = TECHNICALLY_COMPILED`, **`academic_status = NEEDS_REVIEW`**, **`academic_gate = NEEDS_REVIEW`**, `academic_blocked = false`, `academic_blockers = []`, **`source_coverage = 14/14`**, **`academic_obligations = 17/17`** (`missing_quiz_items: []`).
- **Bền vững SQL Server & kiểm tra refresh (`flowA` vs `flowB`):**
  - `dbo.academic_flows`: `c2342bf3-2274-435a-8acb-554d1e8a6310` → **`Revision = 1`**, `HistoryLen = 1,706,039`, `ApprovedAt = NULL`, `PublishedAt = NULL` (không tự xuất bản), `refreshSame = True`, không trùng lặp bài học/phiên bản.
  - **4 bài học đã lưu và đồ thị tiên quyết chuẩn `prerequisite_ids`:**
    1. `pg_e7dc7bc84d` (`ch_d26f20a97b`) — *Hàm số y = ax²* (`req=0`, `blocks=8`, `anchors=5`, `cites=17`, `bodyLen=14274`)
    2. `pg_dda4eebc4b` (`ch_1b9588210d`) — *Bảng giá trị và đồ thị parabol* (`prereq_ids=["ch_d26f20a97b"]` → `req=1`, `blocks=9`, `anchors=5`, `cites=15`, `bodyLen=18328`)
    3. `pg_33da8e46de` (`ch_34bde17599`) — *Biệt thức và nghiệm phương trình bậc hai* (`req=0`, `blocks=9`, `anchors=5`, `cites=15`, `bodyLen=19594`)
    4. `pg_dfd4d33e3d` (`ch_7ce1af06ab`) — *Hệ thức Vi-ét và biểu thức nghiệm* (`prereq_ids=["ch_34bde17599"]` → `req=1`, `blocks=8`, `anchors=2`, `cites=11`, `bodyLen=11879`)
- **Hồ sơ kiểm thử tách biệt đợt 1:** `2f504525-f689-41f9-b93a-77d11cfd1df1` (`bk_0f9cda6c9f`, `Revision = 1`, 5 bài học, `source_coverage = 14/14`, `academic_obligations = 16/17`, `NEEDS_REVIEW`, `ApprovedAt = NULL`, `PublishedAt = NULL`).

### C. Hồi quy phi-Toán học (Scenario E) & Kiểm tra lỗi sớm (Scenario C)
- Đã kiểm chứng fixture thực tế Toán 9 (`bk_75536e1775`), Sinh học 9 (`bk_c378117f3f` — ưu tiên `prerequisite_ids` giữ đủ 2 tiên quyết), và Tiếng Anh 9 (`covers: ["passive_voice"]`).
- `Invalid_chapter_prerequisite_fails_before_any_page_compilation`: khẳng định `engine.PageReads` rỗng và `engine.Compiles == 0` khi spine chứa tiên quyết không hợp lệ.

## 6. Kết quả kiểm thử hồi quy

- **Backend:**
  ```text
  dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --filter "FullyQualifiedName~AcademicIntegrityRepairTests|FullyQualifiedName~PageRecoveryTests|FullyQualifiedName~NativeDeepTutorTests|FullyQualifiedName~BlueprintCitationSyncTests"
  Passed!  - Failed: 0, Passed: 47, Skipped: 7, Total: 54, Duration: 9 s
  ```
  *(7 test `Skipped` là SQL Server LocalDB CRUD opt-in cần biến môi trường riêng.)*
- **Frontend:**
  - `npx vitest run src/features/blueprint/BlueprintPage.test.tsx` → **12/12 passed**
  - `npx tsc --noEmit` → **exit 0**

## 7. Điểm tồn đọng (ngoài phạm vi bug fix này)

1. **Rà soát học thuật bắt buộc trước khi duyệt/xuất bản:** Các bài học trong `bk_011d6950ca` (và `bk_0f9cda6c9f`) giữ nguyên các cảnh báo trung thực `TAXONOMY_UNRESOLVED`, `SOURCE_ANCHOR_INVALID`, `CHAPTER_SOURCE_ANCHOR_INVALID` (`taxonomyStatus = UNRESOLVED`, `quality.state = BLOCKED`) do DeepTutor còn để `kb_name: ""` trên một phần anchor cấp chương và chưa trả taxonomy tường minh. Quản lý học thuật vẫn phải rà soát tại bước duyệt — hệ thống không bịa metadata và không tự xuất bản.
2. **Độ trễ HTTP đồng bộ:** Một lần sinh sách đầy đủ (4–5 trang) qua 9Router mất ~16–18 phút. (Nằm ngoài phạm vi bug fix này.)
3. **Chưa commit / chưa push:** Toàn bộ thay đổi đang nằm trong working tree nhánh `fix/academic-integrity-remediation-20261224`.

## 8. Kết luận

Cả lỗi cũ **42%** (`PROPOSAL_CONFIRMED`) lẫn lỗi mới **77%** (`COMPILING_PAGES 2/4`, `"Không xác định duy nhất chương tiên quyết: phuong_trinh_bac_hai"`) đều đã được xác định nguyên nhân gốc và khắc phục triệt để bằng phân giải tiên quyết tất định theo hợp đồng DeepTutor V3 (`id` → `title` → `covers` → `normalized_title`), kiểm tra DAG sớm trước khi compile trang, bảo toàn chẩn đoán an toàn và thêm đường thoát `Sinh lại sách mới` khi sách cũ bị `ACADEMIC_BLOCKED`.

- **47/47** test backend hồi quy pass, **12/12** test `BlueprintPage.test.tsx` pass, `tsc --noEmit` exit 0.
- Resume thực tế trên `bk_75536e1775` đã tái sử dụng checkpoint, phân giải đúng `"phuong_trinh_bac_hai"` và chặn đúng `ACADEMIC_BLOCKED` (`source_manifest_missing`).
- Sinh mới sạch trên **chính hồ sơ gốc** `c2342bf3-2274-435a-8acb-554d1e8a6310` (`bk_011d6950ca`) đã hoàn tất end-to-end với **`source_coverage = 14/14`**, **`academic_obligations = 17/17`**, **`NEEDS_REVIEW`**, **`Revision = 1`**, **`ApprovedAt = NULL`**, **`PublishedAt = NULL`**.
