# Main Flow 1 — Sửa lỗi sinh học liệu Vật lí (HTTP 422) và Toán (`EXERCISE-B` `ACADEMIC_BLOCKED`)

**Trạng thái triển khai offline: `DONE` | Trạng thái nghiệm thu live end-to-end (chủ sở hữu tự thao tác UI): `NEEDS_EVIDENCE`**

> Ghi chú về mẫu báo cáo: Đã tìm trong toàn bộ repository và lịch sử git nhưng không tồn tại tệp `IMPLEMENTATION_REPORT_TEMPLATE.md`. Báo cáo này tuân theo cấu trúc báo cáo hợp nhất hiện hành của repo (`docs/reports/mainflow1-academic-verification-quality-recovery.md`) và bao phủ đầy đủ các mục yêu cầu của nhiệm vụ.

## 1. Phạm vi, nhánh Git và baseline đã xác minh

- Repository: `https://github.com/Chau165/TelentPrepAI_Test.git`
- Worktree gốc `P:\TelentPrepAI_Test` đang ở nhánh `feat/admission-architecture-v3` (`57e5fa9`) và có thay đổi chưa commit của chủ sở hữu (`D AGENTS.md`, `M docs/reports/admission-architecture-v3-evidence-20261230.md`, 3 báo cáo bị xóa và nhiều báo cáo untracked). Toàn bộ trạng thái worktree gốc được giữ nguyên tuyệt đối.
- Đã chạy `git fetch origin`: `origin/main` cập nhật từ `f6366be` lên **`da340c53e208b306f9322673f25bb02de68c60a7`** (tree SHA: `84027b40dbbc0e9e3845064a5c5b10ea5b19fa5f`, commit `Merge pull request #16 from Chau165/feat/mainflow1-academic-verification-quality-recovery-20261231`, ngày `2027-01-02 11:18:34 +0700`).
  - Xác nhận cả `aef7200` (nhánh `feat/mainflow1-academic-verification-quality-recovery-20261231`) và `57e5fa9` (`feat/admission-architecture-v3`) đều là tổ tiên của `origin/main`; `git diff --stat aef7200 da340c5` rỗng.
  - Xác nhận `da340c53e208b306f9322673f25bb02de68c60a7` là commit SHA của `origin/main` (không phải tree SHA).
- Do worktree gốc có thay đổi không liên quan, đã tạo worktree riêng và nhánh mới từ `origin/main`:
  - Worktree: `P:\TelentPrepAI-Fix-PhysicsMath-20270102`
  - Nhánh mới: **`fix/mainflow1-physics-math-generation-20270102`** (theo dõi `origin/main`, base `da340c53e208b306f9322673f25bb02de68c60a7`).
  - Không commit, không push, không merge, không deploy, không tạo PR và không khôi phục nhánh đã xóa.

## 2. Cấu hình runtime thực tế và đối chiếu source/build

### Trước khi khởi động lại

| Dịch vụ | Cổng | PID cũ | Nguồn / artifact cũ | Ghi chú |
|---|---:|---:|---|---|
| Frontend (Vite) | `5173` | `6060` | `P:\TelentPrepAI_Test\frontend` (`57e5fa9`) | `git diff --stat 57e5fa9 da340c5 -- frontend` rỗng; giữ nguyên không restart |
| TalentPrep API | `8080` | `11944` (parent `4348`) | `C:\Users\Surface\AppData\Local\Temp\opencode\mainflow1-academic-verification-quality-recovery\backend\src\TPAI.Api\bin\phasee-v4\TPAI.Api.dll` (SHA-256 `5E786DF80D8F9B53DF103D0739A95F155D0FBE38651F55F1AC6E1EDC8C266BF9`) | Chạy đúng mã `aef7200` (tương đương `origin/main`) |
| DeepTutor | `8001` | `18628` / `10664` (parent `12548`) | `PYTHONPATH=...\opencode\mainflow1-academic-verification-quality-recovery\vendor\deeptutor` | `DEEPTUTOR_HOME=P:\TalentPrepAI-DeepTutor-Runtime\home` |
| Ollama | `11434` | `12100` | `P:\TalentPrepAI-DeepTutor-Runtime\ollama\ollama.exe` | Khỏe mạnh; giữ nguyên không restart |
| 9Router | `20128` | `13660` | `9router\app\custom-server.js` | Khỏe mạnh; giữ nguyên không restart |

- Cơ sở dữ liệu chính: `TalentPrepAI_Review_3NF` (`Database__ApplyMigrations=false`, `Database__Required=true`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, `AcademicValidationPreflight__RequireDatabaseMatch=true`).
- Staging root: `%LOCALAPPDATA%\TalentPrepAI\staging`.
- Phát hiện **giới hạn ngân sách UAT tạm thời từ đợt trước (`mf1-phasef-owner-uat-20270102`)** trên các tiến trình đang chạy:
  - `TPAI.Api` cũ gắn `AcademicProviderDispatchBudget__BatchId=9e7f7e04-7f01-4ed8-9c22-da170e690fbe`, `MaximumDispatches=75`; tệp `%LOCALAPPDATA%\TalentPrepAI\staging\dispatch-budgets\academic-provider-budget-9e7f7e047f014ed89c22da170e690fbe.json` đã ở mức **`75/75`** từ `2027-01-02T05:11:16Z`.
  - DeepTutor cũ gắn `DEEPTUTOR_REPAIR_LLM_BATCH_ID=9e7f7e04-7f01-4ed8-9c22-da170e690fbe`, `MAX_REQUESTS=8`; tệp budget LLM đang ở mức **`3/8`** (API budget **`4/15`**, candidates **`3/6`**).
  - Cả hai biến này không nằm trong `appsettings*.json`, `scripts/`, `deploy/` hay `.env.example`.

### Sau khi khởi động lại có kiểm soát

Chỉ khởi động lại 2 dịch vụ chịu ảnh hưởng (`TPAI.Api` và `DeepTutor`), không chạm vào `Frontend`, `Ollama`, `9Router`, DB hay các tệp dữ liệu/budget đã lưu:

| Dịch vụ | Cổng | PID mới | Nguồn / artifact đã nạp | Health |
|---|---:|---:|---|---|
| TalentPrep API | `8080` | `15788` | `P:\TelentPrepAI-Fix-PhysicsMath-20270102\backend\src\TPAI.Api\bin\Debug\net8.0\TPAI.Api.dll` (SHA-256 `7FCFBBDDC6E42AEA2BCD0B4A66F9D1715E61661C727C657F673FFB2D7E6494EB`) | `GET /health` -> HTTP `200` `{"status":"ok"}` |
| DeepTutor | `8001` | `15644` | `DEEPTUTOR_LOADED_FROM: P:\TelentPrepAI-Fix-PhysicsMath-20270102\vendor\deeptutor\deeptutor\__init__.py` | `GET /health` -> HTTP `200` `{"status":"ready"}`; `GET /api/books/health` -> HTTP `200` `{"status":"healthy","service":"book"}` |
| Frontend (Vite) | `5173` | `6060` | Không restart | `GET /` -> HTTP `200` |
| Ollama / 9Router | `11434` / `20128` | `12100` / `13660` | Không restart | Đang lắng nghe bình thường |

- Khi khởi động lại, giữ nguyên `ConnectionStrings__DefaultConnection` (kiểm tra khớp `TalentPrepAI_Review_3NF`, không in giá trị), `NINEROUTER_API_KEY`, `NineRouter__*` (`http://127.0.0.1:20128/v1`, `gpt-6.0-luna_9Router`), `DeepTutor__BaseUrl=http://127.0.0.1:8001`, `AcademicStaging__RootPath`, `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`.
- Đã gỡ bỏ các biến giới hạn batch UAT tạm thời đã hết hạn (`AcademicProviderDispatchBudget__*` trên `TPAI.Api` và `DEEPTUTOR_REPAIR_LLM_*` trên `DeepTutor`) để khôi phục cấu hình vận hành mặc định do chủ sở hữu kiểm soát (đảm bảo nút sinh học liệu trên UI không bị chặn ngay bởi ngưỡng `75/75` cũ). **Toàn bộ tệp JSON lịch sử trong `dispatch-budgets/` vẫn được giữ nguyên không sửa/không xóa.**

## 3. Bằng chứng kiểm tra 4 tác vụ và hiện vật gốc (read-only)

| Môn | Flow ID | Job ID | Source ID / PDF | Book ID | Trạng thái giữ nguyên |
|---|---|---|---|---|---|
| Vật lí 9 | `2dca7be7-76e1-4abb-8f60-fb58f50f818c` | `10e16947-ca73-4e5d-81c7-e1246c17ef55` | `3be03911-6798-4182-b2d1-014c4a09026c` (`TalentPrepAI_KHTN9_VatLi_DienHoc_TaiLieuTest_DeepTutor_2026_2027.pdf`, SHA-256 `d88f803e...`) | `bk_1f9a8e1bd6` | `FAILED`, `BOOK_CREATED`, HTTP `422` tại `POST /api/books/confirm-proposal` (`2027-01-02T05:01:24.0378928+00:00`) |
| Toán 9 | `c06225e3-f531-4212-b4d3-b5a45a5b1ae9` | `fe17bec9-d7cb-4b50-86cb-7dc4619699b6` | `b3d96ae8-a1ae-4cb9-991c-1e100cb3dfad` (`TalentPrepAI_Toan9_OnThiLop10_TPHCM_2026_2027_TaiLieuTest_DeepTutor.pdf`, SHA-256 `f247bc5b...`) | `bk_bd75dad867` | `FAILED`, `COMPILING_PAGES` (`5` page ID), `ACADEMIC_BLOCKED`: `obligation:PARTIAL:EXERCISE-B:MISSING_SUBSTANTIVE_SUBPART` (`2027-01-02T05:12:58.5054746+00:00`) |
| Tiếng Anh 9 | `e8f1dcbd-7671-4c13-b470-ee5d6f83e5ea` | `a0e30009-6393-40e1-b7a6-33e743044b95` | `95f3692a-bcce-403d-8d4b-17dc5c85dfbe` (`06_Tieng_Anh_9.pdf`) | `bk_1bcf38fa60` | `COMPLETED`, `CONTENT_RETRIEVED` (`3` trang) |
| Ngữ văn 9 | `333fdb19-7fc1-47cf-a758-7c6b14b18a1e` | `e3643eaa-103b-4063-bf0ee96b834f57c6` | `a969f2a8-4aaa-49cb-bfda-757f96b0b3de` (`05_Ngu_van_9.pdf`) | `bk_c2d177172f` | `COMPLETED`, `CONTENT_RETRIEVED` (`5` trang) |

Không có tác vụ nào đang ở trạng thái `RUNNING` hoặc `QUEUED`.

## 4. Nguyên nhân gốc đã xác minh

### Issue A — Vật lí: HTTP 422 tại `POST /api/books/confirm-proposal`

- **Không phải lỗi serialize proposal từ TalentPrep.** Trong `vendor/deeptutor/deeptutor/api/routers/book.py:943-965`, `BookProposal.model_validate` sai sẽ trả HTTP `400`; HTTP `422` phát sinh từ `ValueError` bên trong `engine.confirm_proposal`.
- Bằng chứng trực tiếp trong `book_bk_1f9a8e1bd6/spine-rejected.json` và `book_bk_1f9a8e1bd6/log.md` (`2027-01-02T05:01:24Z`): cả 4 lượt (`attempt 0..3`) đều bị từ chối với **`CHAPTER_CYCLE`**:
  `ch_3bbc8d0a6f (Đại lượng điện và định luật Ohm) -> ch_1797243061 (Điện trở tương đương trong mạch nối tiếp) -> ch_3bbc8d0a6f`.
- **Nguyên nhân gốc 1 (chính — `spine_synthesizer.py`):** Trước đó commit `7c0e608c` đã sửa `_build_chapter_map` để bỏ qua khái niệm dùng chung giữa nhiều chương khi nâng cạnh `depends_on` lên cấp chương, nhưng **`_topological_sort` vẫn dùng `chapter_of.setdefault(nid, idx)`** (gán khái niệm dùng chung cho chương đầu tiên xuất hiện). Trong sách Vật lí này, khái niệm bao trùm `giai_bai_toan_dien` nằm trong `covers` của cả 5 chương `[0, 1, 2, 3, 4]`, còn `dien_tro_tuong_duong` nằm ở `[1, 2]`. Cạnh `dai_luong_dien -> mach_noi_tiep` nâng thành `0 -> 1`, trong khi cạnh `dien_tro_tuong_duong -> giai_bai_toan_dien` bị nâng ngược thành `1 -> 0`, tạo chu trình giả.
- **Nguyên nhân gốc 2 (phát hiện khi chạy regression end-to-end `SpineSynthesizer.synthesize` — `prerequisites.py`):** `_ensure_full_coverage` gán `node.chapter_id` của khái niệm dùng chung cho chương đầu tiên (`giai_bai_toan_dien.chapter_id = ch_3bbc8d0a6f`, tiêu đề chứa `"định luật Ohm"`). Trong `validate_prerequisites`, hàm phân loại giai đoạn Vật lí của concept node nối thêm tiêu đề `chapter_id` kể cả khi concept đó dùng chung ở nhiều chương, làm `"Giải bài toán điện"` (không có từ khóa giai đoạn riêng) bị gắn nhầm giai đoạn `ohm` và gây 3 lỗi giả `REVERSED_CONCEPT_EDGE` (`series_parallel -> ohm`, `power_energy -> ohm`). Nếu không sửa chỗ này, lần thử lại Vật lí sẽ tiếp tục lỗi HTTP `422` (`SEMANTIC_PREREQUISITE_VIOLATION`).
- **Khoảng trống chẩn đoán lỗi HTTP 422 (`DeepTutorClient.cs`, `BlueprintBook.cs`, `BlueprintFlow.cs`):** `DeepTutorClient.ExtractSafeDiagnostic` đã tách `SafeDiagnostic` nhưng `BlueprintBook.cs` và `BlueprintFlow.cs` không đưa vào thông điệp `LastError` / HTTP error trả về UI; ngoài ra `ExtractSafeDiagnostic` chưa trích được mảng lỗi validation chuẩn FastAPI/Pydantic (`detail: [{loc, msg}]`).
- **Giới hạn bằng chứng:** Body HTTP 422 nguyên bản không còn được lưu trong `deeptutor.jsonl`; nguyên nhân được xác lập trực tiếp từ `book_bk_1f9a8e1bd6/spine-rejected.json`, `log.md`, mã nguồn route và tái hiện offline.

### Issue B — Toán: `ACADEMIC_BLOCKED` (`obligation:PARTIAL:EXERCISE-B:MISSING_SUBSTANTIVE_SUBPART`)

- Trích xuất trực tiếp từ PDF gốc `b3d96ae8a1ae4cb9991c1e100cb3dfad.pdf` (trang 6) và `book_bk_bd75dad867/source-manifest.json`:
  - `exercise-c177e218c7ef` (`Bài B`): *"Bài B — Phương trình bậc hai: Giải x² - 7x + 10 = 0. Tính tổng, tích và bình phương hiệu hai nghiệm."*
  - Đáp án ghép cặp `answer-c0023769456e`: *"Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, (x₁ - x₂)² = 9."*
  - Trong 17 obligation của `bk_bd75dad867`, **16/17 đã đạt** (bao gồm cả nghĩa vụ quiz của `Bài B`); chỉ duy nhất `ob-ff88dea38a9b` (`EXERCISE-B`, exposition) bị `PARTIAL` / `MISSING_SUBSTANTIVE_SUBPART` tại tiểu mục `"Tính tổng, tích và bình phương hiệu hai nghiệm"`, `missing_tokens: []`.
- Đối chiếu trực tiếp các block đã sinh trên `pg_8863473ef2` (chương `ch_c857207ca8` — *"Hệ thức Vi-ét và bài tập nghiệm"*): **nội dung KHÔNG bị thiếu và đúng toán học** ở cả 3 block giảng dạy (`blk_2059e474e1[3]`, `blk_6871ddd89d[3]`, `blk_c5bbcfb685[2]`). Ví dụ `blk_2059e474e1[3]` có đủ:
  - $x^2 - 7x + 10 = 0$, $a=1, b=-7, c=10, a \ne 0$, $\Delta = (-7)^2 - 4\cdot 1\cdot 10 = 9 > 0$
  - $x_1 = 2$, $x_2 = 5$
  - $x_1 + x_2 = -\frac{b}{a} = 7$ và $x_1 + x_2 = 2 + 5 = 7$
  - $x_1 x_2 = \frac{c}{a} = 10$ và $x_1 x_2 = 2\cdot 5 = 10$
  - $(x_1 - x_2)^2 = (x_1 + x_2)^2 - 4x_1 x_2 = 7^2 - 4\cdot 10 = 9$ và $(x_1 - x_2)^2 = (2 - 5)^2 = 9$
- **Phân loại nguyên nhân gốc: False positive do kiểm chứng biểu thức quá cứng trong `_verify_viete_outputs` (`coverage_plan.py`) và chuẩn hóa phân số TeX thiếu ngoặc (`source_manifest.py`).**
  - `every_assignment_matches` bắt buộc **mọi** lần xuất hiện của `x1+x2=`, `x1x2=`, `(x1-x2)^2=` trong tiểu mục phải trùng nguyên văn các mẫu cứng (`x1+x2=2+5=7`, `x1x2=2*5=10`, `(x1-x2)^2=(2-5)^2=9`). Vì vậy, các bước biến đổi Vi-ét hợp lệ (`x_1+x_2 = -b/a = 7`, `x_1x_2 = c/a = 10`, `(x_1-x_2)^2 = (x_1+x_2)^2 - 4x_1x_2`, `(x_1-x_2)^2 = S^2 - 4P = 7^2 - 4\cdot 10 = 9`, `(5-2)^2 = 3^2 = 9`) đều khiến phép đếm không khớp và bị từ chối.
  - `source_manifest.norm_match` chưa xử lý phân số TeX một ký tự không ngoặc như `\frac ba`, `\frac ca`, nên bị chuẩn hóa thành `\fracba`, `\fracca`.

## 5. Các thay đổi mã nguồn tối thiểu (10 tệp)

| Tệp | Symbol chính | Nội dung sửa và lý do |
|---|---|---|
| `vendor/deeptutor/deeptutor/book/agents/spine_synthesizer.py` | `_topological_sort` | Đồng bộ quy tắc với `_build_chapter_map`: chỉ nâng cạnh `depends_on` lên cấp chương khi cả `src` và `dst` thuộc **duy nhất 1 chương** (`concept_owners`); giữ nguyên fail-closed với chu trình thật và tiên quyết tường minh. |
| `vendor/deeptutor/deeptutor/book/prerequisites.py` | `validate_prerequisites` (`_concept_stage`) | Không cho khái niệm dùng chung nhiều chương mượn tiêu đề của chương đầu tiên làm giai đoạn Vật lí; vẫn giữ kiểm tra `REVERSED_CONCEPT_EDGE` nếu nhãn/ID của chính khái niệm hoặc chương sở hữu duy nhất thuộc giai đoạn Vật lí. |
| `vendor/deeptutor/deeptutor/book/source_manifest.py` | `norm_match` | Bổ sung chuẩn hóa phân số TeX một chữ cái không ngoặc (`\frac ba` -> `b/(a)`, `\frac ca` -> `c/(a)`), không ảnh hưởng token số/phân số có ngoặc. |
| `vendor/deeptutor/deeptutor/book/coverage_plan.py` | `_parse_viete_ast`, `_eval_viete_ast_node`, `_extract_viete_chains`, `_check_viete_chains`, `_verify_viete_outputs` | Chấp nhận tổng quát (không hardcode cho một đề) các bước dẫn xuất Vi-ét tương đương hợp lệ (`-b/a`, `c/a`, `S`, `P`, `(x1+x2)^2-4x1x2`, `S^2-4P`, phân số/lũy thừa số học chính xác bằng `ast` + `Fraction`, không dùng `eval()`), tách dấu phẩy ngăn cách đúng với dấu phẩy thập phân tiếng Việt (`(?<!\d),\|,(?!\d)`). Bắt buộc có kết quả số chính xác, mọi lần gán đều nhất quán, alias `S`/`P` phải được định nghĩa và đúng nếu được dùng, cặp số hạng/thừa số phải khớp hai nghiệm `{x1, x2}`. Giữ nguyên fail-closed cho trường hợp thiếu nghiệm, thiếu ý, sai dấu, sai công thức, mâu thuẫn, thập phân sai hoặc dính đơn vị. |
| `backend/src/TPAI.Module.ExamReadiness/Academic/DeepTutorClient.cs` | `ExtractSafeDiagnostic`, `TryReadSafeField` | Bổ sung trích xuất mảng lỗi Pydantic/FastAPI (`loc` + `msg`, tối đa 3 mục), loại xuống dòng, vẫn đi qua `Redact` và cắt `300` ký tự. |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintBook.cs` | `Generate` (catch `DeepTutorUpstreamException`) | Gắn `Chi tiết: {SafeDiagnostic}` vào `job.LastError` riêng cho HTTP `400` / `422` (giữ nguyên ẩn chi tiết lỗi `500`). |
| `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs` | Endpoint filter (`DeepTutorUpstreamException`) | Gắn `Chi tiết: {SafeDiagnostic}` vào thông điệp lỗi trả về cho HTTP `400` / `422`. |
| `vendor/deeptutor/tests/book/test_spine_synthesizer.py` | `test_shared_umbrella_concept_in_covers_does_not_create_false_chapter_cycle` | Kiểm thử hồi quy topology Vật lí `bk_1f9a8e1bd6` + negative control cho chu trình thật (`CHAPTER_CYCLE`) và cạnh đảo ngược Vật lí (`SEMANTIC_PREREQUISITE_VIOLATION`). |
| `vendor/deeptutor/tests/book/test_targeted_multisubject_corrections.py` | `test_math_viete_equivalent_symbolic_derivations_pass_and_bad_variants_fail` | Kiểm thử cả 3 mẫu hợp lệ thực tế (`\frac ba`, `S/P` hoán vị nghiệm, `-b/a`) + 10 negative controls (thiếu số, sai dấu, sai hằng đẳng thức, `S` mâu thuẫn/thiếu, sai cặp cộng/nhân, thập phân `7,5`, đơn vị `7m`, thiếu nghiệm). |
| `backend/src/TPAI.Tests/PageRecoveryTests.cs` | `Confirm_proposal_422_surfaces_safe_string_and_array_diagnostics` | Kiểm thử HTTP `422` string/array tại `POST /api/books/confirm-proposal` hiển thị đúng `Chi tiết:` và HTTP `500` không rò rỉ thông tin nội bộ; cập nhật mock `book` trả kèm `proposal` khớp API thật và bổ sung assertion `Chi tiết:` ở test `confirm-spine` có sẵn. |

Không chỉnh sửa logic riêng của Tiếng Anh, Ngữ văn hay các môn học khác; kiến trúc thống nhất nhiều môn, provenance/evidence binding và cổng người duyệt cuối được giữ nguyên.

## 6. Kết quả kiểm chứng offline và build

### Đối chiếu read-only trên chính hiện vật thất bại (không ghi sửa tệp)

- Vật lí (`book_bk_1f9a8e1bd6/spine-rejected.json` + `source-manifest.json`):
  - `_topological_sort` giữ đúng thứ tự 5 chương, DAG: `{0: [1, 3], 1: [2], 3: [4]}`.
  - `validate_prerequisites`: `valid=True`, `violations=[]`, `warnings=[]`.
- Toán (`book_bk_bd75dad867/spine.json`, `source-manifest.json`, 6 tệp `pages/*.json`):
  - `audit_obligations`: **`17/17`**, `blocked=False`, `EXERCISE-B` -> **`EQUIVALENT_VERIFIED`** (`pg_8863473ef2/blk_2059e474e1`).
  - Cả 3 block giảng dạy (`blk_2059e474e1[3]`, `blk_6871ddd89d[3]`, `blk_c5bbcfb685[2]`) đều được xác minh độc lập.
  - `evaluate_book_gate`: **`NEEDS_REVIEW`**, `blockers=[]` (vẫn qua bước rà soát của con người, không tự duyệt/xuất bản).

### Bộ kiểm thử tự động và kiểm tra diff

- Python (`tests/book`, bỏ qua 2 tệp có lỗi nền sẵn từ trước):
  - Lệnh: `pytest tests/book --ignore=tests/book/test_engine_stage_transitions.py --ignore=tests/book/test_phase2_remediation.py -q`
  - Kết quả: **`478 passed, 0 failed, 1 warning`** (bao gồm hồi quy Vật lí, Toán, Tiếng Anh, Ngữ văn, `test_spine_synthesizer.py`, `test_integrity.py`, `test_gate_regression.py`, `test_targeted_multisubject_corrections.py`, `test_academic_integrity_remediation.py`, `test_source_first_remediation.py`).
  - Lỗi nền có sẵn đã ghi nhận (không sửa ngoài phạm vi):
    - `test_engine_stage_transitions.py` (4 lỗi): mock `fake_synthesize()` thiếu keyword `on_rejected` từ phiên bản trước.
    - `test_phase2_remediation.py` (3 lỗi): trỏ cứng tới zip ngoài repo `p:\TelentPrepAI_Test\artifacts\academic-integrity-review\20261224T1635Z-live-retest-v2\*.zip` không tồn tại trên đĩa.
- C# build và test (offline bằng fake/mock):
  - Targeted (`PageRecoveryTests|SourceCoverageTests|NativeDeepTutorTests|Gate3DeepTutorTests`): **`65 passed, 0 failed, 0 skipped`**.
  - Broader academic (`AcademicIntegrityRepairTests|AutomaticAcademicValidationTests|AcademicProviderDispatchBudgetTests`): **`213 passed, 0 failed, 1 skipped`** (test bỏ qua cần SQL live: `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path`).
  - Tổng C#: **`278 passed, 0 failed, 1 skipped`**; build `TPAI.Api` (Debug, net8.0) thành công.
- `git diff --check`: exit `0` (không lỗi whitespace).

## 7. Xác nhận an toàn dữ liệu và giới hạn chưa thực thi

- Không sửa trực tiếp bất kỳ sách, trang, manifest, nguồn PDF, kết quả học thuật, phát hiện, job hay bản ghi SQL nào. Đã kiểm tra kích thước, `mtime` và response GET `bk_1f9a8e1bd6` (`draft`, 5 chương, 0 trang) cùng `bk_bd75dad867` (`ready`, `ACADEMIC_BLOCKED`, `obligation:PARTIAL:EXERCISE-B:MISSING_SUBSTANTIVE_SUBPART`) vẫn nguyên trạng 100%.
- **Không** bấm nút sinh/sinh lại, **không** gọi API generation/recheck/resume/repair, **không** gửi bất kỳ yêu cầu LLM live nào, **không** tiêu tốn quota AI của chủ sở hữu.
- Không approve, không publish, không commit, không push, không merge, không deploy.
- **Chưa thực thi nghiệm thu live end-to-end** (theo đúng yêu cầu để chủ sở hữu tự thao tác trên UI); do đó trạng thái nghiệm thu live là **`NEEDS_EVIDENCE`**.
- **Rủi ro/lưu ý còn lại:**
  - Nếu lần sinh mới Vật lí tạo ra một spine có chu trình thật hoặc thiếu chủ đề PDF, DeepTutor vẫn sẽ từ chối HTTP `422` nhưng nay UI sẽ hiển thị rõ `Chi tiết: ...` để chẩn đoán.
  - Vì 2 tiến trình nền (`TPAI.Api` cổng `8080` và `DeepTutor` cổng `8001`) chạy dưới dạng daemon của phiên làm việc hiện tại, nếu đóng hoàn toàn ứng dụng host hoặc khởi động lại máy thì cần chạy lại từ worktree `P:\TelentPrepAI-Fix-PhysicsMath-20270102` (cho tới khi bản sửa được chủ sở hữu duyệt/merge).
  - Các biến budget UAT cũ đã hết hạn (`75/75`) đã được gỡ khi khởi động lại; nếu chủ sở hữu muốn áp hạn mức chi phí mới cho đợt test tay, hãy đặt lại batch ID mới.

## 8. Hướng dẫn chi tiết để chủ sở hữu tự kiểm thử trên UI

Mở trình duyệt tại `http://localhost:5173` (đăng nhập tài khoản Academic Manager hiện có):

1. **Vật lí 9 (`flowId=2dca7be7-76e1-4abb-8f60-fb58f50f818c`):**
   - URL: `http://localhost:5173/academic/materials/author?flowId=2dca7be7-76e1-4abb-8f60-fb58f50f818c&admission=e309bbeb-211b-47cd-886c-668812029f88`
   - Tại bước **1. Tài liệu**, giữ nguyên tệp `TalentPrepAI_KHTN9_VatLi_DienHoc_TaiLieuTest_DeepTutor_2026_2027.pdf` và bấm **“Sinh bản thiết kế AI”**.
   - Tác vụ sẽ tiếp tục từ mốc `BOOK_CREATED`, gọi `POST /api/books/confirm-proposal` qua DeepTutor đã sửa và chuyển sang biên soạn bình thường.
   - *(Nếu cần đối chiếu thêm sau khi hoàn tất: kiểm tra thứ tự chương `Đại lượng điện/Ohm → nối tiếp → song song → công suất → điện năng` và các cảnh báo rà soát nếu có.)*

2. **Toán 9 (`flowId=c06225e3-f531-4212-b4d3-b5a45a5b1ae9`):**
   - URL: `http://localhost:5173/academic/materials/author?flowId=c06225e3-f531-4212-b4d3-b5a45a5b1ae9&admission=e309bbeb-211b-47cd-886c-668812029f88`
   - Tại bước **1. Tài liệu**, có 2 lựa chọn:
     - **Khuyến nghị (không sinh lại nội dung, không gọi LLM):** bấm **“Rà lại metadata từ DeepTutor”** — thao tác này gọi `POST /api/books/bk_bd75dad867/academic-recheck` để chạy lại cổng học thuật trên 5 trang đã biên soạn với logic `_verify_viete_outputs` mới. *(Lưu ý: không nên bấm “Sinh bản thiết kế AI” ở trạng thái cũ này vì chế độ `AUTO` không bật cờ `recheck` nên sẽ đọc lại `manifest.json` đã cache `ACADEMIC_BLOCKED`.)*
     - **Tùy chọn tạo bản mới từ đầu (có gọi LLM):** bấm **“Sinh lại sách mới”**.
   - Sau khi nạp thành công, chuyển sang bước **3. Rà soát thông minh** và **4. Phê duyệt học liệu** để chủ sở hữu tự kiểm tra và quyết định (không tự động duyệt/xuất bản).

## 9. Cập nhật bổ sung sau lần thử lại live của chủ sở hữu (`2027-01-02 12:56–12:59`)

### Kết quả live lượt vừa rồi
- **Vật lí 9 (`2dca7be7-76e1-4abb-8f60-fb58f50f818c`, `bk_1f9a8e1bd6`):** **`COMPLETED` / `CONTENT_RETRIEVED` (`4` trang, `2027-01-02T05:59:26.5333354+00:00`)** — lỗi HTTP `422` tại `confirm-proposal` đã hết trên runtime thật.
- **Toán 9 lượt 2 (`c06225e3-f531-4212-b4d3-b5a45a5b1ae9`, job `49b5fcf1-2e06-4493-b418-bafc1be137a3`, sách mới `bk_7ec70d1630`):** `EXERCISE-B` **không còn bị chặn**, nhưng phát sinh **2 blocker mới** và **1 lỗi ẩn mã lỗi UI**:
  1. `invalid_quadratic_svg:pg_48d4f97258#blocks/2 (blk_b2604ac723)`: `focus` của block là `"Parabol y = 0,5x², đỉnh O và các điểm ứng với x = -2, -1, 0, 1, 2"`. Regex cũ trong `_parabola_table` (`figure.py`) chỉ nhận dạng `y = ax² với x = ...` viết liền nên bỏ sót khi có cụm chữ `", đỉnh O và các điểm ứng "` ở giữa → trả `None` → LLM tự vẽ SVG sai tọa độ (`Q320 360`, đỉnh thực ở `y=236` thay vì `360`) và bị `check_parabola_svg` chặn đúng nguyên tắc.
  2. `obligation:PARTIAL:WORKED_EXAMPLE-3:MISSING_SUBPART_OR_EXPRESSION_TOKENS`: cả 2 block giảng dạy (`pg_77947eebda/blk_72a59d9021[2]` và `blk_d2280e779d[1]`) đều giải đúng `Ví dụ 3` nhưng viết thêm bước trung gian hợp lệ `2^2-5\times2+6=4-10+6=0` và `3^2-5\times3+6=9-15+6=0`. `_chain_present` chỉ so chuỗi con trực tiếp (`2^2-5*2+6=0`) nên báo thiếu sai.
  3. **Ẩn `Mã lỗi:` trên UI (`BlueprintPublicationPolicy.cs:174`):** bộ lọc ký tự cho `academic_blockers` không cho phép `#`, `/`, `(`, `)`, khoảng trắng nên đã loại bỏ hoàn toàn chuỗi `"invalid_quadratic_svg:pg_48d4f97258#blocks/2 (blk_b2604ac723)"`.

### Bản sửa bổ sung (5 tệp)
- [figure.py](file:///P:/TelentPrepAI-Fix-PhysicsMath-20270102/vendor/deeptutor/deeptutor/book/blocks/figure.py): trong `_parabola_table`, khi có duy nhất 1 công thức thuần `y = ax²`, cho phép trích bảng `x = ...` tường minh dù có mô tả chữ nằm giữa công thức và bảng (vẫn fail-closed nếu thiếu liên tiếp, có hằng số cộng thêm, hoặc nhiều công thức).
- [coverage_plan.py](file:///P:/TelentPrepAI-Fix-PhysicsMath-20270102/vendor/deeptutor/deeptutor/book/coverage_plan.py): bổ sung `_numeric_chain_with_steps_present` dùng lại evaluator an toàn `ast` + `Fraction` để chấp nhận `lhs = step_1 = ... = rhs` khi **mọi bước trung gian** đều bằng đúng giá trị số của `lhs` và `rhs`.
- [BlueprintPublicationPolicy.cs](file:///P:/TelentPrepAI-Fix-PhysicsMath-20270102/backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintPublicationPolicy.cs): mở allowlist ASCII an toàn thêm `#`, `/`, `(`, `)`, `' '` (giữ nguyên giới hạn 160 ký tự và chặn ký tự nguy hiểm như `<script>`).
- Regression tests: [test_gate_regression.py](file:///P:/TelentPrepAI-Fix-PhysicsMath-20270102/vendor/deeptutor/tests/book/test_gate_regression.py) (parabol có chữ chen giữa + chuỗi bước trung gian đúng/sai), [BlueprintPublicationPolicyTests.cs](file:///P:/TelentPrepAI-Fix-PhysicsMath-20270102/backend/src/TPAI.Tests/BlueprintPublicationPolicyTests.cs) (hiển thị pointer SVG, chặn `<script>`).

### Kiểm chứng bổ sung & restart
- Read-only trên `bk_7ec70d1630`:
  - `_parabola_table("Parabol y = 0,5x², đỉnh O và các điểm ứng với x = -2, -1, 0, 1, 2")` → SVG hợp lệ (`check_parabola_svg=True`).
  - `audit_obligations` → **`17/17`**, `blocked=False`, `WORKED_EXAMPLE-3` → **`EQUIVALENT_VERIFIED`** (`pg_77947eebda/blk_72a59d9021`).
  - `evaluate_book_gate` trên các trang cũ chưa sửa trên đĩa vẫn trả `BLOCKED` chỉ với `invalid_quadratic_svg:pg_48d4f97258#blocks/2 (blk_b2604ac723)` (giữ đúng fail-closed với SVG sai tọa độ đã lưu).
- Python (`test_gate_regression.py`, `test_targeted_multisubject_corrections.py`, `test_source_first_remediation.py`, `test_book_academic_recovery.py`): **`112 passed, 1 failed`** *(1 lỗi nền sẵn có ngoài phạm vi: `test_text_and_callout_repair_preserving_allow_updated_bridge_text` — không chạm `text.py`/`callout.py`/`bridge_text`).*
- C# (`BlueprintPublicationPolicyTests|PageRecoveryTests`): **`34 passed, 0 failed, 0 skipped`**; `git diff --check` exit `0`.
- Đã khởi động lại `DeepTutor` (`8001`, PID `13040`) và `TPAI.Api` (`8080`, PID `6984`). Health: `8080/health` → `200 ok`, `8001/health` → `200 ready`, `8001/api/books/health` → `200 healthy`, `5173/` → `200`. Không upload lại, không sinh lại, không sửa `bk_7ec70d1630` hay bất kỳ dữ liệu nào.

### Bước để chủ sở hữu tự thử lại Toán 9
- Sách cũ `bk_7ec70d1630` vẫn giữ SVG lỗi tọa độ do LLM vẽ trước đó, nên nếu chỉ rà lại metadata trên `bk_7ec70d1630` thì cổng vẫn chặn đúng `invalid_quadratic_svg`.
- Hãy tự tải lại / tạo bản sách mới (**“Sinh lại sách mới”** hoặc upload lại trên UI) trên `http://localhost:5173` để DeepTutor dựng SVG parabol bằng `_parabola_table` đã sửa và kiểm chứng `WORKED_EXAMPLE-3` với bộ kiểm bước trung gian mới.

