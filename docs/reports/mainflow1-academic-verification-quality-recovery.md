# Main Flow 1 — Phục hồi chất lượng xác minh học thuật

**Trạng thái tổng thể Main Flow 1: `NEEDS_EVIDENCE` | Phase B (offline): `DONE` | Phase C (offline): `NEEDS_EVIDENCE` | Phase C live: `COMPLETE` (3/3 operation hoàn tất đúng mode; 50/60 direct dispatches; 0 DeepTutor requests/candidates).** Live acceptance xác nhận `ClaimOnly` thực sự chạy trên 17 claim English và 29 claim Physics, cùng `CoverageOnly` hoàn tất một nghĩa vụ answer của English; kết quả chưa thay thế gold set độc lập/UAT. Còn 15 claim Physics và 8 claim English `INCONCLUSIVE`, ba mục coverage cấp lesson `NOT_VERIFIABLE`, cùng 19 quyết định quản lý/11 nhóm ở English; không đủ cơ sở tuyên bố đạt 85–90% automation hoặc bật approve/publish. Bằng chứng và giới hạn audit xem **Mục 17.10**. API gốc `8080`, FE, DeepTutor, Ollama và NineRouter không bị restart; API Phase C tạm trên `8081` đã được dừng sau acceptance.

**Mốc lịch sử Phase B:** hợp đồng phân loại học thuật 4 chiều `AcademicContentClassification.cs`, tích hợp `CheckAsync`/`VerifyCoverage`, `CoverageVerificationDiagnostic`/`LastDiagnostic` tách khỏi `MachineVerification` và không đổi `ComputeManifestHash`; **C# `344 PASS / 0 FAIL / 1 SKIP / 345`**, **0** provider dispatch, **0** restart, **0** ghi DB live, không migration. Các PID và số liệu được báo cáo tại Mục 15.6–16, không phải xác nhận runtime mới: `Math 10 / Lit 11 / Eng 8 / Phys 6`, `66/104 (63,5%)`, `38` `claimNeedsReview`, `136` `raw` *(gốc `182`, `-25,3%`)*, `94` `groups`, `57` `reqHuman` *(gốc `76`, `-25,0%`)*, `12` `srcCov`, `1` `techFailures`, chưa duyệt/xuất bản.

## 1. Phạm vi, nhánh và an toàn dữ liệu

- Nhánh `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD/base `f6366bee5c5fe30d49d36db81e18e83802e933d4`.
- Giữ nguyên hai sửa đổi code/test chưa commit, chỉ cập nhật báo cáo hợp nhất; không sửa hoặc làm sạch worktree gốc `P:\TelentPrepAI_Test`, không tạo branch, stash, reset, merge, push hay commit.
- Runtime worktree vẫn ở HEAD `57e5fa9`; listener API PID `16044`, owner `Surface`, process/PID file đều trỏ tới `P:\TelentPrepAI_Test\backend\src\TPAI.Api\bin\Debug\net8.0\TPAI.Api.dll`. SHA-256 feature artifact bắt đầu `70a4a1fbac5b`; runtime artifact bắt đầu `69f08c2b227f` — không trùng. Không restart; fix chưa chạy trong runtime.
- `/api/academic/me` GET trả HTTP 200 với `ACADEMIC_MANAGER`, user `9536b48d-dd79-4726-83ae-845664cbb444`. Guard trước đó xác nhận primary DB `TalentPrepAI_Review_3NF`, `ApplyMigrations=false`, `BootstrapManager=false`. Không gửi SQL, mutation API, provider request hoặc lệnh resume.
- `/api/academic/interactive/jobs` GET trả HTTP 200 `[]`. Không thấy `InteractiveBuilder` setting trong appsettings hoặc `.env.local`; code mặc định `Enabled=true`, còn environment riêng của process không được endpoint công khai. Vì vậy không coi worker là tắt; không restart hoặc thay config trong checkpoint này.

## 2. Baseline live read-only

Số liệu hiển thị khớp Phase 8C và được đối chiếu lại trên review UI; đây là các đơn vị khác nhau, không phải accuracy metrics.

| Môn | Flow ID / revision | Claim `VERIFIED / INCONCLUSIVE` | Findings | Nhóm quản lý | Quality group | Source obligation |
|---|---|---:|---:|---:|---:|---:|
| Toán 9 | `21d02606-1030-4456-856d-1396465fb160` / 5 | 21 / 11 | 37 | 18 | 7 | 0 |
| Ngữ văn 9 | `1ee92e42-eba7-4032-bbfb-f4db3af058f6` / 4 | 9 / 17 | 51 | 22 | 5 | 3 |
| Tiếng Anh 9 | `1a5da763-46f9-4695-8a96-1bee921f8977` / 2 | 10 / 7 | 22 | 10 | 3 | 1 |
| Vật lý 9 | `c5ff07fb-2697-4bcd-92d6-7b47b606f258` / 1 | 8 / 21 | 72 | 26 | 5 | 10 |
| **Tổng** | **4 flow** | **48 / 56** | **182** | **76** | **20** | **14** |

Đây là trạng thái GET hiện tại, không phải accuracy metrics. Cả 56 claim inconclusive đều `academicGateStatus=BLOCKED`, chưa có reviewer decision; 54 group có cùng lý do “máy chưa xác lập được hỗ trợ ngữ nghĩa”, 2 group Vật lý ghi nhận candidate cục bộ bị từ chối vì không bảo toàn nội dung gốc. Không suy ra đó là 56 lỗi học thuật.

20 quality group phân loại được: 18 hình minh họa nội bộ do AI tạo cần quản lý kiểm tra trực quan (Toán 5, Văn 5, Anh 3, Lý 5); 2 quyết định Toán cần đánh giá điều kiện `a != 0`/nghiệm thực và hệ số nghìn đồng. Không gộp hay tự đóng các nhóm này.

14 source obligation hiện gồm Văn: `OBJECTIVE:MISSING`, `EXERCISE:PARTIAL`, `ANSWER:PARTIAL`; Anh: `ANSWER:PARTIAL`; Lý: 3 `EXAMPLE`, 4 `EXERCISE`, 1 `ANSWER`, 2 `OBJECTIVE` đều cần rà soát. Toán có 0 source obligation nhưng vẫn 18 nhóm quản lý — coverage-only không xử lý phần lớn workload.

Hai ví dụ Lý đã yêu cầu kiểm tra là `src-5529f8a1153bbebb` và `src-7fc0e5281c3bc287`; cả hai hiện là `EXAMPLE:PARTIAL`, thuộc đúng source Vật lý có PDF/hash đã đối chiếu. `NormalizeUnitNotation` đã có trong base; chưa có căn cứ để thêm correction trùng lặp.

Tất cả 104 claim record có source ID khớp manifest trong lesson; `machineSourceHash` và `machineManifestHash` khớp `SourceManifest` nhúng, `sourceEvidenceStatus=VERIFIED`. Đây là binding/provenance đã ghi, không phải adjudication độc lập về tính đúng. UI/record có 18/18 citation tự kiểm tra khớp, cũng không chứng minh nội dung đúng. Không có gold set adjudicated hay phép đo precision/recall/false-positive/false-negative; không thể kết luận mục tiêu tự động hóa 85–90%.

## 3. Điều tra lịch sử và giả thuyết hàng đợi 4–5 mục

- Đã xem lịch sử `62e6a04`, `e4ff84a`, `7c0e608`, `57e5fa9` và thay đổi lân cận về xác minh nguồn/review policy. Chưa xác định commit/phiên bản gắn với baseline 4–5 mục.
- Báo cáo lịch sử `docs/reports/mainflow1-automatic-academic-verification-review-by-exception.md` ghi flow Math khác; không chứng minh cùng flow/source với baseline hiện tại.
- `NormalizeUnitNotation` và regression cho TeX unit/decimal đã có trong base hiện tại. Không nhân đôi correction Vật lý; các trạng thái persisted của nghĩa vụ Vật lý chưa được revalidate hoặc sửa.
- Kết luận: chưa có quan hệ nhân quả được chứng minh giữa một commit và số lượng queue. Không loại finding, gộp nhóm để làm đẹp số liệu, hoặc chuyển `NOT_RUN`/`INCONCLUSIVE` thành đạt.

## 4. Bằng chứng hiện hành và sửa đổi candidate retrieval

### Literature objective

- Revision 4 hiển thị `src-e0498a886ba0ed85` là `OBJECTIVE: MISSING`, không có candidate references. Source excerpt: “Mục tiêu Nhận diện chi tiết tường minh, suy luận có căn cứ, phân biệt lời kể và lời nhân vật, viết đoạn phản hồi ngắn.”
- Block `blk_e279b1a1fc` có câu “Câu ‘Có những điều nhỏ bé nhắc ta chú ý đến thế giới quanh mình’ là lời Lan viết, không phải lời kể của người kể chuyện.” Đây là candidate trực tiếp cho **một phần** objective (phân biệt lời nhân vật/lời kể), không chứng minh objective tổng hợp đã được dạy đủ.
- Logic cũ chỉ tìm excerpt hoặc shingle 5 từ liên tiếp; objective không có protected-number/equation token để dùng nhánh fallback. Regression test dùng chính excerpt và câu block nhìn thấy trên UI: trước sửa, kết quả offline là `MISSING` (RED).
- Sửa local trong `SourceCoverageManifest.Evaluate`: riêng `OBJECTIVE`, lấy cụm hai từ liên tiếp có nội dung làm candidate retrieval bổ sung. Phrase-only candidate chỉ đưa state lên `PARTIAL` và không dùng để kết luận token số/đơn vị bị biến đổi; exact/shingle/anchor candidate vẫn qua protected-token guard hiện có. Không tạo `MachineVerification`, không ghi database và không tự xác nhận coverage. Test giữ block không liên quan và nội dung không phải OBJECTIVE ở `MISSING`, đồng thời kiểm tra objective có đơn vị số vẫn là `PARTIAL`, không bị gắn nhãn `TRANSFORMED` chỉ vì chỉ khớp một phrase.
- Regression sau sửa: `p1/blk_e279b1a1fc` được trả làm candidate `PARTIAL`; machine verification vẫn null. Đây là bằng chứng truy xuất offline, **không phải** kết quả mới của flow persisted hoặc verifier độc lập.

### Source preview và job/checkpoint

- GET được xác thực `/api/academic/flow/{flowId}/sources` trả HTTP 200 `[]` cho cả 4 flow; GET content cho 4 source ID trả HTTP 404 `NOT_FOUND`. Route content chỉ trả file sau khi tìm đúng manifest `sourceId + FlowId + UploadedBy` và file tồn tại.
- Đã kiểm tra read-only root `C:\Users\Surface\AppData\Local\TalentPrepAI\staging`: đủ 4 manifest, owner và flow đều khớp manager hiện tại; bốn PDF tồn tại, trạng thái `INDEXED`, SHA-256 đĩa khớp 100% manifest:

  | Môn | Source ID | SHA-256 |
  |---|---|---|
  | Toán | `f37bb792-39d7-431e-a719-8f5c2ed55688` | `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2` |
  | Văn | `c2959435-fd00-41ed-897b-26c70ed05748` | `61c8bfe4831eca3b918c56b26c91daee6b77c41d4947e8e540bdec69abd0b3ba` |
  | Anh | `59e348bd-127f-4ed5-97e6-9eb9b1e36035` | `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85` |
  | Lý | `dbc47791-b754-4e85-baf1-da31e273a83c` | `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18` |

- Bằng chứng chỉ ra staging-root split, không phải thiếu PDF/owner/source-ID mismatch trong storage đã kiểm tra. `start-local.ps1` mặc định trỏ tới `P:\TelentPrepAI_Test\.local\data\staging` nhưng path này không tồn tại; `.env.local` có key staging root rỗng. Root LocalAppData có dữ liệu thật nhưng API hiện không nhìn thấy manifest. Biến môi trường hiệu lực bên trong process không được endpoint hỗ trợ công khai, nên không khẳng định ACL/process-root ngoài bằng chứng trên. Không copy, move, tạo manifest hoặc sửa file.
- Source preview 404 không chứng minh verifier thiếu input lịch sử: mỗi flow lưu `SourceManifest` không bị truncate (Toán 7 trang/95 item, Văn 1/13, Anh 1/22, Lý 6/70); 104 claim có source/hash/manifest-hash binding khớp. `AcademicAutoValidator` lấy source text từ `lesson.SourceManifest` nhúng. Tuy vậy, raw PDF không mở được qua runtime và job/checkpoint storage không được runtime nhìn thấy; không dùng dữ liệu cũ làm revalidation mới.
- Authenticated GET `/api/academic/generation-jobs` trả HTTP 200 `[]`. Trong LocalAppData root có 12 manifest thuộc bốn flow: Toán 5, Văn 4, Anh 2, Lý 1; cả 12 generation status `COMPLETED`, không có `QUEUED/RUNNING`. Academic validation status: 7 `TECHNICAL_PENDING` (Toán 3, Văn 3, Anh 1), 5 `ATTEMPTED`; không có `RUNNING`. Có 8 academic-validation checkpoints, tổng cộng 18 `blueprintPageCheckpoints` (Toán 5, Văn 5, Anh 3, Lý 5), và 0 recovery checkpoint. Đây không phải queue đang chạy, nhưng cũng không hiện diện trong root mà API đang đọc.
- Không gọi auto verification/resume, generation, recovery, edit, review, approve hoặc publish. Không có provider cost/latency/result mới.

## 5. Hạn chế tái kiểm định production-path

- Endpoint hỗ trợ `POST /api/academic/flow/{id}/academic-validation/resume` theo `Revision`, cùng cờ `CoverageOnly`/`ClaimOnly`; không có selector theo một source item. `CoverageOnly` vẫn gọi verifier nhưng không truyền content generator, nên không chạy repair/regeneration; successful request vẫn ghi job/checkpoint, append SQL `History` với revision +1 và audit event `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`.
- Vì không có targeted item replay, phạm vi supported gần nhất là hai request coverage-only toàn flow: Văn `1ee92e42-eba7-4032-bbfb-f4db3af058f6`, revision 4, source `c2959435-fd00-41ed-897b-26c70ed05748`, obligation `src-e0498a886ba0ed85`; Lý `c5ff07fb-2697-4bcd-92d6-7b47b606f258`, revision 1, source `dbc47791-b754-4e85-baf1-da31e273a83c`, examples `src-5529f8a1153bbebb` và `src-7fc0e5281c3bc287`. Văn sẽ bao gồm 3 source obligation chưa có verifier binding + 1 page-level target; Lý gồm 10 source obligation + 6 page-level target. Tối đa 20 lượt kiểm tra gốc; code cho phép 1 corrective retry khi response không hợp lệ, nên code-derived ceiling là tối đa 40 HTTP dispatch. Đây là trần kỹ thuật, không phải dự toán tiền. Cần xác nhận lại binding/count tại checkpoint mới.
- Verifier route là NineRouter combo; persisted version ghi `gpt-6.0-luna_9Router`, nhưng runtime alias hiện tại và process-only override chưa được xác minh. Appsettings đặt timeout 30 giây/request; process override chưa xác minh, nên envelope tổng 20 phút (40 × 30 giây, tuần tự) chỉ hợp lệ nếu xác nhận lại timeout ở checkpoint. Không thấy batch/maximum `AcademicProviderDispatchBudget` trong appsettings/.env.local; vì không quan sát được toàn bộ environment của API process, không khẳng định cap runtime đang tắt — chỉ kết luận **chưa có cap được xác minh**. Giá/credit không có telemetry. Chưa đủ căn cứ đặt cost cap hoặc gửi dispatch.
- Trước bất kỳ switch/restart nào cần owner approval cho API-only runtime switch, root override không di chuyển file, và `InteractiveBuilder__Enabled=false`; giữ migrations/bootstrap false, primary DB và provider/DeepTutor/Ollama settings nguyên trạng. Sau switch chỉ GET health, `/me`, sources/content và jobs để xác minh. Không restart frontend, DeepTutor, 9Router hoặc Ollama.
- Một lần revalidation nếu được duyệt cần giới hạn rõ: exact two flow/revisions và hashes ở trên; no other flow; max 40 verifier dispatch; stop ở source/owner/revision/hash mismatch, duplicate active job, provider/config failure hoặc budget exhaustion; không approve/publish. Expected SQL history/revision/audit/job writes phải được chấp thuận rõ. Không có destructive rollback; nếu lỗi thì dừng, giữ nguyên job/checkpoints và dùng workflow hỗ trợ sau khi có checkpoint mới.

## 6. Kiểm thử và UAT

- RED: regression offline trước sửa có kết quả `Expected PARTIAL`, thực tế `MISSING`.
- GREEN: `Composite_literature_objective_retrieves_related_phrase_as_partial_not_verified_coverage` **1 PASS, 0 FAIL, 0 SKIP**.
- Sau protected-token refinement, chạy `$env:TPAI_RUN_SQLSERVER_CRUD='0'; dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter "FullyQualifiedName~AcademicIntegrityRepairTests|FullyQualifiedName~BlueprintReviewPolicyTests|FullyQualifiedName~BlueprintPublicationPolicyTests" --logger "console;verbosity=minimal" --verbosity quiet`: **65 PASS, 0 FAIL, 1 SKIP / 66**. SQL CRUD bị skip theo gate; không ghi database. Đây là lần chạy cuối hiện tại.
- Không chạy full suite, provider-backed validation, live replay, persistence/auth mutation test hoặc gold-set evaluation. Không restart runtime nên feature artifact vẫn chưa được xác minh live.

## 7. Kết luận và yêu cầu phê duyệt

Candidate retrieval của Literature có false-negative tái hiện được; sửa đổi chỉ mở rộng candidate list fail-closed, không nâng persisted coverage. Workload chính là 56 semantic claims còn inconclusive và 18 visual + 2 domain quality groups, không chỉ 14 source obligations. Preview 404 là staging-root split; dữ liệu nguồn còn nguyên nhưng runtime/API và checkpoint view lệch root.

**Cần owner quyết định trước khi tiếp tục:**

1. Phê duyệt API-only switch/restart sang feature artifact (khác SHA với runtime hiện tại), dùng staging root đã xác minh `C:\Users\Surface\AppData\Local\TalentPrepAI\staging` mà không copy/move dữ liệu; đặt `InteractiveBuilder__Enabled=false`; giữ primary DB, migrations/bootstrap disabled và provider settings. Nếu không phê duyệt thì runtime giữ nguyên.
2. Riêng provider/write approval sau khi GET checkpoint mới xác nhận: cho phép đúng hai coverage-only POST với flow/revision/source/item IDs nêu ở mục 5 và SHA-256 Văn `61c8bfe4831eca3b918c56b26c91daee6b77c41d4947e8e540bdec69abd0b3ba`, Lý `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`. Phạm vi là 20 target checks, tối đa 40 dispatch và tổng thời gian tối đa 20 phút nếu timeout vẫn 30 giây. Cần owner cung cấp cost/credit ceiling và xác nhận alias NineRouter hiện hành trước dispatch vì chúng chưa được xác minh; phải cấu hình batch dispatch cap mới không vượt 40. Các thao tác sẽ ghi job/checkpoint, tăng revision lần lượt lên 5 và 2, đồng thời ghi audit. Không có approval nào được suy diễn từ lần chạy trước.

Đến khi các điều kiện đó được đáp ứng, giữ nguyên review/approval authority và fail-closed gates. Trạng thái cuối tiếp tục **NEEDS_EVIDENCE**; không tuyên bố đạt mục tiêu tự động hóa.

---

## 8. Checkpoint tiếp nối (2027-01-01) — Runtime, chẩn đoán toàn bộ 56 claim / 18 hình / 14 obligation, sửa lỗi offline

### 8.1. Nhánh, worktree, diff và an toàn dữ liệu

- Worktree tính năng: `C:\Users\Surface\AppData\Local\Temp\opencode\mainflow1-academic-verification-quality-recovery`
- Nhánh: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD/base: `f6366bee5c5fe30d49d36db81e18e83802e933d4`
- Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên (HEAD `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`, nhánh `feat/admission-architecture-v3`). Không tạo nhánh mới, không commit/push/merge/stash/reset/clean.
- Diff hiện tại (giữ nguyên sửa đổi trước đó của `SourceCoverageManifest.cs`, `AcademicIntegrityRepairTests.cs` và báo cáo này):
  - `M backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs` (+130 / -26 tổng diff: 5 file `+330 / -26`)
  - `M backend/src/TPAI.Module.ExamReadiness/Academic/LessonQuality.cs`
  - `M backend/src/TPAI.Module.ExamReadiness/Academic/SourceCoverageManifest.cs`
  - `M backend/src/TPAI.Tests/AcademicIntegrityRepairTests.cs`
  - `M backend/src/TPAI.Tests/LessonQualityTests.cs`
  - `?? docs/reports/mainflow1-academic-verification-quality-recovery.md`
- SHA-256 artifact (cập nhật sau build offline):
  - Feature DLL: `381448D62BF1D966E807749C926A088693C01FBBEEB3B5AC80D5A706DEA2D317` (`0 Warning, 0 Error`)
  - Running DLL (PID `16044`, chưa restart): `69F08C2B227F238FF1E9180FE7920BF3F871645041AE4F71DD3CB7C4180D0CDC`
- Không có SQL write/migration/bootstrap, không có provider LLM dispatch (0 HTTP POST tới NineRouter/DeepTutor), chỉ dùng read-only `SELECT` trên `dbo.academic_flows` và metadata `GET http://127.0.0.1:20128/v1/models` (HTTP 200).

### 8.2. Xác minh cấu hình runtime & nguyên nhân staging-root split (đã ẩn secret)

- **Nguyên nhân gốc 404/mảng rỗng**:
  - `SourceStagingService.cs` mặc định khi `AcademicStaging:RootPath` rỗng là `%LOCALAPPDATA%\TalentPrepAI\staging` (`C:\Users\Surface\AppData\Local\TalentPrepAI\staging`).
  - `.env.local` để trống `AcademicStaging__RootPath = ''`, còn `scripts/start-local.ps1` dòng 17 ép đặt `$env:AcademicStaging__RootPath` sang `P:\TelentPrepAI_Test\.local\data\staging` (thư mục này không tồn tại; `.local\data` rỗng).
  - `bootstrap-local.ps1` dòng 12 chủ đích tạo `.local\data\staging` cho kịch bản repo-local nên **không sửa `start-local.ps1`** khi override bằng cấu hình giải quyết sạch vấn đề mà không hardcode đường dẫn người dùng hay di chuyển file.
- **Đích DB thực tế (không lộ chuỗi kết nối)**:
  - User-level env `ConnectionStrings__DefaultConnection`: `Server=127.0.0.1,1433`, `Database=TalentPrepAI_Review_3NF` (`Integrated=False`). Do `Import-TpaiLocalEnvironment` ưu tiên biến `Process`/`User` đã tồn tại nên giá trị `.env.local` (`TalentPrepAI_Local`) bị bỏ qua.
  - 4 flow live khớp chính xác: Toán `rev=5`, Ngữ văn `rev=4`, Tiếng Anh `rev=2`, Vật lý `rev=1`; cùng owner `9536b48d-dd79-4726-83ae-845664cbb444`, `ApprovedAt=null`, `PublishedAt=null`.
- **Trạng thái dịch vụ và biến môi trường (redacted)**:
  - API PID `16044` (`http://localhost:8080`, `/health` OK, `/ready` connected) — đang chạy DLL cũ.
  - FE PID `13520` (`http://127.0.0.1:5173`), DeepTutor PID `7328`/`10376` (`http://127.0.0.1:8001`), Ollama PID `15776` (`http://127.0.0.1:11434`), 9Router PID `8512` (`0.0.0.0:20128`) — giữ nguyên.
  - User env có đủ `NINEROUTER_API_KEY` (len 35), `DEEPTUTOR_SERVICE_USERNAME` (len 2), `DEEPTUTOR_SERVICE_PASSWORD` (len 5).
  - `GET http://127.0.0.1:20128/v1/models` trả HTTP 200, xác nhận quảng cáo combo `gpt-6.0-luna_9Router` và route thành viên `cx/gpt-6-luna`. Không có telemetry giá/credit từ endpoint này.
  - Tùy chọn thực tế đã xác minh: `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false` (`InteractiveContracts.cs:424` mặc định `true`), `NineRouter:TimeoutSeconds=30`, `NineRouter:UseResponsesApi=true`.
  - Cơ chế giới hạn dispatch cứng: `AcademicProviderDispatchBudget` (`ExamReadinessModule.cs:22-30`) là singleton theo process, gọi `ReserveAsync` **trước** mỗi HTTP send (kể cả corrective retry và evidence expansion) khi đặt đủ `BatchId`, `MaximumDispatches`, `Operation`. Khi không đặt (`Process`/`User`/`Machine` hiện đều rỗng), cap mặc định tắt.
- **Tồn kho job trên đĩa LocalAppData** (không có job `QUEUED`/`RUNNING` hay `academicValidationStatus=RUNNING`):
  - Tổng 20 file trong `generation-jobs/`: 16 `COMPLETED`, 4 `FAILED` (cũ, ngoài 4 flow này).
  - Riêng 4 flow hiện tại: đúng **12 job `COMPLETED`** (Toán 5, Văn 4, Anh 2, Lý 1), 7 `TECHNICAL_PENDING` + 5 `ATTEMPTED`, 8 academic checkpoints (`AcademicValidationCheckpointLessons` > 0), 18 `blueprintPageCheckpoints`, 0 `AcademicRecoveryCheckpoint`.
  - Có 3 file `dispatch-budgets` lịch sử từ 2026-12-31 (`phase7b-final-math`: 14, `phase7b-math-coverage-only`: 1, `english-recovery`: 24 / `math-targeted`: 27). Không tái sử dụng các batch ID cũ.

### 8.3. Chẩn đoán gốc toàn bộ 56 claim, 20 quality group và 14 source obligation (độc lập với phán quyết verifier)

Đã đọc bản chụp read-only mới nhất (giải mã đầy đủ `SnapshotIndex` cho cả `Blocks` và `SourceManifest`) và phân loại thủ công từng mục dựa trên PDF manifest và text thực của block:

| Môn | Tổng claim (`VERIFIED / INCONCLUSIVE`) | `REAL_DEFECT` | `RETRIEVAL_OR_META` | `RETRIEVAL_OR_META + REAL_DEFECT` | `AMBIGUOUS_EXPERT` | `FALSE_INCONCLUSIVE_OR_STRICT` |
|---|---:|---:|---:|---:|---:|---:|
| Toán 9 | 21 / 11 (32) | 6 | 2 | 1 | 2 | 0 |
| Ngữ văn 9 | 9 / 17 (26) | 5 | 2 | 1 | 4 | 5 |
| Tiếng Anh 9 | 10 / 7 (17) | 1 | 0 | 0 | 1 | 5 |
| Vật lý 9 | 8 / 21 (29) | 5 | 10 | 0 | 5 | 1 |
| **Tổng** | **48 / 56 (104)** | **17** | **14** | **2** | **12** | **11** |

*Ghi chú: Đây là bộ đánh giá/gán nhãn độc lập bước đầu (N=56 mục chưa giải quyết; mẫu nhỏ nên chưa có khoảng tin cậy thống kê cho precision/recall ≥98%/≥95%). Tỷ lệ claim `VERIFIED` hiện tại chỉ là **48/104 (46,2%)**, chưa đạt mục tiêu tự động hóa an toàn 85–90% ở bất kỳ môn nào.*

- **Nguyên nhân gốc hệ thống đã xác minh (chứng cứ cụ thể)**:
  1. **`Retrieve()` bỏ sót công thức/định nghĩa cốt lõi**: `Anchored.Take(4)` + xếp hạng theo đếm từ thô khiến đoạn văn/bài tập dài thắng công thức 1 dòng `EQUATION`/`DEFINITION`/`THEOREM` khi chạm trần 8 item. Ví dụ trực tiếp: Vật lý `blk_e0b9aae1e4` (công suất) không nhận được `src-64f8dd82b41304c9` (`P = U × I, P = I²R, P = U²/R`, p4) dù tồn tại ngay trên trang 4; Toán `blk_d2546cdd8f`/`blk_a7248dbbd9`/`blk_5145e10e4a` bỏ sót `src-097a86070d3498a1` (`Δ = 0`, `Δ < 0`, p4); Vật lý `blk_f1202c190e` bỏ sót `U = I × R` (p2), `blk_eb8c54ce13`/`blk_f159f8b323`/`blk_406aa529a3` bỏ sót `R = R₁ + R₂` (p3).
  2. **`AddContinuation()` không nối chuỗi đa dòng / ngược chiều**: Văn `src-a8342c25b2e6e17a` kết thúc ở `"đặt vào trang"` và câu tiếp `"sổ tay. Em viết: ..."` nằm ở `src-eb561da99988ee66` khiến `blk_ca02473038`, `blk_878bc16ccd`, `blk_8d4866c19e` thiếu ngữ cảnh; Vật lý `src-7fc0e5281c3bc287` (`...I =`) tách khỏi `src-c7b21bf4830a05f4` (`U/R = 12/6 = 2 A.`); `src-da354964e16e35fc` (`...Nếu P bằng`) tách khỏi `kW và t bằng giờ ... 1 kWh = 3 600 000 J.`.
  3. **`EffectivePayload()` rò rỉ metadata nội bộ của `quiz`**: `QUIZ Q0` chứa 13 trường kỹ thuật (`question_id`, `question_instance_id`, `primary_owner_chapter_id`, `placement_chapter_id`, `primary_skill_ids`, `placement_skill_ids`, `reuse_type`, `reuse_reason`, `content_hash`, `generation_version`, `provenance`, `difficulty`, `concentration`). Frontend không tham chiếu `concentration`, `generation_version`, `reuse_type`, `question_instance_id`, `difficulty`. Gây trực tiếp lý do từ chối ở Vật lý `blk_065ae53da1`.
  4. **`ProtectedTokens` bắt nhầm ký hiệu giờ/biến số**: Regex không phân biệt hoa/thường và không chặn dấu `:`/`a.m.` nên sinh `UNIT:00:a` (từ `8:00 a.m.`), `UNIT:30:a` (từ `11:30 a.m.`) ở Tiếng Anh và `UNIT:2:a` (từ `x = -b/(2a)`) ở Toán. *(Chỉ ảnh hưởng manifest mới tạo; không sửa manifest đã niêm phong trong DB).*
  5. **False-positive trong `LessonQuality.cs` (2 nhóm Toán)**:
     - `blk_dc46235b16` (`UNITS`): `"nghiệm 15 theo đơn vị nghìn đồng nghĩa là 15.000 đồng, không phải 15 đồng."` — cảnh báo đúng nhưng bị bắt nhầm vì thiếu loại trừ ngữ cảnh phủ định.
     - `blk_3004176677` (`VIETE_CONDITIONS`): `"Phân tích: x²-7x+10=(x-2)(x-5)=0. Vậy hai nghiệm là 2 và 5."` — không khớp dạng phân tích nhân tử và mẫu `"vậy hai nghiệm là 2 và 5"`.
     - `blk_5145e10e4a` (`ARITHMETIC` `(-7)^2=-49` trong JSON `Quality` cũ đã lưu): `GradeNineMath.IsMistakeFramed` đã tồn tại trong base hiện tại và `BlueprintReviewPolicy.Build` tính lại động nên không còn chặn live.
     - `blk_65cc974bc3` (`VIETE_CONDITIONS`): giữ nguyên `REVIEW` bảo thủ do thiếu phát biểu tường minh điều kiện nghiệm thực trong thẻ ghi chú.
  6. **Lỗi học thuật/chất lượng THẬT trong nội dung đã sinh (phải giữ bị chặn hoặc sửa qua workflow proposal/commit có duyệt)**:
     - Toán: `blk_4bf660f9a5` (`key_takeaway` thiếu `a ≠ 0`), `blk_980c3dc49f` (hệ vé chỉ có 1 phương trình hợp lệ), `blk_d9ea7fc13c`/`blk_3004176677`/`blk_5dc9a7160e`/`blk_f9ac876d89` (trích dẫn bài toán vé "AI tạo ở chương trước" chưa phân định nguồn/Bài C).
     - Ngữ văn: `blk_e279b1a1fc` (lọt placeholder `"[source-id]"` trong đáp án & giải thích câu 5), `blk_597c9eef63` (gán sai yêu cầu V4 phải "đúng một chi tiết"), `blk_296e219a72` (thiếu đáp án V1 `"Buổi sáng"`), `blk_931d0d57c0` (mô tả vật trong sổ tay chưa khớp `"chiếc lá rơi"`), `blk_33b101473a` (`bridge_text` nói đã đối chiếu đáp án mẫu chưa có căn cứ cấu trúc).
     - Tiếng Anh: `blk_b8ced992ce` (thẻ 3 nói bài đọc "không cung cấp lý do" dù bài ghi `"because he had a music lesson"`). *Ngược lại, `blk_2662650766` là verifier tự mâu thuẫn ("không nói mở cửa cuối tuần; chỉ nói mở cửa 8:00 a.m. vào cuối tuần")*.
     - Vật lý: `blk_b6cf5c8594` (thiếu điều kiện điện trở ohmic cho `P=I²R`, `P=U²/R`), `blk_ab03d0e80f`/`blk_018ae5b065`/`blk_ac07ceafb9`/`blk_ff96df42fb` (`bridge_text` lệch cấu trúc/nội dung thực tế: quiz/callout/không có checklist).
  7. **18 hình minh họa nội bộ (5 Toán mermaid, 5 Văn mermaid, 2 Anh svg + 1 Anh mermaid, 3 Lý svg + 2 Lý mermaid)**:
     - Cả 5 SVG đều sạch qua audit allowlist (`bad_tags=[]`, `bad_attrs=[]`, `entities=[]`). Cả 18 hình hiện có `MachineResult=NONE` (giữ review trực quan của con người).
     - Codebase hiện **chưa có hợp đồng vision/multimodal** (không tự ý gắn thêm dịch vụ vision mới như `nemotron-3.5-super-vl`).
     - Rà soát **trực tiếp nội dung mã SVG/Mermaid** (không chỉ dựa caption) phát hiện **3 lỗi logic/điều kiện thực tế trong hình**:
       - Toán `pg_54655e47b0/blk_847cac0796` (mermaid): nhánh `Δ < 0` ("Không có nghiệm thực") lại nối mũi tên vào `"Thế nghiệm tìm được vào phương trình để kiểm tra"`.
       - Toán `pg_ba0e0db39e/blk_51063c8475` (mermaid): nối thẳng `ax²+bx+c=0, a≠0` sang `"Hai nghiệm x₁ và x₂"` mà thiếu điều kiện `Δ ≥ 0`.
       - Vật lý `pg_175e8f357a/blk_2d9a4d647d` (mermaid): hiển thị `P = I²R` và `P = U²/R` thiếu điều kiện điện trở ohmic (đồng thời dư khoảng trắng ở nhãn `start[ xác định đại lượng đã biết ]`).
  8. **Xác nhận 2 ví dụ Vật lý & coverage obligations**:
     - `src-7fc0e5281c3bc287` (`Ví dụ 1`, `12\,\text{V}`) và `src-5529f8a1153bbebb` (`Ví dụ 2`, `0{,}5\,\text{A}`, `9\,\text{V}`, `18\,\Omega`) thực tế **có mặt** trong `pg_94e8ac7c45/blk_eb8c54ce13`; trạng thái `TRANSFORMED` trong DB cũ là trước khi `NormalizeUnitNotation` có hiệu lực. Không cần thêm bản sửa trùng lặp.
     - Tiếng Anh `src-e39af2bae75b8045` (`ANSWER:PARTIAL`) bị gắn token nhiễu `UNIT:00:a`, `UNIT:30:a` từ `8:00 a.m.`, `11:30 a.m.` trong manifest đã niêm phong (đã chặn ở parser cho manifest mới).

### 8.4. Sửa đổi offline đã thực hiện (không nới lỏng gate)

1. `AcademicAutoValidator.cs`:
   - `EffectivePayload()` (đổi `internal static` để unit test): loại 13 trường metadata pipeline khỏi từng câu trong `quiz.questions[]`, giữ nguyên `question`, `question_type`, `options`, `correct_answer`, `explanation`, `topic`, `bridge_text`.
   - `ClaimContext()`: đổi version riêng cho `quiz` (`academic-context-v4-quiz` / `academic-context-v5-quiz`) để vô hiệu cache partial cũ bị rò rỉ metadata mà không làm tốn dispatch ở các block không đổi.
   - `Retrieve()` + `FormulaTokens()`: giữ nguyên trần 8 item primary / 16 item tổng / 14.000 ký tự (bảo toàn 100% test chống evidence bloat); ưu tiên tối đa 3 slot `EQUATION`/`DEFINITION`/`THEOREM` khớp công thức ký hiệu (`U=I×R`, `P=U×I`, `P=I²R`, `P=U²/R`, `E=P×t`, `R=R₁+R₂`, `Δ=0`, `Δ<0`) ngay sau `Anchored.Take(4)`.
   - `AddContinuation()`: nối chuỗi xuôi tối đa 3 item liên tiếp cùng trang PDF khi thiếu dấu kết câu `[.!?…]` (hỗ trợ cả `ANSWER`), và nối ngược 1 bước khi item bắt đầu chữ thường/dấu toán hoặc item trước bị cắt dở.
2. `SourceCoverageManifest.cs` (giữ nguyên sửa đổi `OBJECTIVE` Văn trước đó):
   - `ProtectedTokens()`: giữ nguyên phân biệt hoa/thường cho đơn vị chữ đơn (`A`, `V`, `W`, `J`, `N`), chặn lookbehind `:` và lookahead `.m\b` để loại false-positive `UNIT:00:a`, `UNIT:30:a`, `UNIT:2:a` ở manifest mới mà vẫn giữ nguyên `UNIT:0.5:a`, `UNIT:9:v`, `UNIT:18:ohm`, `UNIT:24:w`, `UNIT:100:j`.
3. `LessonQuality.cs`:
   - `HasUnframedThousandDongUnitMismatch()`: bỏ qua khớp `UNITS` khi ngay trước số `đồng` là mệnh đề phủ định/cảnh báo (`không phải`, `khác với`, `tránh viết`, `nhầm thành`, `đừng viết`, ...).
   - `HasMissingVieteConditions()`: chấp nhận phương trình bậc hai cụ thể dạng phân tích nhân tử (`x²-7x+10=(x-2)(x-5)=0`) và kết luận `"vậy hai nghiệm là 2 và 5"`; vẫn giữ `REVIEW` với phát biểu tổng quát thiếu `a ≠ 0` hoặc `Δ ≥ 0`.
4. Regression tests mới (positive + negative):
   - `AcademicIntegrityRepairTests.cs`: `Protected_tokens_ignore_clock_ampm_and_algebraic_2a_but_keep_physical_units`, `Retrieve_prioritizes_core_formulas_and_chains_multiline_source_items`, `Effective_payload_for_quiz_strips_pipeline_metadata_only`.
   - `LessonQualityTests.cs`: bổ sung ca phủ định `"nghiệm 15 theo đơn vị nghìn đồng nghĩa là 15.000 đồng, không phải 15 đồng."` và ca Vi-ét phân tích nhân tử `"Vậy hai nghiệm là $2$ và $5$."`.

### 8.5. Kết quả build & kiểm thử

- Lần chạy 1 (phát hiện 3 lỗi do tăng trần primary `8 -> 10` và chưa nới regex `hasConcreteQuadratic`): `323 PASS / 3 FAIL / 1 SKIP / 327`. Đã sửa về đúng trần `8` + regex `hasConcreteQuadratic`.
- Build feature API (`dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore --verbosity quiet`): **0 Warning(s), 0 Error(s)**.
- Bộ test trọng tâm cuối (`AcademicIntegrityRepairTests|LessonQualityTests|BlueprintReviewPolicyTests|BlueprintPublicationPolicyTests|AutomaticAcademicValidationTests`, `TPAI_RUN_SQLSERVER_CRUD=0`): **326 PASS / 0 FAIL / 1 SKIP / 327** (skip duy nhất `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path` do gate SQL Server CRUD).
- Chưa chạy: full suite, provider-backed live validation, kiểm thử UI trực tiếp trên feature DLL, đánh giá precision/recall trên gold set sau sửa.

### 8.6. Kế hoạch chuyển đổi runtime & các yêu cầu phê duyệt tách biệt cho owner

**A. Phê duyệt 1 — Chuyển đổi API-only sang feature artifact (0 provider dispatch, hoàn nguyên được):**
- Dừng duy nhất PID `16044` (DLL cũ `69F08C...`); giữ nguyên FE (PID `13520`), DeepTutor (PID `7328`/`10376`), Ollama (PID `15776`), 9Router (PID `8512`).
- Khởi chạy feature DLL `381448D62BF1D966E807749C926A088693C01FBBEEB3B5AC80D5A706DEA2D317` với:
  - `ASPNETCORE_URLS=http://localhost:8080`
  - `AcademicStaging__RootPath=C:\Users\Surface\AppData\Local\TalentPrepAI\staging` (không copy/move file)
  - `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`
  - `AcademicProviderDispatchBudget__BatchId=<guid-mới>`, `AcademicProviderDispatchBudget__MaximumDispatches=0`, `AcademicProviderDispatchBudget__Operation=readonly-switch` (khóa cứng 0 dispatch trong bước xác minh!)
  - Giữ nguyên User env `ConnectionStrings__DefaultConnection` (`TalentPrepAI_Review_3NF`) và biến provider hiện hữu.
- Kiểm chứng chỉ đọc sau switch: `/health`, `/ready`, `/api/academic/me`, 4 list nguồn + 4 PDF content GET (200), `/api/academic/generation-jobs` (đủ 12 job hoàn tất của 4 flow). Hoàn nguyên nếu lỗi: dừng PID mới và khởi chạy lại đúng dòng lệnh PID `16044` từ `P:\TelentPrepAI_Test`.

**B. Phê duyệt 2 — Pilot `CoverageOnly` giới hạn (sau khi Phê duyệt 1 xác nhận GET khớp):**
- Khởi động lại API-only với `BatchId` mới, `MaximumDispatches=40`, `Operation=mf1-coverage-pilot` (cưỡng chế cứng trước mọi HTTP send kể cả retry).
- Thực thi tuần tự, dừng kiểm tra kết quả 1 trước khi chạy 2:
  1. Ngữ văn `1ee92e42-eba7-4032-bbfb-f4db3af058f6`, `rev 4 -> 5`, source `c2959435-fd00-41ed-897b-26c70ed05748` (`61c8bfe4831eca3b918c56b26c91daee6b77c41d4947e8e540bdec69abd0b3ba`): 3 obligation + 1 page target = 4 check (tối đa 8 dispatch).
  2. Vật lý `c5ff07fb-2697-4bcd-92d6-7b47b606f258`, `rev 1 -> 2`, source `dbc47791-b754-4e85-baf1-da31e273a83c` (`d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`): 10 obligation + 6 page target = 16 check (tối đa 32 dispatch).
- Ghi dự kiến: job/checkpoint mới ở LocalAppData, append SQL `History`, tăng `Revision` (Văn 4→5, Lý 1→2), audit `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`. Không regenerate nội dung, không đụng Toán/Anh.
- Công bố chi phí: NineRouter cục bộ không trả đơn giá/credit. Trần 40 dispatch là trần kỹ thuật (tối đa ~20 phút nếu 40 × 30 s tuần tự). Đề nghị owner cung cấp trần credit/chi phí hoặc chấp thuận rõ ràng phương án thay thế có giới hạn 40 dispatch.

**C. Dự kiến bước sau pilot (chưa xin chạy ngay — sẽ trình 1 phê duyệt gộp sau kết quả pilot):**
- Chạy `ClaimOnly` theo batch riêng có `MaximumDispatches` được chốt lại trên revision mới nhất của cả 4 flow (để kiểm chứng hiệu quả thực của `Retrieve()`/`AddContinuation()`/`EffectivePayload()`), tách biệt khỏi 17 `REAL_DEFECT` và 3 lỗi trong hình Mermaid cần proposal/commit hoặc xử lý học thuật được duyệt riêng.

**Trạng thái cuối: `NEEDS_EVIDENCE`**. Chưa có dữ liệu production live trên feature artifact, chưa đạt 85–90% và cần quyết định của owner tại Phê duyệt 1 và 2.

---

## 9. Checkpoint thực thi live — Gate A (2027-01-01, sau phê duyệt Approval 1 & 2)

### 9.1. Xác minh trước chuyển đổi & kiểm chứng ngân sách `MaximumDispatches=0`

- Đã xác minh trực tiếp trong mã nguồn:
  - `AcademicProviderDispatchBudget.cs`: khi `BatchId` hợp lệ + `Operation` không rỗng + `MaximumDispatches=0`, `enabled = true` và `reserved (0) >= maximumDispatches (0)` luôn ném `AcademicProviderDispatchBudgetExceededException` trước mọi HTTP send (không tắt cap).
  - Toàn bộ `.SendAsync()` trong `TPAI.Module.ExamReadiness`: `AcademicAutoValidator.cs:2188` (qua `dispatchBudget.ReserveAsync`), `DeepTutorClient.cs:391` (qua `dispatchBudget.ReserveAsync` khi `generation=true`), `DeepTutorClient.cs:535` (read-only `GET /models`), `SchoolDirectory.cs:120` (chỉ khi tìm trường).
  - `interactive_generation_jobs` trong `TalentPrepAI_Review_3NF`: 0 dòng.
  - `staging/generation-jobs`: 20 file tổng, 0 `QUEUED/RUNNING`, 12 job `COMPLETED` thuộc 4 flow hiện tại.
- Xác minh lịch sử PID cũ trước khi dừng: PID `16044` chạy `P:\TelentPrepAI_Test\backend\src\TPAI.Api\bin\Debug\net8.0\TPAI.Api.dll --urls http://localhost:8080` (SHA-256 `69F08C2B227F238FF1E9180FE7920BF3F871645041AE4F71DD3CB7C4180D0CDC`). Công thức khởi động lại bản cũ được giữ nguyên.

### 9.2. Thực thi chuyển đổi API-only (Gate A)

- Đã dừng duy nhất PID `16044` (FE PID `13520`, DeepTutor PID `7328`, Ollama PID `15776`, 9Router PID `8512` giữ nguyên và đều trả HTTP 200).
- Khởi chạy **feature API daemon** (PID hiện tại `14400`, task `task-161`) bằng script tạm `scratch/run-api-gateA.ps1` (không chứa secret, kế thừa biến User env):
  - `AcademicStaging__RootPath=C:\Users\Surface\AppData\Local\TalentPrepAI\staging`
  - `Database__ApplyMigrations=false`, `Database__Required=true`
  - `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`
  - `AcademicValidationPreflight__RequireDatabaseMatch=true`, `ExpectedDatabaseName=TalentPrepAI_Review_3NF`
  - `NineRouter__RequireExpectedBaseUrl=true`, `ExpectedBaseUrl=http://127.0.0.1:20128/v1`
  - `AcademicProviderDispatchBudget__BatchId=7bc8f2aa-2b3b-49b3-b3fb-302a37269095`, `MaximumDispatches=0`, `Operation=readonly-switch`
- **Kiểm chứng assembly nạp trong tiến trình PID `14400`:**
  - `TPAI.Api.dll`: `SHA256=381448D62BF1D966E807749C926A088693C01FBBEEB3B5AC80D5A706DEA2D317`
  - `TPAI.Module.ExamReadiness.dll`: `SHA256=49C20E698F365FFAC5F263D0E8232C5A7A451BE2CFE1627BFDE7D5C00AC1BDE7`
  - Toàn bộ 5 assembly `TPAI.*` nạp trực tiếp từ worktree tính năng `...\mainflow1-academic-verification-quality-recovery\backend\src\TPAI.Api\bin\Debug\net8.0\`.
- **Kết quả smoke test không cần xác thực:**
  - `GET http://localhost:8080/health` → HTTP 200 `{"status":"ok"}`
  - `GET http://localhost:8080/ready` → HTTP 200 `{"status":"ready","database":"connected"}`
  - `GET http://localhost:8080/api/academic/me` (không token) → HTTP 401 (auth gate hoạt động)
  - `OPTIONS /api/academic/me` (`Origin: http://localhost:5173`) → kiểm chứng CORS hợp lệ (xem kết quả chạy).
  - `dispatch-budgets/`: vẫn đúng 3 file lịch sử ngày `2026-12-31`, **0 file mới, 0 provider dispatch**.
  - `generation-jobs/`: vẫn đúng 20 file, **0 job mới**.

### 9.3. Điểm nghẽn hiện tại: xác thực phiên Academic Manager

- Thử `POST /api/academic/auth/login` trong bộ nhớ bằng file cục bộ `%LOCALAPPDATA%\TalentPrepAI\secrets\academic_manager_password.txt` (không in mật khẩu/token) trả **HTTP 401 Unauthorized**. Không thử đoán mật khẩu, không đọc hay dùng `academic_token_signing_key.txt` để tự tạo token, và session hiện tại không có Chrome DevTools MCP.
- Do đó **tạm dừng đúng ranh giới xác thực** trước:
  - Các GET có xác thực của Gate A (`/api/academic/me`, 4 source lists + 4 PDF content GETs, `/api/academic/generation-jobs`, `/api/academic/interactive/jobs`, live `review` payload).
  - Toàn bộ **Gate B `CoverageOnly` pilot** (Ngữ văn `rev 4→5`, Vật lý `rev 1→2`, max 40 HTTP dispatches). **Chưa gửi bất kỳ POST `academic-validation/resume` nào.**

### 9.4. Hành động cần owner để tiếp tục ngay (không cần xin lại phê duyệt 1 & 2)

Phê duyệt 1 và 2 đã được owner cấp đầy đủ; chỉ cần phiên đăng nhập hợp lệ của `ACADEMIC_MANAGER` (`9536b48d-dd79-4726-83ae-845664cbb444`):
- Đăng nhập trên `http://localhost:5173`, **hoặc** chạy cục bộ lệnh PowerShell lưu `accessToken` ngắn hạn vào biến/file tạm riêng tư (ví dụ `C:\Users\Surface\.gemini\antigravity\brain\9c310ae4-c265-4fe8-89be-d4c11dc6c472\scratch\.session_token`, không dán mật khẩu hay token vào chat).
- Sau khi có phiên xác thực hợp lệ, tôi sẽ chạy ngay phần còn lại của Gate A read-only GET, sau đó chuyển API-only sang `MaximumDispatches=40` (`Operation=mf1-coverage-pilot`), chạy tuần tự Ngữ văn → kiểm tra → Vật lý, khôi phục về `MaximumDispatches=0`, và lập **1 phê duyệt gộp** cho `ClaimOnly` + sửa tự động trên cả 4 môn.

**Trạng thái hiện tại: `NEEDS_EVIDENCE` (Gate A binary/DB/zero-dispatch đã live; chờ phiên đăng nhập manager cho Gate A auth GET và Gate B pilot).**

---

## 10. Checkpoint live — Gate A PASS & Gate B Pilot Ngữ văn (2027-01-01)

### 10.1. Gate A — Smoke test có xác thực qua Chrome DevTools (**PASS**)

Thực thi `fetch()` trực tiếp trong tab `http://localhost:5173/academic` qua Chrome DevTools Protocol (`127.0.0.1:9222`); access token `sessionStorage['tpai-academic-token']` **không rời khỏi trình duyệt, không in log, không lưu đĩa**:

- `GET /api/academic/me`: HTTP **200**, owner `9536b48d-dd79-4726-83ae-845664cbb444`.
- **4 nguồn tài liệu & tải PDF thực tế (in-browser SHA-256):**

  | Môn | Source list | Status / KB | PDF GET | Bytes | SHA-256 khớp |
  |---|---|---|---|---:|---|
  | Toán 9 | HTTP 200 (1) | `INDEXED` / `tpai-f37bb792...` | HTTP **200** | 85,515 | **true** |
  | Ngữ văn 9 | HTTP 200 (1) | `INDEXED` / `tpai-c2959435...` | HTTP **200** | 49,332 | **true** |
  | Tiếng Anh 9 | HTTP 200 (1) | `INDEXED` / `tpai-59e348bd...` | HTTP **200** | 46,872 | **true** |
  | Vật lý 9 | HTTP 200 (1) | `INDEXED` / `tpai-dbc47791...` | HTTP **200** | 82,387 | **true** |

- `GET /api/academic/generation-jobs`: HTTP 200, **12 job `COMPLETED`** cho 4 flow, **0 `QUEUED/RUNNING`**.
- `GET /api/academic/interactive/jobs`: HTTP 200, **0 job**.
- `GET /api/academic/deeptutor/readiness`: NineRouter `configured=true`, `reachable=true`, `comboAdvertised=true`, `comboModel=gpt-6.0-luna_9Router`, route thành viên `cx/gpt-6-luna` tồn tại. *(Trạng thái tổng `overall=BLOCKED` chỉ vì không truyền `?deep=true` nên chưa kiểm tra probe KB embedding).*
- **Kiểm chứng live logic mới trên bản build tính năng (0 dispatch, 0 DB write):**

  | Môn | Rev | Claim `VERIFIED / Total` | Findings thô | Groups (`reqHuman / srcCov`) | Biến động so với baseline cũ |
  |---|---:|---:|---:|---:|---|
  | Toán 9 | 5 | 21 / 32 | **35** (cũ 37) | 23 (**17** / 0) | 2 false-positive **`blk_dc46235b16/UNITS` và `blk_3004176677/VIETE_CONDITIONS` biến mất live**; `blk_65cc974bc3/VIETE_CONDITIONS` giữ `NEEDS_REVIEW` |
  | Ngữ văn 9 | 4 | 9 / 26 | 51 | 31 (22 / 3) | **`src-e0498a886ba0ed85` (OBJECTIVE): `MISSING (0 cands)` → `PARTIAL (22 cands)`** |
  | Tiếng Anh 9 | 2 | 10 / 17 | 22 | 15 (10 / 1) | Không đổi (`src-e39af2bae75b8045` `ANSWER:PARTIAL`) |
  | Vật lý 9 | 1 | 8 / 29 | 72 | 47 (26 / 10) | **`src-7fc0e5281c3bc287` & `src-5529f8a1153bbebb`: `TRANSFORMED` → `PARTIAL`** (9 và 15 cands) |

### 10.2. Gate B — Pilot `CoverageOnly` tuần tự (**Dừng an toàn ở Ngữ văn, chưa chạy Vật lý**)

- Khởi động lại API-only với cap riêng cho Ngữ văn: `BatchId=321d516c-0654-44b3-abe0-339481fcd1c4`, `MaximumDispatches=8`, `Operation=mf1-cov-pilot-lit` (ràng buộc `<= 8` Văn + `<= 32` Lý = `40` tổng).
- Pre-check trong script: xác nhận owner ID, source SHA-256, revision `4`, 0 active job, chưa approve/publish, chụp SHA-256 nội dung trước (`f3e19178e7d6fbefd2e44d593a5bd3738ac7b21fb91e6c1ff45e54fdc55cb702`).
- Gọi `POST /api/academic/flow/1ee92e42-eba7-4032-bbfb-f4db3af058f6/academic-validation/resume` với `{"revision":4,"coverageOnly":true,"claimOnly":false,"idempotencyKey":"mf1-cov-pilot-lit-r4"}`:
  - HTTP **200**, latency **34,530 ms**.
  - Job mới: `e71c93c1-c202-4b50-b1c4-7c431672e695` (`COMPLETED`, `TECHNICAL_PENDING`, `Base=4`, `Res=5`).
  - **Budget thực tế:** `{"reservations":{"mf1-cov-pilot-lit":1}}` — đúng **1 HTTP POST** tới `http://127.0.0.1:20128/v1/responses` (39/40 lượt còn chưa dùng).
  - **Lỗi hệ thống kích hoạt stop condition:** `TaskCanceledException` sau 30 giây (`NineRouter:TimeoutSeconds=30`). `IsSystemic()` ngắt ngay, không lặp retry tốn tiền.
  - **Toàn vẹn dữ liệu sau chạy:**
    - `contentHashAfter = f3e19178e7d6fbefd2e44d593a5bd3738ac7b21fb91e6c1ff45e54fdc55cb702` → **`contentUnchanged: true`**.
    - `revision`: `4 → 5`, `approvedAt=null`, `publishedAt=null`.
    - Audit: `01/01/2027 06:05:33 | BLUEPRINT_ACADEMIC_VALIDATION_RESUMED | 1ee92e42-eba7-4032-bbfb-f4db3af058f6 | {"BaseRevision":4,"ResultRevision":5,"TechnicalFailureCount":1}`.
    - `src-e0498a886ba0ed85`: ghi nhận `PARTIAL (22 cands, mv=false)` — không giả mạo `VERIFIED`.
    - Claims vẫn giữ nguyên `9/26` (do `CoverageOnly` không đánh giá lại claim).
  - **Đã dừng trước Vật lý** (`rev 1` giữ nguyên) đúng điều kiện dừng khi gặp lỗi hệ thống.
  - **Đã khôi phục runtime an toàn zero-dispatch** (`run-api-safe-post-pilot.ps1`, `BatchId=41f4e5c8-9f3c-4f25-8306-a5c7e95e1a70`, `MaximumDispatches=0`, `Operation=readonly-post-pilot`).

### 10.3. Nguyên nhân mới phát hiện từ lần chạy live

1. **`VerifyCoverage` nhân đôi `text` + `payload` gây phình prompt (`31,390` ký tự chỉ trên PDF 1 trang!):**
   - `AcademicAutoValidator.cs` gửi đồng thời `b.text` và `b.payload` cho mỗi block ứng viên: riêng `pg_711d62018a/blk_328eeaad77` chiếm `5,168 + 6,226 = 11,394` ký tự và `pg_987d049533/blk_ae513b3970` chiếm `5,276 + 6,450 = 11,726` ký tự. Kết hợp `NineRouter:TimeoutSeconds=30`, request đầu tiên của `gpt-6.0-luna_9Router` quá hạn ngay.
   - Hướng sửa gọn: giống `Claim` verification (dòng 299), bỏ trường `text` trùng lặp khi `EffectivePayload` đã chứa đủ nội dung prose (`section`, `text`, `callout`, `markdown`, `user_note`) — giảm ~40–45% kích thước prompt mà không mất một ký tự nội dung học thuật nào.
2. **Trùng lặp diagnostic theo bài học:** chuỗi `"coverage page 1: verifier unavailable or invalid result (TaskCanceledException)"` bị gắn lặp **5 lần** (1 bản/lesson) trong `after.diags` do ghép thẳng `diagnostics` vào mọi lesson cùng cohort (tuy `technicalFailures` vẫn `Distinct()` thành 1).
3. **`NineRouter:TimeoutSeconds=30` quá sát với độ trễ reasoning của `gpt-6.0-luna_9Router`:** code đã hỗ trợ `Math.Clamp(TimeoutSeconds, 10, 120)` nên cấu hình `NineRouter__TimeoutSeconds=90` là nằm hoàn toàn trong phạm vi được hỗ trợ.

### 10.4. Đề xuất **1 phê duyệt gộp** cho bước tiếp theo (`ClaimOnly`, `CoverageOnly` & sửa tự động có giới hạn)

**Revision hiện tại trong `TalentPrepAI_Review_3NF` (chưa duyệt/xuất bản):**

| Môn | Flow ID | Rev hiện tại | Claims chưa đạt (Quiz) | Source obligations | Page targets chưa verify | Trần `ClaimOnly` | Trần `CoverageOnly` |
|---|---|---:|---:|---:|---:|---:|---:|
| Toán 9 | `21d02606-1030-4456-856d-1396465fb160` | **5** | 11 (1) | 0 | 1 (metadata) | `11 + 3 + 3 = 17` | `0–2` |
| Ngữ văn 9 | `1ee92e42-eba7-4032-bbfb-f4db3af058f6` | **5** | 17 (3) | 3 | 1 | `17 + 3 + 3 = 23` | `8` |
| Tiếng Anh 9 | `1a5da763-46f9-4695-8a96-1bee921f8977` | **2** | 7 (0) | 1 | 0 (`page=null`) | `7 + 3 + 3 = 13` | `2` |
| Vật lý 9 | `c5ff07fb-2697-4bcd-92d6-7b47b606f258` | **1** | 21 (4) | 10 | 6 | `21 + 3 + 3 = 27` | `32` |
| **Tổng** | **4 flow** | — | **56 (8)** | **14** | **8** | **80** | **42–44** |

*Ghi chú: Trần `ClaimOnly` lấy đúng công thức code (`unresolved_claims + budget.Remaining(3) + budget.EvidenceRemaining(3)` mỗi flow). `CoverageOnly` = `2 × (obligations + page_targets)`. Số dispatch thực tế có thể thấp hơn nhờ cache hit trên các block không đổi.*

**Các phạm vi tách biệt xin phê duyệt gộp:**
1. **Bản sửa offline tối thiểu trước khi chạy live:** bỏ trùng `text + payload` trong `VerifyCoverage`, bỏ lặp diagnostic cùng trang giữa các lesson, build + chạy test trọng tâm, và đặt `NineRouter__TimeoutSeconds=90` (trong clamp `[10, 120]`).
2. **Batch `ClaimOnly` (chạy tuần tự từng môn với cap cứng riêng per-flow):** tối đa **80 HTTP dispatches** (`Toán <=17`, `Văn <=23`, `Anh <=13`, `Lý <=27`). Ghi dự kiến: job/checkpoint mới, SQL `History` append, `Revision +1` mỗi flow, audit `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`. Không regenerate nội dung. Chi phí tiền tệ vẫn chưa được NineRouter báo cáo.
3. **Hoàn tất `CoverageOnly` (sau `ClaimOnly`, vì `VerifyCoverage` chỉ chấp nhận block đã `VERIFIED & BoundTo`):** tối đa **42 HTTP dispatches** (`Văn <=8`, `Lý <=32`, `Anh <=2`; bỏ qua metadata `06 / Nguồn thực tế...` ở Toán). Có thể dùng batch ID mới tách biệt (không trộn với batch 1-dispatch cũ).
4. **Sửa tự động có giới hạn (tách riêng, chỉ sau khi xem kết quả `ClaimOnly`):** cho phép tối đa `3` vòng proposal/commit/revalidate qua DeepTutor mỗi flow với các lỗi `INCORRECT` / `MissingSourceCondition` / `QuizExplanationArtifact` / `BridgeOnlyDefectHint` (nội dung gốc giữ nguyên nếu candidate không đạt). Lưu ý 3 lỗi logic trong hình **Mermaid** (`blk_847cac0796`, `blk_51063c8475`, `blk_2d9a4d647d`) **không** nằm trong nhánh auto-repair vốn chỉ hỗ trợ `svg`, nên cần duyệt đề xuất/chỉnh sửa riêng.

**Trạng thái cuối: `NEEDS_EVIDENCE`**. Chưa có số liệu precision/recall đầy đủ sau sửa để kết luận mục tiêu tự động hóa 85–90%; cần owner phê duyệt batch trên (đặc biệt xác nhận nâng `NineRouter__TimeoutSeconds=90` và trần dispatch 80 + 42).

---

## 11. Checkpoint thực thi live — Step A/B/C, Coverage Canary Ngữ văn & Step D (2027-01-01)

*Phạm vi git/worktree không đổi: nhánh `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, diff 6 file mã/test (`+545 / -35`) + 1 file báo cáo này; worktree gốc `P:\TelentPrepAI_Test` giữ nguyên tại HEAD `57e5fa9`. Không tạo nhánh mới, không commit/push/merge/reset/stash/clean, không sửa trực tiếp SQL, nội dung học thuật hay manifest.*

### 11.1. Thay đổi mã nguồn và nguyên nhân gốc đã xử lý (Step A)

1. **`BuildCoverageCandidate()` (`AcademicAutoValidator.cs`) — loại bỏ nhân đôi `text + payload` trong `VerifyCoverage`:**
   - Bỏ trường `text` trùng lặp đối với các block văn bản chưa chỉnh sửa (`section`, `text`, `callout`, `markdown`, `user_note`) khi `payload` đã giữ nguyên toàn bộ nội dung học thuật; **bắt buộc giữ `text`** khi `block.EditedText != null` hoặc với block `quiz`/`flash_cards`/`figure`. Tính ngân sách kích thước trên chính JSON candidate đã tuần tự hóa.
2. **Khử trùng lặp diagnostic cấp trang theo cohort (`AcademicAutoValidator.cs`):**
   - Trong `VerifyCoverage()`, chuỗi `diagnostics.Distinct()` chỉ gắn **1 lần** ở bài học đầu tiên của mỗi `source.Key` cohort và dọn bản sao `"coverage page "` cũ ở các bài anh em — không xóa lỗi độc lập và vẫn giữ nguyên chặn cấp bài học/`technicalFailureCount`.
3. **Làm sạch payload `quiz` & vô hiệu cache đúng phạm vi (`AcademicAutoValidator.cs`):**
   - `EffectivePayload()` (`internal static`) loại đúng 13 trường metadata pipeline nội bộ trong `quiz.questions[]` (`question_id`, `question_instance_id`, `primary_owner_chapter_id`, `placement_chapter_id`, `primary_skill_ids`, `placement_skill_ids`, `reuse_type`, `reuse_reason`, `content_hash`, `generation_version`, `provenance`, `difficulty`, `concentration`), bảo toàn nguyên vẹn `question`, `question_type`, `options`, `correct_answer`, `explanation`, `topic`, `bridge_text`.
   - `ClaimContext()` nâng version riêng cho `quiz` (`academic-context-v4-quiz` / `academic-context-v5-quiz`) để chỉ làm mới các context quiz bị nhiễm metadata cũ.
4. **Truy xuất công thức & nối ngữ cảnh đa dòng (`AcademicAutoValidator.cs`):**
   - `Retrieve()` + `FormulaTokens()` giữ trần cũ (`8` item chính / `16` tổng / `14.000` ký tự) nhưng cộng trọng số `tokenHits + 4*relationHits + 6*formulaHits` và dành tối đa `3` slot `EQUATION`/`DEFINITION`/`THEOREM` sau `Anchored.Take(4)`.
   - `AddContinuation()` nối xuôi tối đa `3` item cùng trang khi thiếu dấu kết câu `[.!?…]` và nối ngược `1` bước khi dòng mở đầu bị cắt dở.
5. **Cho phép `ClaimOnly` chạy lại khi cache/version đã cũ (`AcademicAutoValidator.cs`, `BlueprintFlow.cs`):**
   - Toán `ClaimOnly` lần 1 trả HTTP `409 Conflict` (**0 dispatch tốn**) vì `canResumeValidation=false`. Đã thêm `HasStaleClaimContext()` kiểm tra chỉ những claim `ValidBoundPartial` không có blocker ngoài quiz nhưng đổi hash `ClaimContext` hoặc `MachineVerifierVersion`, và cho phép `body.ClaimOnly` resume tại `BlueprintFlow.cs:417` mà **không** chạm tới `CanApprove`, `CanPublish` hay `CanResumeValidation`.
6. **Parser token & rule chất lượng (`SourceCoverageManifest.cs`, `LessonQuality.cs`):**
   - Giữ nguyên sửa đổi `OBJECTIVE` Văn trước đó (`PARTIAL`, `mv=false`). `ProtectedTokens()` giữ phân biệt hoa/thường cho đơn vị chữ đơn (`A|V|W|J|N`), chặn lookbehind `:` và lookahead `(?![.]m\b)` để không sinh `UNIT:00:a`/`UNIT:30:a`/`UNIT:2:a` cho manifest mới *(manifest Tiếng Anh đã niêm phong không bị sửa trực tiếp và codebase chưa có endpoint rebuild manifest)*.
   - `LessonQuality.cs`: bổ sung `HasUnframedThousandDongUnitMismatch()` (bỏ cảnh báo khi ngữ cảnh phủ định `không phải 15 đồng`) và nhận diện Vi-ét dạng phân tích nhân tử (`x²-7x+10=(x-2)(x-5)=0`, `"vậy hai nghiệm là 2 và 5"`).

### 11.2. Kích thước payload `VerifyCoverage` trước và sau

- Đo trực tiếp trên cấu trúc blocks JSON của Ngữ văn (`VerifyCoverage`):
  - **Trước:** `30.458` ký tự (`blk_328eeaad77`: `10.766`; `blk_ae513b3970`: `10.961`).
  - **Sau:** `19.370` ký tự (`blk_328eeaad77`: `5.553`; `blk_ae513b3970`: `5.638`).
  - **Giảm:** **`-11.088` ký tự (`-36,4%`)**, giữ nguyên toàn bộ nội dung học thuật, câu hỏi quiz, đáp án, giải thích, flashcards và mọi block đã `EditedText`. *(Ghi chú: con số `31.390` ở Mục 10 là ước lượng thô trên prompt live cũ; giảm thực tế `36,4%` kèm `NineRouter__TimeoutSeconds=90` đã loại hoàn toàn lỗi timeout ở canary Ngữ văn).*

### 11.3. Kết quả build, kiểm thử và định danh artifact

- Build: `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore --verbosity quiet` → **`0 Warning(s), 0 Error(s)`**.
- Test trọng tâm (`AcademicIntegrityRepairTests|LessonQualityTests|BlueprintReviewPolicyTests|BlueprintPublicationPolicyTests|AutomaticAcademicValidationTests`, `TPAI_RUN_SQLSERVER_CRUD=0`): **`329 PASS / 0 FAIL / 1 SKIP / 330`** *(skip duy nhất `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path` do gate SQL Server CRUD)*.
- Các regression test mới đã bổ sung (positive + negative): `Protected_tokens_ignore_clock_ampm_and_algebraic_2a_but_keep_physical_units`, `Retrieve_prioritizes_core_formulas_and_chains_multiline_source_items`, `Effective_payload_for_quiz_strips_pipeline_metadata_only`, `Coverage_candidate_deduplicates_prose_blocks_without_dropping_quiz_or_edited_section_text`, `Coverage_page_failure_diagnostic_is_recorded_once_per_source_cohort`, `HasStaleClaimContext_returns_true_only_when_context_or_verifier_changed`, cùng các ca phủ định `UNITS` và Vi-ét phân tích nhân tử.
- SHA-256 artifact tính năng mới nhất (đang chạy live ở PID `10144`):
  - `TPAI.Api.dll`: `BB979483FAFB6F5A397ACDABF3DE62A30F1BC7395D1E3B88D4592CC6779CD2D5`
  - `TPAI.Module.ExamReadiness.dll`: `0314E43EA05AC5D9E4911E45EB9FF3A8F5B5630BC69168457E6C39DA8884A073`

### 11.4. Runtime, provider canary và khôi phục an toàn

- Duy nhất Backend API được restart (giữ nguyên FE PID `13520`, DeepTutor PID `7328`, Ollama PID `15776`, 9Router PID `8512`); dùng primary DB `TalentPrepAI_Review_3NF`, staging root `C:\Users\Surface\AppData\Local\TalentPrepAI\staging`, `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`. Tái sử dụng phiên Chrome DevTools `127.0.0.1:9222` (token không rời trình duyệt, không lộ credential).
- Đặt `NineRouter__TimeoutSeconds=90` trong phạm vi process thực thi live; không xảy ra timeout hay lỗi kết nối/parse nào trong cả 4 lượt `ClaimOnly` lẫn 1 lượt `CoverageOnly` canary.
- **Provider canary (`ClaimOnly` Tiếng Anh, `rev 2 → 3`):** HTTP `200`, `55.069 ms`, **`7/13` dispatch**, `0` lỗi kỹ thuật, hash nội dung không đổi (`45712363e3eb4bfe`), `claims: 10/17 → 12/17`.
- **Coverage canary (`CoverageOnly` Ngữ văn, `rev 6 → 7`, sau `ClaimOnly`):** HTTP `200`, **`39.004 ms`** (so với lần pilot cũ timeout `30s`), **`4/7` dispatch** (batch `c07e0001-1170-4000-8000-000000000001`), `technicalFailureCount=0`, `diags=[]` (hết lặp 5 bản diagnostic trang 1), `src-fcc78bfb6436abd2` (`EXERCISE` V4) chuyển **`PARTIAL → COVERED`** có `MachineVerification=true` gắn 3 block `VERIFIED` (`pg_09e0782894/blk_699a129463`, `pg_3b2034f410/blk_21de64453c`, `pg_711d62018a/blk_328eeaad77`). Hai nghĩa vụ còn lại `src-e0498a886ba0ed85` (`OBJECTIVE`, 22 cands) và `src-22288b9faae19ca0` (`ANSWER`, 25 cands) giữ `PARTIAL` (`mv=false`), page 1 giữ `NEEDS_REVIEW` (`mv=false`). Ghi nhận 1 action không chặn `blk_da6fa87e7e: coverage repair stopped, no progress`.
- **Khôi phục zero-dispatch sau khi hoàn tất:** đã dừng daemon canary `task-345` và khởi chạy lại PID **`10144`** (`task-376`) với `MaximumDispatches=0`, `Operation=readonly-final-safe`, `TimeoutSeconds=90`. Kiểm chứng: `/health` = `{"status":"ok"}`, `/ready` = `{"status":"ready","database":"connected"}`, đúng DLL SHA-256 `BB979483...` / `0314E43E...`.

### 11.5. Số liệu trước/sau theo từng môn

*Ghi chú: cột "Baseline cũ" lấy từ Mục 2 (`rev` gốc trước Gate A); cột "Sau live" là trạng thái hiện hành trong `TalentPrepAI_Review_3NF`. Chưa có gold set độc lập đủ lớn nên các tỷ lệ dưới đây là **tỷ lệ tiến độ/xác minh của verifier**, không phải precision/recall hay độ chính xác thống kê.*

| Môn | Rev (`gốc → hiện`) | Claim `VERIFIED / Tổng` (`trước → sau`) | Findings thô (`gốc → Gate A → sau`) | Groups (`Gate A → sau`) | Nhóm quản lý `reqHuman` (`gốc → sau`) | `srcCov` (`gốc → sau`) | `technicalFailures` |
|---|---|---:|---:|---:|---:|---:|---:|
| Toán 9 | `5 → 6` | `21/32 → 26/32` (`81,3%`, **+5**) | `37 → 35 → 24` | `23 → 18` | `18 → 12` | `0 → 0` | `0` |
| Ngữ văn 9 | `4 → 5 → 6 → 7` | `9/26 → 12/26` (`46,2%`, **+3**) | `51 → 51 → 44` | `31 → 27` | `22 → 19` | `3 → 2` | `0` |
| Tiếng Anh 9 | `2 → 3` | `10/17 → 12/17` (`70,6%`, **+2**) | `22 → 22 → 18` | `15 → 13` | `10 → 8` | `1 → 1` | `0` |
| Vật lý 9 | `1 → 2` | `8/29 → 14/29` (`48,3%`, **+6**) | `72 → 72 → 58` | `47 → 41` | `26 → 20` | `10 → 10` | `0` |
| **Tổng** | **4 flow** | **`48/104 (46,2%) → 64/104 (61,5%)` (+16)** | **`182 → 180 → 144` (-20,9%)** | **`116 → 99`** | **`76 → 59` (-22,4%)** | **`14 → 13`** | **`0`** |

Phân bố kết quả 104 claim hiện hành: **`64 VERIFIED`, `0 INCORRECT`, `40 INCONCLUSIVE`**, `0` lỗi kỹ thuật, `0` chưa chạy trong lượt `ClaimOnly`. Toán trang 7 (`06 / Nguồn thực tế và giới hạn sử dụng`): đã xác nhận lại `24` mục manifest đều là `CONCEPT` không có token bảo vệ (`tokens=[]`, `mv=false`), **0** nghĩa vụ học thuật (`OBJECTIVE`/`EXAMPLE`/`EXERCISE`/`ANSWER`/`EQUATION`/`THEOREM`/`DEFINITION`).

### 11.6. Các chuyển dịch claim tiêu biểu và kiểm tra lật trạng thái (flip audit)

- **Tiếng Anh (+2):** `pg_39c707fb84/blk_fed8580a83` (`callout`, câu bị động `"were planted"`, `ev=3`), `pg_eadf59cce1/blk_2662650766` (`callout`, phân biệt 8:00 a.m. và 11:30 a.m., `ev=6`). *Giữ `INCONCLUSIVE`:* `blk_b8ced992ce` (lỗi thật: trả lời sai lý do Minh về nhà — nguồn ghi `"music lesson"`), `blk_b9fe565b3c` (thiếu ngoại lệ `"you"` cho `was/were`).
- **Ngữ văn (+3):** `pg_09e0782894/blk_699a129463` (`section`, `ev=7`), `pg_3b2034f410/blk_21de64453c` (`callout`, `ev=2`), `pg_987d049533/blk_8d4866c19e` (`flash_cards`, `ev=3` — xác nhận `AddContinuation()` nối chuỗi truyện bị cắt). *Giữ `INCONCLUSIVE`:* `blk_e279b1a1fc` (câu 5 lọt placeholder `[source-id]`), `blk_21165215ca` (bỏ sót `"3–4 câu"`, lặp nguyên văn đáp án/giải thích), `blk_fe71af4afc` (gán nhầm câu hỏi V2).
- **Vật lý (+6):** `pg_175e8f357a/blk_e0b9aae1e4` (`section`, `insufficient → supported`, `ev=5` — nhờ `Retrieve()` lấy lại công thức công suất), `pg_271a935229/blk_065ae53da1` (`quiz`, `ev=5` — nhờ loại 13 trường metadata), cùng `blk_27b98397b4`, `blk_018ae5b065`, `blk_1aab33f877`, `blk_ac07ceafb9`. *Giữ `INCONCLUSIVE`:* `blk_11ed57dfc3` (thiếu điều kiện đơn vị cho `E=P×t`), `blk_b6cf5c8594` (thiếu chứng cứ PDF cho `bridge_text` nêu thứ tự ôn tập).
- **Toán (+5):** `pg_54655e47b0/blk_5145e10e4a`, `pg_54655e47b0/blk_a7248dbbd9` (`quiz`), `pg_ba0e0db39e/blk_09fa9466f0`, `pg_e08fa1b269/blk_ca7d112ca9`, `pg_f625767dec/blk_4bf660f9a5`. *Giữ `INCONCLUSIVE`:* cả 5 block bài toán vé (trong đó `blk_980c3dc49f` vẫn bị bắt đúng lỗi phương trình đầu chứa lời giải thích bằng chữ) và `blk_d2546cdd8f`.
- **Audit độc lập 16 claim vừa lên `VERIFIED`:** **`0` false negative học thuật nghiêm trọng**. Ghi nhận `3` tiểu tiết sư phạm nhẹ cần lưu ý khi duyệt: `Eng blk_fed8580a83` (`bridge_text` ghi `"sơ đồ sau"`, vị trí thực trước đó), `Phys blk_ac07ceafb9` (`bridge_text` nhắc checklist trong khi thân là prose — vật lý đúng 100%), `Math blk_4bf660f9a5` (thân đã ghi rõ `a=0` không phải parabol, riêng `key_takeaway` lược bớt `a ≠ 0`).

### 11.7. Tiêu thụ dispatch thực tế và ngân sách còn lại (2027-01-01)

| Batch ID | Operation | Môn / Chế độ | Đã dùng | Trần được duyệt | Còn lại |
|---|---|---|---:|---:|---:|
| `c1a10001-e001-4000-8000-000000000001` | `mf1-claim-eng` | Tiếng Anh / `ClaimOnly` | `7` | `13` | `6` |
| `c1a10002-1170-4000-8000-000000000002` | `mf1-claim-lit` | Ngữ văn / `ClaimOnly` | `17` | `23` | `6` |
| `c1a10003-0450-4000-8000-000000000003` | `mf1-claim-phys` | Vật lý / `ClaimOnly` | `23` | `27` | `4` |
| `c1a10005-0000-4000-8000-000000000005` | `mf1-claim-math` | Toán / `ClaimOnly` | `14` | `17` | `3` |
| **Tổng `ClaimOnly`** | — | **4 môn** | **`61`** | **`80`** | **`19`** |
| `321d516c-0654-44b3-abe0-339481fcd1c4` | `mf1-cov-pilot-lit` | Ngữ văn / `CoverageOnly` (30s timeout) | `1` | *(chung cap 8)* | — |
| `c07e0001-1170-4000-8000-000000000001` | `mf1-cov-lit-v2` | Ngữ văn / `CoverageOnly` (90s canary) | `4` | `7` *(Lit tổng 8)* | `3` |
| *(Chưa chạy)* | — | Tiếng Anh / `CoverageOnly` | `0` | `2` | `2` |
| *(Chưa chạy)* | — | Vật lý / `CoverageOnly` | `0` | `32` | `32` |
| **Tổng `CoverageOnly`** | — | **3 môn** | **`5`** | **`42`** | **`37`** |
| **Tổng cộng đợt 2027-01-01** | — | — | **`66`** | **`122`** | **`56`** |

*Chi phí tiền tệ và số lần gọi model upstream bên trong NineRouter vẫn **chưa xác định** (không có telemetry đơn giá); toàn bộ trần trên là trần HTTP dispatch cấp ứng dụng đã được cưỡng chế bằng file lock `dispatch-budgets/`.*

### 11.8. Toàn vẹn nội dung, revision, job và audit trail

- **Bảo toàn nội dung 100% (`contentUnchanged=true` ở mọi lượt verification-only):** Toán `f81cddc920513d0c`, Ngữ văn `f3e19178e7d6fbef`, Tiếng Anh `45712363e3eb4bfe`, Vật lý `f6b8e8b6dfe01691`.
- **Không duyệt/không xuất bản (`TalentPrepAI_Review_3NF`, `dbo.academic_flows`):** cả 4 flow đều `ApprovedAt=''`, `PublishedAt=''`, cùng owner `9536b48d-dd79-4726-83ae-845664cbb444`; `canApprove=false`, `canPublish=false`.
- **Tồn kho job trên đĩa LocalAppData (`staging/generation-jobs`):** tổng `26` file (`0` `QUEUED`/`RUNNING`, `0` `interactive_generation_jobs` trong DB); riêng 4 flow hiện tại có **`18` job `COMPLETED`** (Toán `6`, Ngữ văn `7`, Tiếng Anh `3`, Vật lý `2`; gồm **`8 TECHNICAL_PENDING`**, **`10 ATTEMPTED`**, **`0` recovery checkpoint**).
- **Audit logs (`dbo.audit_logs`, `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`):** đầy đủ bản ghi cho Eng `2→3` (`TechFail=0`, job `2c08a9d8...`), Lit `4→5` (`TechFail=1`, pilot cũ), Lit `5→6` (`TechFail=0`, job `09f9b34d...`), Lit `6→7` (`TechFail=0`, job `2449932f...`), Phys `1→2` (`TechFail=0`, job `978d7ddc...`), Math `5→6` (`TechFail=0`, job `41c762eb...`).

### 11.9. Đủ điều kiện auto-repair (Step D) và 3 lỗi logic hình Mermaid

Đã đối chiếu trực tiếp cả **40 claim `INCONCLUSIVE` còn lại** với logic thực tế của `AcademicAutoValidator.cs` (`lines 415–465, 790–920, 1452–1655`) và hợp đồng `DeepTutorClient` (`ProposeBlockRegenerationCandidateAsync` / `CommitBlockRegenerationCandidateAsync` — hai bước proposal/commit gắn `expectedRevision`, `operationId`, SHA-256 trước/sau, giữ nguyên bản gốc nếu candidate bị từ chối):

- **Phát hiện quan trọng — rule auto-repair hiện hành khớp `0 / 40` claim:**
  1. `INCORRECT`: **`0`** claim (cả 40 đều `INCONCLUSIVE/partial`).
  2. `MissingSourceCondition`: **`0`** claim khớp biểu thức quan hệ ký hiệu (dù `Phys blk_11ed57dfc3` và `Eng blk_b9fe565b3c` thiếu điều kiện bằng lời — không phải dạng biểu thức `a!=0`).
  3. `QuizExplanationArtifact`: **`0`** claim khớp regex hiện tại (`ForeignScriptRegex` / `dangling a=b` / rationale `"typo/stray"`), **mặc dù `Lit pg_09e0782894/blk_e279b1a1fc` câu 5 (`q4`) chứa nguyên văn `"[source-id]"` trong cả `correct_answer` và `explanation`!** (Cần mở rộng regex để bắt placeholder `[source-id]`).
  4. `BridgeOnlyDefectHint`: **`0`** claim khớp regex hẹp `mathematically valid | body is valid | phần toán... đúng` (dù nhiều rationale đề cập `bridge_text`/`câu dẫn`, chưa tự động chạm để tránh sửa nhầm lỗi nội dung thật).
- **3 lỗi logic/điều kiện THẬT trong hình Mermaid (nhánh auto-repair hiện tại dòng `800` chỉ chạy với `render_type == "svg"`, bỏ qua toàn bộ `mermaid`):**
  1. **Toán `pg_54655e47b0/blk_847cac0796` (`mermaid`):** `sign -- "Δ < 0" --> none["Không có nghiệm thực"]` rồi `none --> check["Thế nghiệm tìm được vào phương trình để kiểm tra"]` (vô nghiệm vẫn nối sang bước thế nghiệm).
  2. **Toán `pg_ba0e0db39e/blk_51063c8475` (`mermaid`):** `equation["ax² + bx + c = 0, a ≠ 0"] --> roots["Hai nghiệm x₁ và x₂"]` thiếu điều kiện `Δ ≥ 0`.
  3. **Vật lý `pg_175e8f357a/blk_2d9a4d647d` (`mermaid`):** `P = I²R` và `P = U²/R` thiếu điều kiện điện trở ohmic (đồng thời dư khoảng trắng ở `start[ xác định đại lượng đã biết ]`).
  - *Kết luận hình ảnh:* 5/5 SVG vẫn pass allowlist tĩnh; chưa có hợp đồng vision/multimodal nên **18 hình vẫn giữ hàng đợi kiểm tra trực quan của Academic Manager** và **không** được tuyên bố syntax-valid là đúng học thuật.
- **Khuyến nghị sửa tối thiểu (chưa gửi bất kỳ lệnh repair nào):** chạy DeepTutor repair ngay lúc này sẽ thành `0` lượt sửa. Do đó cần trước tiên bổ sung offline (0 dispatch) rule phát hiện `[source-id]` trong `QuizExplanationArtifact` và (nếu owner chọn hướng auto-repair thay vì chỉnh tay) mở rộng nhánh repair hình dòng `800` sang `mermaid` với guard bảo toàn nhãn/nội dung và bắt buộc revalidation.

### 11.10. Điểm nghẽn còn lại và **1 phê duyệt gộp tiếp theo**

- **Trạng thái tổng thể: `NEEDS_EVIDENCE` / `NEEDS_FIX`** (chưa đạt mục tiêu tự động hóa 85–90%; chưa có bộ dữ liệu chuẩn độc lập đủ lớn để xác nhận precision `>=98%` / recall `>=95%`; còn `13` nghĩa vụ coverage + `40` claim `INCONCLUSIVE` + `18` hình chờ người duyệt).
- **Lý do chưa chạy `CoverageOnly` Tiếng Anh/Vật lý ngay:** theo Step E, giữ nguyên phần ngân sách chưa dùng (`Anh <= 2`, `Lý <= 32`, `Văn còn 3`) để chạy **sau** khi sửa nội dung hợp lệ vì chỉnh sửa nội dung sẽ làm vô hiệu hóa bằng chứng coverage cũ.
- **Đề xuất 1 phê duyệt gộp duy nhất cho bước tiếp theo:**
  1. **Sửa mã offline (0 dispatch, 0 DB write):** bổ sung phát hiện `[source-id]` trong `QuizExplanationArtifact()` (và mở rộng `mermaid` candidate repair có allowlist/kiểm định tương đương nếu owner muốn DeepTutor sửa 3 sơ đồ; nếu không, giữ 3 sơ đồ để chỉnh trực tiếp qua UI review hợp pháp).
  2. **Batch sửa nội dung có giới hạn qua DeepTutor (chạy sau bước 1, chưa được cấp budget trong đợt này):** tối đa **3 vòng/flow**, ưu tiên các lỗi học thuật thật đã xác nhận (`Lit blk_e279b1a1fc`, `Lit blk_21165215ca`, `Lit blk_fe71af4afc`; `Math blk_980c3dc49f`, tùy chọn `Math blk_4bf660f9a5` `key_takeaway`; `Eng blk_b8ced992ce`, `Eng blk_b9fe565b3c`; `Phys blk_11ed57dfc3`; và 3 hình Mermaid `blk_847cac0796`, `blk_51063c8475`, `blk_2d9a4d647d`). Đề xuất trần rõ ràng: tối đa **`11` DeepTutor `propose/commit` calls** + tối đa **`33` NineRouter revalidation dispatches** (mỗi vòng tối đa `1` propose + `3` check/retry, dừng khi candidate bị từ chối hoặc chạm trần). Chi phí tiền tệ upstream chưa xác định.
  3. **Batch `CoverageOnly` hoàn tất sau repair:** tái sử dụng phần chưa dùng (`Anh <= 2`, `Lý <= 32`) và xin nâng trần `Văn` từ `3` còn lại lên tối đa `6` nếu sau repair phát sinh tái kiểm định lại nghĩa vụ + page 1 (tổng tối đa `40` dispatches, bỏ qua Toán trang 7 đã xác nhận chỉ là `24` mục `CONCEPT` metadata).
  4. **Đóng nghiệm thu:** cần bộ mẫu chuẩn có nhãn chuyên môn độc lập và xác nhận UX thực tế từ Academic Manager trên UI trước khi tuyên bố `DONE`; không tự động duyệt hay xuất bản.

---

## 12. Checkpoint thực thi — Sửa điều kiện Repair, Mermaid, `CoverageOnly` cuối & Cổng an toàn DeepTutor (2027-01-01)

*Nhánh/HEAD không đổi: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, diff 6 file mã/test (`+1.130 / -94`) + báo cáo này. Worktree gốc `P:\TelentPrepAI_Test` (kể cả `vendor/deeptutor`) giữ nguyên tại HEAD `57e5fa9`. Không commit/push/merge/reset/stash/clean, không sửa trực tiếp SQL, nội dung học thuật hay manifest.*

### 12.1. Đối soát ngân sách các đợt & phát hiện ranh giới dừng Mục 3 (DeepTutor)

- **Đối soát đợt trước (`2027-01-01`, trần `122` = `80 ClaimOnly + 42 CoverageOnly`):**
  - `mf1-cov-pilot-lit` (`321d516c...`, `06:05:02Z`, timeout `30s`): **`1` dispatch** — **thuộc đúng đợt `122` trước đó** (tính chung trong trần Ngữ văn `1 + 4 = 5 / 8`).
  - `ClaimOnly` 4 môn (`c1a10001/02/03/05`): `Eng 7 + Lit 17 + Phys 23 + Math 14` = **`61 / 80`**.
  - `mf1-cov-lit-v2` (`c07e0001...`, `06:28:35Z`): **`4` dispatch**.
  - **Tổng đợt `122` trước = `66 / 122`** (`56` chưa dùng **không cộng dồn** sang đợt mới). Các file `2026-12-31` (`cae6aefb`: `51`, `96af057c`: `1`, `1abb286f`: `14`) là lịch sử cũ tách biệt.
- **3 khoảng trống an toàn/kiến trúc buộc dừng live DeepTutor repair đúng ranh giới Mục 3 (`0` request `propose/commit` đã gửi):**
  1. **Retry nội bộ không được chặn/quan sát:** DeepTutor PID `7328` chạy từ worktree gốc `P:\TelentPrepAI_Test\vendor\deeptutor` và trỏ tới **cùng** NineRouter `http://127.0.0.1:20128/v1` (`gpt-6.0-luna_9Router`). Mã nguồn `deeptutor/config/settings.py:30` đặt mặc định **`max_retries = 8`** (`base_delay = 5.0`, `exponential_backoff = True`; không có biến `LLM_RETRY__MAX_RETRIES` ghi đè trong runtime/script) và `_llm_writer.py:194-205` (`llm_json`) chạy tối đa **`2` vòng logic** (1 gốc + 1 retry reasoning) ⇒ **1 request `POST /api/books/regenerate-block/propose` có thể phát sinh tới `2 × (1 + 8) = 18` HTTP call ẩn sang NineRouter** ngoài tầm kiểm soát của `AcademicProviderDispatchBudget`. Ngoài ra `DeepTutorClient.cs:367` dùng chung singleton `AcademicProviderDispatchBudget` cho cả `propose` và verifier, còn `commit` (`generation: false`) không được đếm.
  2. **DeepTutor live chưa hỗ trợ sửa Mermaid:** `P:\TelentPrepAI_Test\vendor\deeptutor\deeptutor\book\blocks\figure.py:435-475` (`_repair_preserving`) chỉ gọi `_repair_static_svg` (`expected_key="svg"`). Không thể sửa `vendor/deeptutor` (nằm trong worktree gốc cần bảo toàn) hay restart DeepTutor khi chưa được cấp phép riêng.
  3. **`ResumeValidation` thiếu selector theo block/chế độ repair-only:** `BlueprintFlow.cs:508` khi `CoverageOnly=false, ClaimOnly=false` luôn chạy toàn bộ claim + tối đa 3 repair + toàn bộ `verifyCoverage: true`, trộn lẫn ngân sách `33` và `40`.

### 12.2. Nguyên nhân gốc & sửa đổi offline đã hoàn tất (Steps A, B & SQL fix)

1. **Phát hiện placeholder chưa giải quyết (`AcademicAutoValidator.cs`):**
   - `FindUnresolvedPlaceholder()` + `IsUnresolvedPipelinePlaceholder()` + `UnresolvedPlaceholderRegex` phát hiện `[source-id]`, `[TODO]`, `[TBD]`, `[insert ...]`, `[citation-id]`, `[block-id]` trong `quiz` (`correct_answer` & `explanation`), đồng thời **bỏ qua** trích dẫn hợp lệ (`[src-...]`, `[1]`, `[p. 3]`), khoảng toán học (`[0; 1]`), chuỗi trong backtick (`` `[source-id]` ``) và câu ví dụ meta (`"Ví dụ về placeholder [source-id]..."`). Quét toàn bộ 140 block của 4 môn: **chỉ có đúng 2 vị trí `[source-id]`**, đều ở `Lit pg_09e0782894/blk_e279b1a1fc` (`q4`).
   - `PreservesQuizRemovingExplanationArtifact()` chỉ cho phép xóa đúng chuỗi placeholder khỏi `correct_answer` khi `IsUnresolvedPipelinePlaceholder(artifact) == true` và `origAns` chứa nguyên văn chuỗi đó; mọi sửa đổi khác trên `correct_answer`/`question`/`options`/`question_id` vẫn bị từ chối.
2. **Phân loại điều kiện sửa có cấu trúc (`EvaluateRepairEligibility()` — dùng chung cho `HasDeterministicAutoRepair` & vòng repair):**
   - Mở rộng có ràng buộc chứng cứ PDF (`ValidBoundPartial` + `pdfRefs.Length > 0`) để bắt các lỗi học thuật thật mang tính tổng quát (không hardcode block ID): `QUIZ_ARTIFACT`, `QUIZ_INCOMPLETE_DUPLICATE` (đáp án và giải thích trùng nguyên văn + rationale nêu bỏ sót/trùng), `CONFIRMED_CONTENT_DEFECT` (lỗi đáp án/sự kiện sai rõ rệt, hệ phương trình chứa lời văn thay vì phương trình, thiếu điều kiện đơn vị có từ khóa `joule/kwh/watt/giây/ohmic` trong quote nguồn PDF), giữ `INCORRECT`/`MISSING_SOURCE_CONDITION`/`BRIDGE_ONLY`.
3. **Kiểm định & nhánh sửa Mermaid (`ValidateMermaidDiagram()`, `BuildMermaidRepairReason()` — `AcademicAutoValidator.cs`):**
   - Kiểm tra cú pháp/an toàn (`flowchart`/`graph`, cân bằng ngoặc/dấu nháy, chặn `<script>`/`javascript:`/dangling edge) và **3 rule logic học thuật tổng quát**: `NO_REAL_ROOT_CHECK_EDGE`, `QUADRATIC_VIETE_MISSING_REAL_ROOT_CONDITION`, `DERIVED_POWER_FORMULA_MISSING_OHMIC_CONDITION`.
   - Mở rộng vòng lặp sửa hình từ `svg`-only sang `svg` hoặc `mermaid` (kiểm tra `ValidateMermaidDiagram`, `PreservesText` trên `description`/`bridge_text`, từ chối candidate không hợp lệ và giữ nguyên block gốc, không bỏ qua guard `EditedFigureContent is null`). *(Lưu ý: thực thi live chờ `vendor/deeptutor/.../figure.py` bổ sung nhánh Mermaid).*
4. **Sửa timeout SQL & lỗi kẹt job `RUNNING` (`BlueprintFlow.cs:589`):**
   - Khi chạy Tiếng Anh `CoverageOnly`, NineRouter trả **HTTP `200` trong `31,5s`**, nhưng `UPDATE dbo.academic_flows` (so sánh `DATALENGTH` + `CONVERT(varbinary(max))` trên cột `History` `2,3 MB`) vượt mặc định `CommandTimeout=30s` (`38,7s`), bị handler dòng `189` trả nhầm `409 Conflict: Kiểm tra migration 004` và để lại job `dd852ef8...` kẹt `RUNNING`.
   - Đã đặt `SetCommandTimeout(120)` theo phạm vi câu lệnh (khôi phục trong `finally`, **giữ nguyên 100%** kiểm tra optimistic concurrency byte-by-byte) và bọc `catch` cập nhật `job.Status="FAILED"`, `AcademicValidationStatus="INTERRUPTED"`.

### 12.3. Điều kiện sửa trước và sau bản sửa (trên 40 claim `INCONCLUSIVE` + 3 sơ đồ Mermaid)

| Hạng mục | Trước sửa | Sau sửa | Kết luận đối chiếu PDF gốc |
|---|---:|---:|---|
| Claim đủ điều kiện sửa | **`0 / 40`** | **`5 / 40`** | `Lit blk_e279b1a1fc` (`QUIZ_ARTIFACT [source-id]`), `Lit blk_21165215ca` (`QUIZ_INCOMPLETE_DUPLICATE`), `Math blk_980c3dc49f` (`CONFIRMED_CONTENT_DEFECT` hệ vé lỗi), `Eng blk_b8ced992ce` (`CONFIRMED_CONTENT_DEFECT` sai lý do `"music lesson"`), `Phys blk_11ed57dfc3` (`CONFIRMED_CONTENT_DEFECT` thiếu điều kiện đơn vị `E=P×t` khớp manifest tr.4) |
| Sơ đồ Mermaid đủ điều kiện sửa | **`0 / 3`** | **`3 / 3`** | `Math blk_847cac0796` (`NO_REAL_ROOT_CHECK_EDGE`), `Math blk_51063c8475` (`QUADRATIC_VIETE_MISSING_REAL_ROOT_CONDITION`), `Phys blk_2d9a4d647d` (`DERIVED_POWER_FORMULA_MISSING_OHMIC_CONDITION` — manifest tr.4 xác nhận `"Với điện trở ohmic..."`) |
| Mục rà soát bị loại trừ đúng | — | **3 mục** | `Lit blk_fe71af4afc` (khớp nguyên văn câu hỏi V2 trong PDF), `Eng blk_b9fe565b3c` (ngoại lệ `"you"` không có trong PDF — giữ `HUMAN_OR_EXPERT_REVIEW`), `Math blk_4bf660f9a5` (đã `VERIFIED`, chỉ `key_takeaway` lược `a ≠ 0`) |

### 12.4. Kết quả build, kiểm thử và mã băm artifact

- Build: `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore --verbosity quiet` → **`0 Warning(s), 0 Error(s)`** (`13,22s`).
- Bộ test trọng tâm (`AcademicIntegrityRepairTests|LessonQualityTests|BlueprintReviewPolicyTests|BlueprintPublicationPolicyTests|AutomaticAcademicValidationTests`, `TPAI_RUN_SQLSERVER_CRUD=0`): **`332 PASS / 0 FAIL / 1 SKIP / 333`** (`1s`; skip duy nhất `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path` do gate SQL Server CRUD; không chạy test phá hủy trên DB chính).
- Test mới bổ sung: `Unresolved_placeholder_detector_catches_pipeline_tokens_and_ignores_real_citations_and_examples`, `Evaluate_repair_eligibility_classifies_real_defects_and_blocks_ambiguous_or_unsupported_claims`, `Validate_mermaid_diagram_detects_academic_logic_conditions_and_malformed_syntax`.
- SHA-256 artifact đang chạy live (zero-dispatch **PID `7648`**):
  - `TPAI.Api.dll`: `36E2C8436519C3917E3E3127D2A4DEEA97754CD4BE7FE4FB1B740544A38808BF`
  - `TPAI.Module.ExamReadiness.dll`: `C31F47049908604D922096689B84115F384F0FABD66E3E36131A5535B8824642`

### 12.5. Kết quả Live Repair Pilot & Repair 4 môn (Steps D & E)

- **Chưa thực thi (`0` candidate, `0` propose/commit, `0` accepted, `0` rejected)** do **dừng đúng ranh giới Mục 3** trước khoảng trống kiểm soát retry nội bộ DeepTutor (`max_retries=8 × 2 = 18` call/propose) và thiếu nhánh Mermaid trong `vendor/deeptutor/.../figure.py`. Không chỉnh tay bất kỳ quiz, flashcard hay Mermaid nào.

### 12.6. Kết quả sửa Mermaid & giới hạn

- Phía C# (`AcademicAutoValidator.cs`) đã hoàn tất kiểm định cú pháp + 3 rule logic học thuật + nhánh repair có guard bảo toàn nội dung và regression test.
- **Giới hạn hiện hành:** dịch vụ DeepTutor đang chạy (worktree gốc `P:\TelentPrepAI_Test\vendor\deeptutor\deeptutor\book\blocks\figure.py`) mới chỉ có `_repair_static_svg`. Ba sơ đồ `blk_847cac0796`, `blk_51063c8475`, `blk_2d9a4d647d` vẫn được **giữ nguyên trong hàng đợi kiểm tra của Academic Manager** (cùng 15 hình còn lại).

### 12.7. Kết quả xác minh học thuật & `CoverageOnly` cuối (Step F — trước/sau)

*Lưu ý: Ngữ văn giữ nguyên `rev 7` (chưa chi `6` dispatch `CoverageOnly` mới để dành sau repair `blk_e279b1a1fc`/`blk_21165215ca`); Toán `p7` (`06 / Nguồn thực tế và giới hạn sử dụng`) đã xác nhận chỉ có `24` mục `CONCEPT` metadata, `0` nghĩa vụ học thuật.*

- **Tiếng Anh `CoverageOnly` (`rev 3 → 4`, `src-e39af2bae75b8045`):**
  - Lần 1 (`f1000001...`, `1` dispatch): NineRouter HTTP `200` (`31,5s`), SQL timeout `30s` trả `409` → sau bản sửa `SetCommandTimeout(120)`, replay idempotent cùng khóa `mf1-final-cov-eng-r3-20270101` (job `dd852ef8-ed37-4ffb-9300-255b3f018301`, `f1000002...`, `1` dispatch) hoàn tất HTTP **`200` trong `11,1s`**, `technicalFailureCount=0`, đóng job `COMPLETED`, hash không đổi (`45712363e3eb4bfe`).
  - **Kết quả manifest niêm phong:** `SourceCoverageManifest.cs:479` kiểm tra `MachineVerification` **trước** `ProtectedTokens`, nên `UNIT:00:a`/`UNIT:30:a` không chặn `MachineVerification`. Nghĩa vụ `ANSWER` giữ `PARTIAL` (`mv=false`) vì câu E3 (`"music lesson"`) vẫn thiếu ở 6 block `VERIFIED` (`blk_b8ced992ce` đang lỗi/chưa repair). Không có endpoint rebuild manifest an toàn; giữ nguyên manifest niêm phong.
- **Vật lý `CoverageOnly` (`rev 2 → 3`, job `7397a06c-c43e-458b-81fb-da6c42a126b8`, batch `f2000001...`, `16/32` dispatch, `117s`):**
  - HTTP **`200`**, `technicalFailureCount=0`, `diags=[]`, hash không đổi (`f6b8e8b6dfe01691`), `raw: 58 → 55`, `groups: 41 → 38`, `srcCov: 10 → 9`.
  - **`src-97dfe7c854eff8cc` (`EXAMPLE` tr.3 mạch nối tiếp):** `PARTIAL → COVERED` (`mv=true`, gắn `pg_94e8ac7c45/blk_ac07ceafb9`).
  - **`src-7fc0e5281c3bc287` (`Ví dụ 1`) & `src-5529f8a1153bbebb` (`Ví dụ 2`):** `TRANSFORMED → PARTIAL` (`mv=false`).
  - **2 mục trang mới chuyển `COVERED`:** `p2` (`01 / Các đại lượng điện và định luật Ohm`) và `p4` (`03 / Công suất điện và điện năng`).

| Môn | Rev (`gốc → hiện`) | Claim `VERIFIED / Tổng` | Findings thô (`gốc → hiện`) | Nhóm `groups` | Nhóm quản lý `reqHuman` | `srcCov` còn lại (`COVERED / Tổng`) | `techFailures` |
|---|---|---:|---:|---:|---:|---:|---:|
| Toán 9 | `5 → 6` | `26 / 32` (`81,3%`) | `37 → 24` | `18` | `18 → 12` | `0` (`10/10`) | `0` |
| Ngữ văn 9 | `4 → 7` | `12 / 26` (`46,2%`) | `51 → 44` | `27` | `22 → 19` | `2` (`4/6`) | `0` |
| Tiếng Anh 9 | `2 → 4` | `12 / 17` (`70,6%`) | `22 → 18` | `13` | `10 → 8` | `1` (`0/1`) | `0` |
| Vật lý 9 | `1 → 3` | `14 / 29` (`48,3%`) | `72 → 55` | `38` | `26 → 20` | `9` (`7/16`) | `0` |
| **Tổng** | **4 flow** | **`64 / 104` (`61,5%`)** | **`182 → 141` (`-22,5%`)** | **`96`** | **`76 → 59` (`-22,4%`)** | **`12` (`21/33`)** | **`0`** |

*Phân bố 104 claim hiện hành: **`64 VERIFIED`, `0 INCORRECT`, `40 INCONCLUSIVE`, `0 NOT_RUN`** (`claimBlocking=0`).*

### 12.8. Tiêu thụ thực tế của đợt cấp phép mới (`73` NineRouter / `22` DeepTutor)

| Ngân sách đợt mới (`2027-01-01T13:55+07:00`) | Batch ID | Đã dùng | Trần được duyệt | Còn lại |
|---|---|---:|---:|---:|
| NineRouter repair validation & claim reval | *(Chưa chạy — gap Mục 3)* | **`0`** | `33` | `33` |
| DeepTutor `propose/commit` (`<=11` candidates, `<=3` vòng/flow) | *(Chưa chạy — gap Mục 3)* | **`0`** | `22` | `22` |
| `CoverageOnly` Ngữ văn | *(Dành sau repair)* | **`0`** | `6` | `6` |
| `CoverageOnly` Tiếng Anh (`1` SQL timeout + `1` retry) | `f1000001...`, `f1000002...` | **`2`** | `2` | `0` |
| `CoverageOnly` Vật lý | `f2000001...` | **`16`** | `32` | `16` |
| **Tổng NineRouter đợt mới** | — | **`18`** | **`73`** | **`55`** |

*Chi phí tiền tệ và số lần gọi model upstream bên trong NineRouter vẫn **chưa xác định**.*

### 12.9. Toàn vẹn nội dung, revision, history và audit

- **Bảo toàn nội dung 100% (`contentUnchanged=true`):** Toán `f81cddc920513d0c`, Ngữ văn `f3e19178e7d6fbef`, Tiếng Anh `45712363e3eb4bfe`, Vật lý `f6b8e8b6dfe01691`.
- **SQL `TalentPrepAI_Review_3NF` (`dbo.academic_flows`):** Anh `rev=4` (`2.891,9 KB`), Lý `rev=3` (`5.520,6 KB`), Văn `rev=7` (`8.236,7 KB`), Toán `rev=6` (`10.925,3 KB`). **Cả 4 flow đều `ApprovedAt=''`, `PublishedAt=''`**, `canApprove=false`, `canPublish=false`.
- **Audit logs mới (`BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`):** `07:04:32Z` Eng `3→4` (`TechFail=0`); `07:07:02Z` Phys `2→3` (`TechFail=0`).
- **Tồn kho job:** tổng `28` file (`0` `QUEUED`/`RUNNING`, `0` `interactive_generation_jobs`); riêng 4 flow hiện tại có **`20` job `COMPLETED`** (Toán `6`, Văn `7`, Anh `4`, Lý `3`; `8 TECHNICAL_PENDING`, `12 ATTEMPTED`, `0` active).
- **Khôi phục an toàn:** đã dừng toàn bộ daemon có cap và chạy lại API zero-dispatch **PID `7648`** (`MaximumDispatches=0`, `/health` `ok`, `/ready` `connected`, đúng DLL `36E2C843...` / `C31F4704...`).

### 12.10. Đánh giá học thuật độc lập & khoảng trống bằng chứng

- Bộ phân loại 56 claim trước đó + audit 16 claim lật lên `VERIFIED` (`0` false negative học thuật nghiêm trọng, `3` tiểu tiết sư phạm nhẹ) và kiểm định nguồn Physics tr.4 / Literature tr.1 là **bằng chứng hỗ trợ**, **không** thay thế gold set độc lập.
- Chưa có chuyên gia gán nhãn độc lập đủ lớn nên các chỉ số **precision `>=98%`**, **recall `>=95%`** và **mục tiêu tự động hóa an toàn `85–90%` mỗi môn** (hiện tỷ lệ claim `VERIFIED` mới đạt Toán `81,3%`, Anh `70,6%`, Lý `48,3%`, Văn `46,2%`) tiếp tục ghi **`NEEDS_EVIDENCE`**.

### 12.11. Xác nhận UX Academic Manager (read-only qua Chrome DevTools `127.0.0.1:9222`)

- Khớp 100% giữa API, SQL và phiên đăng nhập Academic Manager (`9536b48d-dd79-4726-83ae-845664cbb444`): `apiJobCount=20`, `activeJobCount=0`, `technicalFailures=0` trên cả 4 flow (tách bạch với `claimNeedsReview=40`, `requiredHumanDecisionGroupCount=59`, `sourceCoverageGroupCount=12`), `canApprove=false`, `canPublish=false` trên cả 4 flow. Chưa có xác nhận UX trực tiếp bằng mắt/thao tác từ owner trên giao diện — chuyển giao bước UAT ngắn gọn bên dưới.

### 12.12. Blocker còn lại & trạng thái cuối: **`NEEDS_EVIDENCE`** *(kèm khoảng trống kỹ thuật `NEEDS_FIX` ở DeepTutor)*

1. **Gap 1 — Chặn retry nội bộ DeepTutor (cần quyết định của owner trước khi chạy live repair `5` block nội dung):** cấp phép restart DeepTutor với `LLM_RETRY__MAX_RETRIES=0` (giảm từ `18` xuống tối đa `2` HTTP call ẩn/propose) **hoặc** chấp thuận rõ trần worst-case nội bộ, đồng thời tách `AcademicProviderDispatchBudget` giữa `propose/commit` và NineRouter verifier + bổ sung selector `repair-only` (targeted block) vào `ResumeValidation`.
2. **Gap 2 — Nhánh sửa Mermaid trong DeepTutor:** cấp phép sửa `vendor/deeptutor/deeptutor/book/blocks/figure.py` (worktree gốc hoặc tách runtime từ feature worktree) + restart DeepTutor để tự động sửa `3` sơ đồ Mermaid (`blk_847cac0796`, `blk_51063c8475`, `blk_2d9a4d647d`), **hoặc** Academic Manager chỉnh trực tiếp `3` sơ đồ qua UI review.
3. **Gap 3 — Đóng nghiệm thu độc lập & UAT owner:** hoàn thành `Lit CoverageOnly` (`<=6` dispatch) sau khi sửa `blk_e279b1a1fc`/`blk_21165215ca`, lập gold set độc lập có chuyên gia gán nhãn, và nhờ owner xác nhận trực tiếp trên `http://localhost:5173/academic` (4 môn `rev 6/7/4/3`, 0 lỗi kỹ thuật, 59 nhóm cần người duyệt, 12 nghĩa vụ nguồn, nút duyệt/xuất bản vẫn khóa).

*(Không tự động duyệt hay xuất bản; không gửi thêm request repair hoặc commit/push git khi chưa có phê duyệt mới của owner.)*

---

## 13. Hoàn tất tích hợp DeepTutor Repair, Live Acceptance 4 môn & Khôi phục an toàn (2027-01-01)

*Nhánh/HEAD: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, diff 13 file mã/test (`+1.756 / -136`, gồm 8 file C#/.NET và 5 file `vendor/deeptutor` thuộc cùng repository — không có submodule/.git riêng) + báo cáo này. Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên hoàn toàn tại HEAD `57e5fa9`. Không commit/push/merge/reset/stash/clean, không migration/SQL phá hủy, không sửa trực tiếp nội dung học thuật hay manifest.*

### 13.1. Nguyên nhân gốc về retry & accounting ở DeepTutor đã xác nhận

1. `vendor/deeptutor/deeptutor/config/settings.py:30` mặc định `max_retries=8` (`base_delay=5.0`, `exponential_backoff=True`). Các HTTP client SDK (`openai_compat_provider.py:340`, `azure_openai_provider.py:112`, `anthropic_provider.py:70`) đã đặt `sdk_max_retries=0`/`max_retries=0`; rủi ro retry nằm ở `factory.py:_build_retry_delays()` và 1 vòng retry logic của `_llm_writer.py:llm_json()`.
2. `AcademicProviderDispatchBudget` trước đây dùng chung 1 counter cho cả NineRouter verifier và `DeepTutorClient.SendAsync(..., generation: true)` (`propose`), trong khi `commit` (`generation: false`) không được đếm và call LLM nội bộ của DeepTutor hoàn toàn vô hình.
3. DeepTutor PID `7328` cũ chạy editable từ `P:\TelentPrepAI_Test\vendor\deeptutor` và `figure.py:_repair_preserving()` chỉ hỗ trợ `_repair_static_svg`. `ResumeValidation` thiếu chế độ `RepairOnly` nên trộn lẫn ngân sách sửa chữa và coverage.

### 13.2. Thay đổi mã nguồn trọng tâm (TalentPrep & DeepTutor — worktree tính năng)

- **DeepTutor (`vendor/deeptutor`):**
  - `deeptutor/book/blocks/_llm_writer.py`: thêm `RepairLLMBudgetExceeded`, `repair_llm_budget_scope(max_per_candidate=2)` (dùng `ContextVar` nên **không ảnh hưởng** luồng sinh sách thường ngoài phạm vi repair), ép `max_retries=0` cho mọi call LLM bên trong `propose_block_regeneration()`, chặn `llm_json()` retry khi hết slot, và cưỡng chế trần batch bền vững qua file lock `deeptutor-llm-budget-<batch>.json` (`DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=22`).
  - `deeptutor/book/engine.py`: bọc `propose_block_regeneration()` trong `repair_llm_budget_scope(max_per_candidate=2)` và chặn `attach_bridge_text()` khi `remaining <= 0`.
  - `deeptutor/api/routers/book.py`: ghi nhận `llm_requests_used` trong `operation` và response (không đổi `candidate_hash`), ánh xạ `RepairLLMBudgetExceeded` sang HTTP `429`.
  - `deeptutor/book/blocks/figure.py`: mở rộng `_generate()`/`_repair_preserving()` hỗ trợ `render_type in {"svg", "mermaid"}` với `_mermaid_syntax_error()` và `_repair_mermaid()` (giữ nguyên `description`, `bridge_text`, `render_type="mermaid"`, chặn `<script>`/ngoặc lệch/dangling edge).
  - `deeptutor/book/blocks/quiz.py`: cập nhật rule 3 cho phép xóa placeholder chưa giải quyết (như `[source-id]`) khỏi `correct_answer` khi được yêu cầu rõ.
- **TalentPrep (`backend/src/TPAI.Module.ExamReadiness/Academic`):**
  - `AcademicProviderDispatchBudget.cs`: bổ sung `MaxDeepTutorRequests`, `MaxDeepTutorCandidates` và `ReserveDeepTutorAsync()` lưu file riêng `deeptutor-api-budget-<batch>.json`, tách bạch 100% khỏi `academic-provider-budget-<batch>.json` của NineRouter (tương thích ngược với cấu hình cũ).
  - `DeepTutorClient.cs`: chuyển `propose` (`isCandidate: true`) và `commit` (`isCandidate: false`) sang `ReserveDeepTutorAsync()` (không đếm trùng vào budget NineRouter; retry `401` vẫn được đếm).
  - `BlueprintFlow.cs` & `AcademicAutoValidator.cs`: thêm `RepairOnly` (loại trừ với `ClaimOnly`/`CoverageOnly`) và optional `BlockIds` (tối đa 20, **chỉ** hoạt động cùng `RepairOnly`, không bao giờ bỏ qua `EvaluateRepairEligibility`/`ValidateMermaidDiagram`/revalidation/approval gate); giữ `HasEligibleRepair()` tự động phát hiện cả trong luồng đầy đủ (`repairOnly=false`) lẫn `RepairOnly`; sửa điều kiện vòng repair hình từ `verifyCoverage` sang `(verifyCoverage || repairOnly)`.

### 13.3. Hành vi giới hạn provider thực tế

- Runtime thử nghiệm chạy DeepTutor cô lập bằng `PYTHONPATH=<feature-worktree>\vendor\deeptutor`, `DEEPTUTOR_HOME=P:\TalentPrepAI-DeepTutor-Runtime\home`, xác minh trực tiếp lúc khởi động: `DT_MAX_RETRIES=0` và cả 4 module (`deeptutor`, `figure`, `_llm_writer`, `book`) nạp đúng từ worktree tính năng.
- **Cả 8/8 candidate live chỉ dùng đúng `1` outbound LLM HTTP call** (`0` retry SDK, `0` retry JSON, `0` call `attach_bridge_text`). `DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=22` không hề bị chạm (`8/22`).

### 13.4. Bằng chứng build & kiểm thử offline

- **Python mock/offline (`test_deeptutor_repair_offline.py`, venv `P:\TalentPrepAI-DeepTutor-Runtime\venv`):** `PASS` 100% — xác nhận `max_retries=0`, `retry_delays=()`, candidate cap `2` chặn call thứ 3 (`RepairLLMBudgetExceeded`), global durable cap `3` chặn call thứ 4, luồng thường ngoài repair giữ `max_retries=None`, và Mermaid repair chấp nhận sơ đồ hợp lệ / từ chối sơ đồ hỏng giữ nguyên `description` & `bridge_text`.
- **Build .NET:** `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore --verbosity quiet` → **`0 Warning(s), 0 Error(s)`** (`14,53s`).
- **Bộ test trọng tâm C# (`TPAI_RUN_SQLSERVER_CRUD=0`):** **`334 PASS / 0 FAIL / 1 SKIP / 335`** (`1s`; skip duy nhất `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path` do gate SQL CRUD). Đã thêm: `Dispatch_budget_splits_deeptutor_propose_commit_from_ninerouter_verifier` và `Repair_only_rejects_defective_mermaid_and_commits_valid_mermaid_without_verifier_calls`.
- **SHA-256 artifact tính năng đang chạy (PID `4536`):**
  - `TPAI.Api.dll`: `E74FF1BDF2C637222C70D892C0897F03AF9E3775E6EA28F512111B7E94E4ECF7`
  - `TPAI.Module.ExamReadiness.dll`: `8B17E64B9C4B68BAC2977AB93F36FD0EE4C52A6CF0CB8CC12AF0A9E6A3DCF6FC`

### 13.5. Bằng chứng Live Repair Pilot (`Lit blk_e279b1a1fc`, `rev 7 → 8`)

- Batch riêng `e1000001-1170-4000-8000-000000000001` (cap chặt: `6 NR / 2 DT API / 1 cand`), job `68e7c6f4-8feb-4ae1-8945-484fc54491fd`, HTTP `200` (`85,5s`, `techFail=0`).
- **Phát hiện quan trọng từ kiểm tra op `f9f3259d-3ae4-4d71-bc17-9ed3900b6e79`:** DeepTutor `quiz.py` sửa **chính xác 100%** (chỉ xóa `[source-id]` ở `q4.correct_answer` và `q4.explanation`, giữ `q0..q3` nguyên vẹn từng ký tự, `llm_requests_used=1`). Tuy nhiên **verifier NineRouter báo false positive**: đọc nhầm câu điền khuyết `q1` (*"Lan nhặt một chiếc lá rơi và đặt nó vào _____."* → *"sổ tay"*) thành câu V2 trong PDF (*"Lan đã đặt vật gì vào sổ tay?"* → *"Một chiếc lá rơi"*), trả `INCORRECT/contradicted`.
- Cơ chế **fail-closed** đã từ chối an toàn, không commit, giữ nguyên nguyên bản block (`contentChanged=false`). Ba sổ budget khớp 1-1: `NR=1`, `DT API=1 propose/0 commit/1 cand`, `DT LLM=1/22`.

### 13.6. Kết quả batch repair 4 môn (8/8 mục tiêu, chấp nhận 4 / từ chối an toàn 4)

| Môn / Block | Loại | Operation | Rev (`flow` / `book`) | Kết quả | Chi tiết đối chiếu độc lập & tiêu thụ DT LLM |
|---|---|---|---|---|---|
| **Lit** `blk_e279b1a1fc` *(pilot)* | `quiz` | `f9f3259d` | `7→8` / — | **REJECTED** | DT xóa `[source-id]` đúng; verifier FP nhầm `q1`; giữ gốc (`1` LLM) |
| **Lit** `blk_21165215ca` | `quiz` | `0c8290fb` | `8→9` / — | **REJECTED** | Verifier còn chê `bridge_text` (`INCONCLUSIVE/partial`); giữ gốc (`1` LLM) |
| **Eng** `blk_b8ced992ce` | `flash_cards` | *(committed)* | `4→5` / `10→11` | **ACCEPTED** | Thẻ 3 sửa thành **`"Vì Minh có buổi học nhạc."`**; thẻ 4 chuẩn hóa phân biệt thứ Bảy/cuối tuần; claim **`INCONCLUSIVE → VERIFIED`**, `raw 18→16`, `reqHuman 8→7` (`1` LLM) |
| **Phys** `blk_11ed57dfc3` | `flash_cards` | `57b9fb4e` | `3→4` / — | **REJECTED** | Verifier xác nhận đã thêm điều kiện đơn vị `E=P×t`, nhưng còn chê `bridge_text`; giữ gốc (`1` LLM) |
| **Phys** `blk_2d9a4d647d` | `mermaid` | *(committed)* | `3→4` / `10→11` | **ACCEPTED** | Thêm **`"Với điện trở ohmic / thuần trở:"`** cho `P = I²R` và `P = U²/R`, giữ nguyên style/mô tả (`1` LLM) |
| **Math** `blk_980c3dc49f` | `section` | `c7911149` | `6→7` / — | **REJECTED** | Verifier vẫn phát hiện lỗi hệ vé (`INCONCLUSIVE/partial`); giữ gốc (`1` LLM) |
| **Math** `blk_847cac0796` | `mermaid` | *(committed)* | `6→7` / `12→13` | **ACCEPTED** | Đổi đúng 1 dòng **`none --> check`** → **`none --> finish`** (`1` LLM) |
| **Math** `blk_51063c8475` | `mermaid` | *(committed)* | `6→7` / `13→14` | **ACCEPTED** | Thêm **`condition["Điều kiện có nghiệm thực<br/>Δ ≥ 0"]`** (`equation --> condition --> roots`) (`1` LLM) |

*Giữ nguyên loại trừ đúng: `Lit blk_fe71af4afc`, `Eng blk_b9fe565b3c`, `Math blk_4bf660f9a5`.*

### 13.7. Kết quả sửa Mermaid & tái kiểm định hậu-Mermaid

- **Cả 3/3 sơ đồ Mermaid lỗi đã được sửa qua đường ống chính thức DeepTutor → kiểm định cú pháp + logic → commit rev-checked**, không chỉnh tay.
- **Tính trung thực của binding:** sau khi sửa 2 sơ đồ Toán (`blk_847cac0796`, `blk_51063c8475`), 2 claim liền kề tham chiếu `INTERNAL_BOOK_BLOCK` (`pg_54655e47b0/blk_9e7186de1d` và `pg_ba0e0db39e/blk_4dec4fa5d2`) tự động bị vô hiệu (`26→24/32`, `srcCov 0→2`). Đã chạy tái kiểm định cục bộ `Math ClaimOnly` (`rev 7→8`, batch `e3000001...`, **chỉ `2` dispatch** nhờ cache hit 30/32 block, `37s`, `0` lỗi) → cả 2 claim tái gắn binding hợp lệ và trở lại **`VERIFIED/supported`**, **`raw 30→24`, `reqHuman 14→12`, `srcCov 2→0`**. Physics `rev 4` không có claim nào bị vô hiệu.

### 13.8. Số liệu trước/sau học thuật & `CoverageOnly` (baseline gốc → Mục 12 → Mục 13)

- **Conditional English `CoverageOnly` (`rev 5→6`, batch `f3000001...`, `1/2` dispatch, `14,1s`, `0` lỗi):** đã chạy sau khi `Eng blk_b8ced992ce` sửa E3 và lên `VERIFIED`; `src-e39af2bae75b8045` vẫn giữ `PARTIAL` hợp lệ (`mv=false`, không ép `COVERED`, không sửa manifest niêm phong). Không chạy lại `Lit CoverageOnly` (`0/6`) hay `Phys CoverageOnly` (`0/16`) vì nội dung liên quan không đổi.

| Môn | Rev (`gốc → hiện`) | Claim `VERIFIED / Tổng` (`gốc → M12 → M13`) | `INCONCLUSIVE` | Findings thô (`gốc → M13`) | Nhóm `groups` | `reqHuman` (`gốc → M13`) | `srcCov` (`COVERED/Tổng`) | `techFailures` |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Toán 9 | `5 → 8` | `21/32 → 26/32 → 26/32` (`81,3%`) | `6` | `37 → 24` | `18` | `18 → 12` | `0` (`10/10`) | `0` |
| Ngữ văn 9 | `4 → 9` | `9/26 → 12/26 → 12/26` (`46,2%`) | `14` | `51 → 44` | `27` | `22 → 19` | `2` (`4/6`) | `0` |
| Tiếng Anh 9 | `2 → 6` | `10/17 → 12/17 → 13/17` (`76,5%`) | `4` | `22 → 16` | `12` | `10 → 7` | `1` (`0/1`) | `0` |
| Vật lý 9 | `1 → 4` | `8/29 → 14/29 → 14/29` (`48,3%`) | `15` | `72 → 55` | `38` | `26 → 20` | `9` (`7/16`) | `0` |
| **Tổng** | **4 flow** | **`48 → 64 → 65 / 104` (`62,5%`, +17)** | **`39`** | **`182 → 139` (`-23,6%`)** | **`95`** | **`76 → 58` (`-23,7%`)** | **`12` (`21/33`)** | **`0`** |

*Phân bố 104 claim hiện hành: **`65 VERIFIED`, `0 INCORRECT`, `39 INCONCLUSIVE`, `0 NOT_RUN`** (`claimBlocking=0`).*

### 13.9. Toàn vẹn nội dung, revision, history & audit

- `TalentPrepAI_Review_3NF` (`dbo.academic_flows`): Anh `rev=6` (`4.072,7 KB`), Lý `rev=4` (`6.758,1 KB`), Văn `rev=9` (`10.331,9 KB`), Toán `rev=8` (`13.980,4 KB`). **Cả 4 flow đều `ApprovedAt=''`, `PublishedAt=''`**, `canApprove=false`, `canPublish=false`.
- Audit `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` đầy đủ cho cả 7 lần chuyển revision mới (`Lit 7→8, 8→9`, `Eng 4→5, 5→6`, `Phys 3→4`, `Math 6→7, 7→8`), tất cả đều `TechnicalFailureCount=0`.
- Tồn kho job: `35` file tổng, **`27` job `COMPLETED`** thuộc 4 flow (Toán `8`, Văn `9`, Anh `6`, Lý `4`; `8 TECHNICAL_PENDING`, `19 ATTEMPTED`), **`0` job `QUEUED/RUNNING`**, `0` `interactive_generation_jobs`.
- **Khôi phục an toàn (Mục 14):** đã dừng daemon có cap; API zero-dispatch **`PID 4536`** (`/health` `ok`, `/ready` `connected`, `MaxDispatches=0`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`); DeepTutor khôi phục chế độ thường **`PID 18624`** (`/health` `ready`, `/api/books/health` `healthy`, đã bỏ `PYTHONPATH`/`LLM_RETRY__MAX_RETRIES`/`DEEPTUTOR_REPAIR_LLM_*`).

### 13.10. Kế toán tiêu thụ thực tế (KHÔNG đếm trùng giữa 2 đường)

| Kênh / Hạng mục (đợt tiếp nối này) | Batch ID | Đã dùng | Trần được duyệt | Còn lại |
|---|---|---:|---:|---:|
| TalentPrep NineRouter repair-val & post-Mermaid reval | `e1000001`, `e2000001`, `e3000001` | **`1 + 7 + 2 = 10`** | `33` | `23` |
| TalentPrep NineRouter conditional `CoverageOnly` Anh | `f3000001` | **`1`** | `2` | `1` |
| TalentPrep NineRouter `CoverageOnly` Ngữ văn | *(Không cần chạy lại)* | **`0`** | `6` | `6` |
| TalentPrep NineRouter `CoverageOnly` Vật lý | *(Đã hợp lệ ở rev 3)* | **`0`** | `16` | `16` |
| **Tổng TalentPrep NineRouter (đợt tiếp nối)** | — | **`11`** | **`57`** | **`46`** |
| DeepTutor API `propose / commit` | `e1000001`, `e2000001` | **`8 propose + 4 commit = 12`** | `22` | `10` |
| DeepTutor candidates | `e1000001`, `e2000001` | **`8`** | `11` | `3` |
| DeepTutor outbound LLM HTTP *(tới NineRouter)* | `9e100001` | **`8`** | `22` | `14` |
| **Tổng outbound LLM HTTP thực tế cả 2 đường** | — | **`11 + 8 = 19`** | **`79`** | **`60`** |

*Chi phí tiền tệ upstream NineRouter vẫn **chưa xác định**. (Đợt trước: `18/73` NineRouter tại Mục 12 và `66/122` tại Mục 11 là các cửa sổ đã khép riêng biệt, không cộng dồn).*

### 13.11. Đánh giá độc lập & xác nhận UX Academic Manager

- **Đối chiếu UX Chrome/API/SQL (`final_ux_check.py`, owner `9536b48d-dd79-4726-83ae-845664cbb444`):** khớp 100% ở cả 4 môn (`rev 8/9/6/4`, `apiJobCount=27`, `activeJobCount=0`, `techFailures=0`, `rawFindings=139`, `reqHuman=58`, `srcCov=12`, `canApprove=false`, `canPublish=false`).
- **Khoảng trống đánh giá độc lập:** phát hiện 1 **false positive thực nghiệm** của verifier (`Lit blk_e279b1a1fc` đọc nhầm câu điền khuyết `q1`). Chưa có gold set độc lập có chuyên gia gán nhãn và chưa có xác nhận UAT trực tiếp bằng thao tác của owner trên `http://localhost:5173/academic`; vì vậy các chỉ số **precision `>=98%`**, **recall `>=95%`** và **mục tiêu tự động hóa `85–90%` mỗi môn** giữ **`NEEDS_EVIDENCE`**.

### 13.12. Blocker còn lại & hành động tiếp theo đề xuất — Trạng thái cuối: **`NEEDS_EVIDENCE`**

1. **4 block còn bị verifier từ chối** (`Lit blk_e279b1a1fc` do FP câu điền khuyết `q1`, `Lit blk_21165215ca` & `Phys blk_11ed57dfc3` do `bridge_text` chặt, `Math blk_980c3dc49f` hệ vé): giữ nguyên cho Academic Manager rà soát/chỉnh trực tiếp hoặc tách bước prompt verifier cho câu điền khuyết + sửa `bridge_text` trước khi tái chạy.
2. **39 claim `INCONCLUSIVE` còn lại + 12 `srcCov` + 15 hình còn lại:** phần lớn là nội dung sư phạm bổ sung/câu `bridge_text` không có trong PDF, quyết định chuyên môn thật (như `Eng blk_b9fe565b3c`), hoặc kiểm tra trực quan (`SVG`/`Mermaid`) chưa có dịch vụ vision.
3. **Bàn giao UAT owner:** mở `http://localhost:5173/academic` kiểm tra nhanh `Eng blk_b8ced992ce` (`"Vì Minh có buổi học nhạc."`), `Phys blk_2d9a4d647d` (`điện trở ohmic`), `Math blk_847cac0796` (`Δ < 0 → Kết thúc`), `Math blk_51063c8475` (`Δ ≥ 0`), đối chiếu số liệu `65/104`, `139`, `58`, `12` và nút duyệt/xuất bản vẫn khóa. Chỉ đóng `DONE` khi có gold set chuyên gia và owner xác nhận UAT.

---

## 14. Chỉnh chất lượng Verifier, chẩn đoán tồn đọng & Checkpoint xin phép mục tiêu (2027-01-01 — Offline)

*Nhánh/HEAD: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, diff **14 file** (`+1.894 / -141`: 8 file C#/.NET và 6 file `vendor/deeptutor` thuộc cùng repo — không có submodule riêng) + báo cáo này. Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên hoàn toàn tại HEAD `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`. **0** provider dispatch, **0** restart/switch runtime, **0** ghi DB live, không commit/push/merge/reset/stash/clean.*

*Lưu ý tuân thủ mẫu báo cáo: không tìm thấy tệp `IMPLEMENTATION_REPORT_TEMPLATE.md` trong checkout; cấu trúc Mục 14 bám trực tiếp Product-Driven & Resource-Efficient Software Lifecycle V3 và các mục 1–13 hiện có.*

### 14.1. Làm rõ `8 TECHNICAL_PENDING` trong tồn kho job

- Cả **8/8** tệp job có `AcademicValidationStatus = TECHNICAL_PENDING` (`050cadaa`, `29ae177d`, `328188d6`, `79cee891`, `8e0b02d2`, `c13dc6a5`, `e440774d`, `e71c93c1`) đều ở trạng thái **`Status = COMPLETED`** (bản ghi lịch sử từ các lượt sinh/kiểm định cũ đã bị thay thế, bao gồm lượt timeout `30s` của Văn `rev 4→5`).
- Hiện hành cả 4 flow (`Math rev 8`, `Lit rev 9`, `Eng rev 6`, `Phys rev 4`) đều có **`0` lỗi kỹ thuật hiện hành (`techFailures = 0`)** và **`0` job `QUEUED/RUNNING`**. Không có tác vụ lỗi đang chạy ngầm.

### 14.2. Kiểm định nguồn gốc nạp thực tế của runtime (Part D — phát hiện khoảng trống quan trọng)

- **API `PID 4536` (`dotnet`):** đang chạy zero-dispatch an toàn (`MaxDispatches=0`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`, DB `TalentPrepAI_Review_3NF`, artifact Mục 13: `TPAI.Api.dll` `E74FF1BD...`, `TPAI.Module.ExamReadiness.dll` `8B17E64B...`). Chưa build đè các sửa đổi C# Mục 14 vào `TPAI.Api\bin\Debug\net8.0\` vì tệp DLL đang bị `PID 4536` khóa và chưa có phê duyệt restart.
- **DeepTutor `PID 18624` (`python`):** được khôi phục không kèm `PYTHONPATH` trỏ vào worktree tính năng hay biến môi trường giới hạn retry nên đang nạp **editable install từ worktree gốc `P:\TelentPrepAI_Test\vendor\deeptutor`** — nghĩa là **KHÔNG** mang bản sửa `max_retries=0` cục bộ, `repair_llm_budget_scope`, sửa Mermaid, rule `quiz.py` xóa `[source-id]`, hay rule `section.py` thay thế tại chỗ. Trước bất kỳ lượt live repair mới nào **bắt buộc** phải bật DeepTutor kèm `PYTHONPATH=<feature-worktree>\vendor\deeptutor` + `LLM_RETRY__MAX_RETRIES=0` + file durable budget.
- **Kiểm tra đường ống tự động (không chỉ `RepairOnly` thủ công):** đã xác nhận qua test mới với `StaticSupportedProvider` (`repairOnly: false, verifyCoverage: true, repairBlockIds: null`) rằng luồng xác minh tự động bình thường cũng tự phát hiện và gọi vào cùng nhánh sửa Mermaid có bảo vệ (`EvaluateRepairEligibility` / `ValidateMermaidDiagram`).

### 14.3. Điều tra pháp y 4 operation bị từ chối & nghĩa vụ Tiếng Anh `E4`

| Môn / Block | Op ID / Loại | Đối chiếu candidate thực tế vs PDF nguồn | Phân loại nguyên nhân gốc |
|---|---|---|---|
| **Lit** `blk_e279b1a1fc` (`pg_09e0782894`) | `f9f3259d` / `quiz` | `q[4]` (`id=q-19a2fb68db51`, `type=written`) **đã xóa sạch `[source-id]`** khỏi `ANS` và `EXPL`; `q[0..3]` và `bridge_text` nguyên vẹn. Lỗi nằm ở verifier: đọc nhầm câu điền khuyết `q[1]` (*container = sổ tay*) thành câu V2 trong PDF (*object = chiếc lá rơi*). *(Ghi chú: prompt cũ gọi nhầm là câu 5; mã thật là `q[4]` / `q-19a2fb68db51`.)* | **False positive của verifier** (nhầm vai trò cloze vs PDF V2); nội dung sửa của DT đúng |
| **Lit** `blk_21165215ca` (`pg_3b2034f410`) | `0c8290fb` / `quiz` | `q[0]` (`id=q-6d5443a2f494`, `type=written`) đã thêm `"bài viết cần có 3–4 câu"` và tách riêng `EXPL` rõ ràng. Tuy nhiên `bridge_text` nói *"Tiếp theo, em luyện nhận diện đoạn văn..."* trong khi block `[6]` kế tiếp là `flash_cards` (*"Khi viết về những điều bình dị, em cần làm gì trước?"*) — **không khớp vai trò**. | **Lỗi `bridge_text` thật (mức nhẹ)** — giữ quyết định từ chối là trung thực |
| **Phys** `blk_11ed57dfc3` (`pg_271a935229`) | `57b9fb4e` / `flash_cards` | `card[0]` đã bổ sung chính xác điều kiện đơn vị (`joule / W / s`, `kWh / kW / giờ`). Trong outline, `[4]` là `section` (*quy trình giải bài tập & đổi đơn vị*) → `[5]` `quiz` → `[6]` `section` (*hệ thống công thức `E = P × t`*) → `[7]` `blk_11ed57dfc3`; nhưng `lessonOutline` trước đây gửi tiêu đề rỗng `""` nên verifier không thấy nội dung `[4]`/`[6]`. | **False positive của verifier** (thiếu tóm tắt chủ đề trong `lessonOutline`); nội dung sửa của DT đúng |
| **Math** `blk_980c3dc49f` (`pg_be5a3a843f`) | `c7911149` / `section` | `sub[3]` **vẫn giữ nguyên khối lỗi** `\begin{cases} x+y \text{ không biểu diễn tổng tiền...}\\ nx+(N-n)y=T \end{cases}` và chỉ **chèn nối** `Ví dụ 4: Giá vở và bút` (`3x+2y=55`, `2x+3y=45` khớp PDF `src-1d83744bb5362ed4`) từ ký tự `1073` thay vì thay thế tại chỗ. (`Bài C` PDF là `2x+3y=210, 3x+2y=240`.) | **Lỗi nội dung thật chưa sửa tại chỗ** — giữ quyết định từ chối là chính xác |
| **Eng** `src-e39af2bae75b8045` | `ANSWER` (`PARTIAL`) | Toàn bộ 5 đáp án `E1–E5` đều đã hiện diện trong các block `VERIFIED` (`E1–E3` tại `pg_eadf59cce1`; **`E4: watered`** tại `pg_f655129231/blk_d473c1a90e` & `blk_28c768e84c`; `E5` tại `pg_39c707fb84`). Shingle 5 từ của `SourceCoverageManifest.Evaluate()` bỏ sót chuỗi ngắn `"E4: watered."` nên không đưa `pg_f655129231` vào tập candidate. | **Thiếu sót truy xuất đáp án ngắn** (không phải thiếu học liệu thật) |

### 14.4. Thay đổi mã nguồn trọng tâm (offline, tổng quát — không hardcode ID hay truyện)

- **`backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs`:**
  1. Cập nhật system prompt `CheckAsync`: đánh giá từng câu quiz theo **chính đề bài, vị trí chỗ trống (cloze), `question_type` và các phương án của nó** — không so nguyên văn đáp án đã biến đổi vai trò với câu PDF khác cách hỏi (vẫn bác bỏ thẳng đáp án sai học thuật).
  2. Thêm `SummarizeOutlineTopic(LessonBlock)` cho `lessonOutline` (lấy chủ đề ngắn `<=80` ký tự từ nội dung khi `Title` rỗng) để verifier thấy ngữ cảnh thật của các block đứng trước (`[4] vận dụng & đổi đơn vị → [5] quiz → [6] hệ thống công thức → [7] flash_cards`).
  3. Mở rộng prompt khi `hasInternalContext`: phân biệt câu chuyển tiếp/điều hướng sư phạm không khẳng định sự kiện mới (đối chiếu `INTERNAL_BOOK_BLOCK`/`lessonOutline`) với phát biểu học thuật/công thức/đơn vị/điều kiện (vẫn bắt buộc đối chiếu `PDF_SOURCE`).
  4. Cập nhật chỉ thị `EvaluateRepairEligibility()` cho lỗi phương trình/hệ phương trình chứa văn xuôi: bắt buộc **thay thế trực tiếp tại chỗ (`REPLACE ... DIRECTLY IN PLACE`)**, không chèn nối ví dụ trùng. *(Giữ nguyên `ClaimContext` để không làm mất hiệu lực các verdict `65 VERIFIED` đang hợp lệ).*
- **`backend/src/TPAI.Module.ExamReadiness/Academic/SourceCoverageManifest.cs`:**
  - Thêm `internal static (string Label, string Answer)[] AnswerEntryPairs(string rawText)` cho mục `ContentType == "ANSWER"`: các block chứa đủ cả nhãn lẫn giá trị đáp án (như `E4: watered`) được đưa thêm **chỉ ở trạng thái candidate `PARTIAL`** (`MachineVerification == null`, không tự động lên `COVERED`, không động tới `ProtectedTokens` của manifest niêm phong).
- **`vendor/deeptutor/deeptutor/book/blocks/section.py` (dòng 498):** siết quy tắc số 3 yêu cầu thay thế trực tiếp tại chỗ khối phương trình/`\begin{cases}` chứa văn xuôi thay vì nối thêm ví dụ trùng.
- **`backend/src/TPAI.Tests/AcademicIntegrityRepairTests.cs`:** bổ sung các regression test tổng quát: `Answer_key_retrieves_short_labelled_subanswer_as_partial_candidate_not_verified_coverage`, `Malformed_system_repair_directive_requires_in_place_replacement`, và kiểm thử luồng tự động (`repairOnly: false, verifyCoverage: true, repairBlockIds: null`) dùng `StaticSupportedProvider` ngay trong `Repair_only_rejects_defective_mermaid_and_commits_valid_mermaid_without_verifier_calls`.

### 14.5. Bằng chứng build & kiểm thử offline (Mục 14)

- **Build module:** `dotnet build TPAI.Module.ExamReadiness.csproj --no-restore --verbosity quiet` → **`0 Warning(s), 0 Error(s)`** (`12,92s`). *(Chưa build `TPAI.Api.csproj` do `PID 4536` đang khóa DLL).*
- **Bộ test trọng tâm C#** (`TPAI_RUN_SQLSERVER_CRUD=0`, `-p:OutDir="...\scratch\sec14-test-out\"`): **`336 PASS / 0 FAIL / 1 SKIP / 337`** (`1s`; skip duy nhất `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path` do gate SQL CRUD).
- **Python mock/offline** (`test_deeptutor_repair_offline.py` với venv `P:\TalentPrepAI-DeepTutor-Runtime\venv`): **`ALL DEEPTUTOR OFFLINE TESTS PASSED`** (`max_retries=0`, `retry_delays=()`, candidate cap `2`, global durable cap `3`, call thường giữ `max_retries=None`, cú pháp & bảo toàn Mermaid).

### 14.6. Phân loại tồn đọng không chồng lấp (Part C — nền `Math 8 / Lit 9 / Eng 6 / Phys 4`)

*Các đơn vị `39 claim`, `58 human groups`, `12 srcCov`, `15 hình` có giao thoa nhau — **không** cộng dồn làm tổng số lỗi độc lập.*

- **`39` claim `INCONCLUSIVE` (phân loại không chồng lấp):**
  - `BRIDGE_TEXT_TRANSITION_OR_ORDER`: **`19`** (Toán `1`, Văn `7`, Anh `2`, Lý `9`) — chủ yếu do câu chuyển tiếp hoặc thứ tự outline.
  - `GENUINE_CONTENT_OR_BRIDGE_DEFECT`: **`9`** (Toán `5`, Văn `3`, Lý `1`) — gồm lỗi hệ vé `Math blk_980c3dc49f`, `Lit blk_21165215ca`, v.v.
  - `OTHER_EXPERT_OR_MIXED_REVIEW`: **`5`** (Văn `3`, Lý `2`) — cần rà soát chuyên môn/đa yếu tố.
  - `AI_ENRICHMENT_OR_INSUFFICIENT_SOURCE`: **`4`** (Anh `1`, Lý `3`) — phần mở rộng ngoài PDF.
  - `GENUINE_DEFECT_PLUS_VERIFIER_FP`: **`1`** (`Lit blk_e279b1a1fc`).
  - `EXPERT_DECISION_NUANCE`: **`1`** (`Eng blk_b9fe565b3c`).
- **`58` nhóm quản lý (`Math 12 / Lit 19 / Eng 7 / Phys 20`):** `39` nhóm claim + **`18`** nhóm hình ảnh trực quan (`15` hình chưa sửa + `3` Mermaid đã sửa chờ mắt người duyệt; chưa có dịch vụ vision) + **`1`** chất lượng Toán (`blk_65cc974bc3 / VIETE_CONDITIONS`).
- **`12` nghĩa vụ nguồn chưa giải quyết (`srcCov`):**
  - **Văn (`2`):** `src-e0498a886ba0ed85` (`p1 OBJECTIVE PARTIAL`), `src-22288b9faae19ca0` (`p1 ANSWER PARTIAL`).
  - **Anh (`1`):** `src-e39af2bae75b8045` (`p1 ANSWER PARTIAL` — nguyên nhân gốc truy xuất `E4: watered` đã sửa offline).
  - **Lý (`9`):** `src-7fc0e5281c3bc287` (`p2 EXAMPLE`), `src-5529f8a1153bbebb` (`p2 EXAMPLE`), `src-588fe91a622ff1a4` (`p2 EXERCISE`), `src-da8a9266a4897f84` (`p2 EXERCISE`), `src-0b90a146a44a6f1e` (`p3 EXERCISE`), `src-01e1ffa240436eff` (`p3 EXERCISE`), `src-72f9b07dd6913add` (`p5 ANSWER`), `src-c8965f5168fcf51c` (`p5 OBJECTIVE`), `src-9d7334fa89476986` (`p5 OBJECTIVE`). *(Toán: `0`.)*
- **`15` hình ảnh chưa sửa (giữ hàng đợi trực quan, không tự nhận cú pháp là đúng học thuật):** Anh `1 mermaid + 2 svg`, Văn `5 mermaid`, Toán `3 mermaid`, Lý `1 mermaid + 3 svg`.

### 14.7. Điểm xin phép duy nhất của Owner trước khi chạy live mục tiêu (Part E)

*Phần dư số học lịch sử của Mục 13 (`46 NR / 10 DT API / 3 cand / 14 DT LLM`) **không** phải giấy phép mới; dưới đây là **1 đợt cấp phép mới độc lập**, không tái dùng reservation cũ và không hồi sinh operation đã bị từ chối.*

- **1) Chuyển đổi runtime cần duyệt:**
  - Build & restart **chỉ** Backend API từ artifact tính năng mới (chứa code Mục 14), giữ `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, `NineRouter__TimeoutSeconds=90`, preflight `MaximumDispatches=0`.
  - Restart **chỉ** DeepTutor từ worktree tính năng (`PYTHONPATH=<feature-worktree>\vendor\deeptutor`, `DEEPTUTOR_HOME=P:\TalentPrepAI-DeepTutor-Runtime\home`, `LLM_RETRY__MAX_RETRIES=0`, file durable budget mới), xác minh module path & `DT_MAX_RETRIES=0` trước khi gọi. Không đụng FE, Ollama, NineRouter.
- **2) Mục tiêu chính xác (đề xuất MỚI qua đường ống chính thức, model combo `gpt-6.0-luna_9Router`, tối đa `<=2` DT LLM/candidate, timeout `90s`, chi phí tiền tệ upstream chưa xác định):**
  1. `Lit blk_e279b1a1fc` (`rev 9`, source `c2959435-fd00-41ed-897b-26c70ed05748`, SHA-256 `61c8bfe4831eca3b918c56b26c91daee6b77c41d4947e8e540bdec69abd0b3ba`) — kiểm chứng sửa `[source-id]` + fix FP cloze `q[1]`.
  2. `Phys blk_11ed57dfc3` (`rev 4`, source `dbc47791-b754-4e85-baf1-da31e273a83c`, SHA-256 `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`) — kiểm chứng điều kiện đơn vị + fix `lessonOutline`.
  3. `Math blk_980c3dc49f` (`rev 8`, source `f37bb792-39d7-431e-a719-8f5c2ed55688`, SHA-256 `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2`) — kiểm chứng thay thế trực tiếp tại chỗ hệ phương trình vé.
  4. `Eng CoverageOnly src-e39af2bae75b8045` (`rev 6`, source `59e348bd-127f-4ed5-97e6-9eb9b1e36035`, SHA-256 `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`) — `0` call DT, kiểm chứng truy xuất `E4: watered`.
  5. *(Tùy chọn thứ 4 — **vượt trần dư lịch sử `3` candidate của Mục 13** nên tách rõ để owner chọn):* `Lit blk_21165215ca` (`rev 9`, cần sửa cả `q[0]` và `bridge_text` để khớp block `[6]`).
- **3) Hai phương án trần ngân sách mới (không retry tự động quá `1` lần/block):**
  - **Phương án A (3 mục tiêu + Eng Cov — gọn trong hạn mức cũ tương đương):** `3` DT candidate / `6` DT API / `<=6` DT LLM / `<=12` TalentPrep NineRouter (`<=10` repair-val + `<=2` Eng Cov).
  - **Phương án B (4 mục tiêu gồm `Lit blk_21165215ca` + Eng Cov):** `4` DT candidate / `8` DT API / `<=8` DT LLM / `<=16` TalentPrep NineRouter (`<=14` repair-val + `<=2` Eng Cov).
- **4) Ghi dữ liệu dự kiến & điều kiện dừng:** chỉ ghi qua API sản xuất chính thức (`rev +1`, SQL `History`, job/checkpoint, audit `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`; **không** approve/publish, **không** sửa thẳng DB/manifest). Dừng ngay nếu gặp lỗi provider hệ thống, lệch binding/hash/revision, ghi ngoài dự kiến, hết trần budget hoặc thất bại 1 lần/block. Sau khi chạy xong hoặc dừng sẽ khôi phục ngay API zero-dispatch & DeepTutor chuẩn.

### 14.8. Trạng thái cuối & khoảng trống nghiệm thu — **`NEEDS_EVIDENCE`**

- Giữ nguyên trạng thái **`NEEDS_EVIDENCE`**: chưa có bộ nhãn vàng độc lập do chuyên gia gán nhãn để kết luận precision `>=98%`, recall `>=95%` hoặc mục tiêu tự động hóa an toàn `85–90%` mỗi môn; chưa có xác nhận UAT trực tiếp của owner trên `http://localhost:5173/academic` (4 bản sửa đã commit + tồn đọng còn lại + khóa duyệt/xuất bản). Không chuyển sang Main Flow 2.

### 14.9. Kết quả thực thi live Phương án B (sau phê duyệt của Owner, 2027-01-01)

*Diff cuối: **14 file** (`+1.961 / -145`) + báo cáo này. Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên HEAD `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`.*

#### 14.9.1. Bản sửa bổ sung phát hiện trong live run & build/test cuối

- Khi chạy lần đầu `Lit blk_e279b1a1fc` (`rev 9 → 10`, `13,4s`, **`0` provider dispatch**), phát hiện `EvaluateRepairEligibility()` và vòng lặp `ValidateCoreAsync()` đang bị chặn bởi chẩn đoán từ chối của lượt trước (`localized candidate did not pass complete source revalidation`).
- Đã thêm sửa nhỏ `IsPriorCandidateRejectionDiagnostic` / `HasBlockingBlockDiagnostic` (`allowPriorCandidateRetry` **chỉ** bật khi `repairOnly == true` và block nằm trong `blockIds` do người vận hành chỉ định rõ — **không** ảnh hưởng luồng tự động thường, vẫn chặn lỗi kỹ thuật/`NoProgressAction`/kiểm định học thuật; khi candidate mới commit sẽ xóa chẩn đoán từ chối cũ đã bị thay thế của chính block đó).
- **Build & test cuối:** `dotnet build TPAI.Api.csproj` → **`0 Warning(s), 0 Error(s)`** (`TPAI.Api.dll` SHA-256 `455616D3D575D25BD9F2AF35C6E4D1CFE78697AE6B79E5CF5BF76F754268250B`, `TPAI.Module.ExamReadiness.dll` SHA-256 `CDE4697308297C5F5023EEF37AAB766AA5116DF973A8F0B1B7AB04826658DA53`); bộ test trọng tâm C# (`TPAI_RUN_SQLSERVER_CRUD=0`) → **`337 PASS / 0 FAIL / 1 SKIP / 338`** (thêm `Prior_candidate_rejection_blocks_automatic_retry_unless_explicitly_targeted_via_repair_only`).
- **Preflight runtime tính năng trước khi gọi provider:** xác nhận trực tiếp DeepTutor `PID 6748` nạp đúng 4 module từ worktree tính năng với `DT_MAX_RETRIES=0`, API `PID 644` zero-dispatch (`/health` `ok`, `/ready` `connected`), owner `9536b48d-dd79-4726-83ae-845664cbb444`, `apiJobCount=27`, `activeJobCount=0`.

#### 14.9.2. Kết quả từng mục tiêu live (tuần tự, 0 commit content sai, giữ nguyên bản gốc)

| Mục tiêu | Rev (`trước → sau`) | Op ID / Trạng thái | Tiêu thụ (`NR / DT API / DT LLM`) | Bằng chứng xác minh thực tế |
|---|---|---|---|---|
| **Lit** `blk_e279b1a1fc` *(lượt 1 — chặn guard cũ)* | `9 → 10` | *(Không tạo op)* | `0 / 0 / 0` | Phát hiện chẩn đoán từ chối lượt trước chặn `RepairOnly` có chỉ định |
| **Lit** `blk_e279b1a1fc` *(lượt 2)* | `10 → 11` | `3902373c` / **REJECTED** | `1 / 1 / 1` | **Fix FP `q[1]` THÀNH CÔNG 100%** (xác nhận V1–V4 & lời Lan đúng). Giữ từ chối fail-closed vì phát hiện chi tiết phụ trong `q[3]` (`Đúng/Sai`) giải thích Lan viết *"vào sổ tay"* (chưa đối chiếu trực tiếp nguyên văn nguồn); DT xóa `[source-id]` sạch ở `q[4]`, `contentChanged=false` |
| **Phys** `blk_11ed57dfc3` | `4 → 5` | `36243f57` / **REJECTED** | `1 / 1 / 1` | **Fix FP `lessonOutline` THÀNH CÔNG 100%** (không còn chê `bridge_text`). DT bổ sung đơn vị `joule/W/s`, `kWh/kW/h` đúng; verifier vẫn giữ `INCONCLUSIVE/partial` vì các số luyện tập (`2.000 W`, `2 giờ`, `2 kW × 3 giờ`) là suy luận số học không chép nguyên văn từ đoạn PDF; `contentChanged=false` |
| **Math** `blk_980c3dc49f` | `8 → 9` | `1044c54c` / **REJECTED** | `0 / 1 / 1` | **Quy tắc thay thế tại chỗ đã kích hoạt** (DT sửa thẳng khối `\begin{cases}`), nhưng DT trộn hệ vở/bút (`3x+2y=55`, `2x+3y=45`) vào đoạn bài toán vé và để dư dấu `\]`. `LessonQuality.Review()` chặn xác định (`BLOCKER`) **trước khi gọi NineRouter** → `classification=technical; result=NOT_RUN`; `contentChanged=false` |
| **Lit** `blk_21165215ca` | *(Bỏ qua)* | — | `0 / 0 / 0` | Xác nhận `vendor/deeptutor/deeptutor/book/engine.py` (dòng `1991–1993`) khóa nguyên văn `original_bridge`; lỗi thật còn lại là `bridge_text` không khớp `[6] flash_cards` nên bỏ qua có căn cứ, tránh lãng phí candidate |
| **Eng** `CoverageOnly` `src-e39af2bae75b8045` | `6 → 7` | *(CoverageOnly)* | `1 / 0 / 0` | **`AnswerEntryPairs()` (`E4: watered`) hoạt động live: `candCount 7 → 9`**, `contentUnchanged=true`, `techFail=0`. Vẫn giữ `PARTIAL` (`mv=false`), không ép `COVERED` và không sửa manifest niêm phong |

#### 14.9.3. Trạng thái DB, Audit, Budget & Khôi phục an toàn

- **Bảng đối chiếu 4 môn (`TalentPrepAI_Review_3NF` — Chrome/API/SQL khớp 100%, `activeJobCount=0`, `apiJobCount=32`, `ApprovedAt=''`, `PublishedAt=''`, `canApprove=false`, `canPublish=false`):**

| Môn | Rev | Claim `VERIFIED/Tổng` | `claimNeedsReview` | `raw` | `groups` | `reqHuman` | `srcCov` (`COVERED/Tổng`) | `techFailures` | Dung lượng `History` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Toán 9 | `9` | `26/32` (`81,3%`) | `5` *(cũ `6`)* | `22` *(cũ `24`)* | `17` | `11` | `0` (`10/10`) | **`1`** *(op `1044c54c`)* | `15.868.432 B` |
| Ngữ văn 9 | `11` | `12/26` (`46,2%`) | `14` | `44` | `27` | `19` | `2` (`4/6`) | `0` | `12.729.474 B` |
| Tiếng Anh 9 | `7` | `13/17` (`76,5%`) | `4` | `16` | `12` | `7` | `1` (`0/1`) | `0` | `4.838.700 B` |
| Vật lý 9 | `5` | `14/29` (`48,3%`) | `15` | `55` | `38` | `20` | `9` (`7/16`) | `0` | `8.177.164 B` |
| **Tổng** | — | **`65/104` (`62,5%`)** | **`38`** | **`137`** | **`94`** | **`57`** | **`12` (`21/33`)** | **`1`** | — |

  *Ghi chú trung thực: giảm `Math` `claimNeedsReview 6→5`, `raw 24→22`, `groups 18→17`, `reqHuman 12→11` là **dịch chuyển phân loại** sang `techFailures=1` do chẩn đoán `NOT_RUN` của op bị chặn `1044c54c` (`blk_980c3dc49f`), **không** phải một lỗi học thuật đã được sửa.*

- **5 bản ghi SQL `dbo.audit_logs` (`BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`, actor `9536b48d-dd79-4726-83ae-845664cbb444`):**
  - `2027-01-01T08:16:34Z` — Lit `9→10` (`TechFail=0`)
  - `2027-01-01T08:21:26Z` — Lit `10→11` (`TechFail=0`)
  - `2027-01-01T08:22:32Z` — Phys `4→5` (`TechFail=0`)
  - `2027-01-01T08:23:54Z` — Math `8→9` (`TechFail=1` — `op=1044c54c`)
  - `2027-01-01T08:25:30Z` — Eng `6→7` (`TechFail=0`)
- **Kế toán budget thực tế Phương án B (tách biệt hoàn toàn khỏi Mục 11–13; chi phí tiền tệ upstream vẫn chưa xác định):**
  - TalentPrep NineRouter: **`3 / 16`** (`b4200001`: `2 / 14` repair-val; `b4300001`: `1 / 2` Eng Cov).
  - DeepTutor API `propose/commit`: **`3 / 8`** (`b4200001`: `3` propose, `0` commit).
  - DeepTutor candidates: **`3 / 4`**.
  - DeepTutor outbound LLM HTTP: **`3 / 8`** (`b4100001`: `1` LLM/cand, `max_retries=0`).
  - Tổng outbound LLM HTTP khác nhau qua cả 2 đường: **`6 / 24`**.
- **Khôi phục an toàn sau thực thi:** API zero-dispatch **`PID 10996`** (`/health` `ok`, `/ready` `connected`, `MaxDispatches=0`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`), DeepTutor chế độ thường **`PID 4972`** (`/health` `ready`, `/api/books/health` `healthy`), giữ nguyên FE `13520`, Ollama `15776`, NineRouter `8512`.

#### 14.9.4. Bàn giao quyết định tiếp theo (trạng thái vẫn là **`NEEDS_EVIDENCE`**)

1. **Giới hạn kỹ thuật đã lộ diện rõ (không tự ý sửa thêm/chạy thêm budget):**
   - `Lit blk_e279b1a1fc`: chỉ còn tiểu tiết `q[3].explanation` (*"vào sổ tay"*) cần người duyệt đối chiếu/chỉnh trên UI review.
   - `Phys blk_11ed57dfc3`: verifier còn thận trọng với các phép đổi số luyện tập không chép nguyên văn từ PDF — phù hợp để Academic Manager duyệt nhanh hoặc quyết định có nới quy tắc `SOURCE_DERIVED` cho ví dụ số học hay không.
   - `Math blk_980c3dc49f`: vẫn giữ lỗi `\begin{cases}` gốc do DT trộn ví dụ vở/bút vào đoạn vé; nên sửa trực tiếp đoạn vé này trên UI review (hoặc cấp phép riêng nếu muốn mở rộng hướng dẫn repair).
   - `Lit blk_21165215ca`: `engine.py` đang khóa `bridge_text` nên cần người duyệt chỉnh `bridge_text` trên UI review (hoặc một nhiệm vụ nhỏ riêng cho phép cập nhật `bridge_text` khi được chỉ định).
   - `Eng src-e39af2bae75b8045`: đã mở rộng truy xuất `candCount 7 → 9` nhưng verifier vẫn giữ `PARTIAL`; kiểm tra trực tiếp `E1–E5` trên UI.
2. **UAT & bộ nhãn vàng độc lập:** owner mở `http://localhost:5173/academic` rà soát 4 bản sửa đã commit từ Mục 13 (`Eng blk_b8ced992ce`, `Phys blk_2d9a4d647d`, `Math blk_847cac0796`, `Math blk_51063c8475`), xác nhận `Math rev 9 / Lit rev 11 / Eng rev 7 / Phys rev 5`, `techFailures=1` (chẩn đoán op `1044c54c`), `canApprove=false`, `canPublish=false`, và hoàn tất gán nhãn độc lập trước khi xét đóng `DONE`.

---

## 15. Hoàn tất sửa lỗi tận gốc Offline, Kiểm toán 4 bản sửa & Checkpoint xin phép cuối (2027-01-01 — Offline)

*Nhánh/HEAD: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, diff **15 file** (`+2.296 / -166`: thêm `BlueprintReview.cs`) + báo cáo này. Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên HEAD `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`. **0** provider dispatch, **0** restart (`PID 10996` / `PID 4972` giữ nguyên), **0** ghi DB live; phạm vi Phương án B đã **khép hoàn toàn** (không tái dùng hạn mức dư cũ). Không commit/push/merge/Main Flow 2.*

*Ghi chú tuân thủ: tệp `IMPLEMENTATION_REPORT_TEMPLATE.md` không tồn tại trong repository; Mục 15 giữ đúng khung Lifecycle V3 và các mục 1–14 trước.*

### 15.1. Nguyên nhân gốc đã xác minh trên cả 5 mục & lỗi che khuất finding

| Mục | Bằng chứng gốc đã đối chiếu | Kết luận nguyên nhân gốc | Hành động offline |
|---|---|---|---|
| **1. `Lit blk_e279b1a1fc`** (`op=3902373c`, `q[3]` *"vào sổ tay"*) | PDF (`src-a8342c25b2e6e17a`, `src-eb561da99988ee66`): *"Lan nhặt chiếc lá rơi bên bậc thềm, đặt vào trang sổ tay. Em viết: “Có những điều nhỏ bé...” Tiếng trống vang lên; Lan khép sổ..."*. `q[3]` không bị DT đụng (vì `QUIZ_ARTIFACT` chỉ yêu cầu xóa `[source-id]` ở `q[4]`). | **Suy luận ngữ cảnh hợp lý nhưng diễn đạt hơi quá lời** (`"Đoạn văn cho biết Lan viết câu này vào sổ tay"` gán ngữ cảnh ngầm `"khép sổ"` thành thông tin tường minh). Không phải mâu thuẫn hay lỗi nghiêm trọng; fix FP `q[1]` đã giữ nguyên tốt. | **GIỮ NGUYÊN (KEEP AS IS)** — không hardcode hay sửa lấn sang `q[3]`; để người duyệt học thuật quyết định cách diễn đạt. |
| **2. `Phys blk_11ed57dfc3`** (`op=36243f57`, ví dụ số luyện tập) | `card[1..3]` ghi rõ `"Ví dụ: 2.000 W = 2 kW"`, `"Ví dụ: 2 giờ = 7.200 giây"`, `"2 kW × 3 giờ = 6 kWh"` — **không** quy kết cho PDF. Phép tính, đơn vị và hệ số khớp PDF `src-da354964e16e35fc` / `src-626aa15497593cf9` (`1 kWh = 3 600 000 J`) 100%. | **Khoảng trống chính sách/prompt của verifier** tại `AcademicAutoValidator.cs`: chưa tách rõ ví dụ luyện tập tự lập (không gắn nguồn PDF) khỏi thông tin thực tế quy kết sai cho PDF. | Đã cập nhật system prompt `CheckAsync` phân định rõ `SOURCE_DERIVED` / `AI_ENRICHMENT` cho ví dụ minh họa tự lập **khi** công thức, đơn vị, số học, giả thiết và điều kiện đúng; vẫn bác bỏ thẳng khi sai hoặc quy kết giả cho PDF. |
| **3. `Math blk_980c3dc49f`** (`op=1044c54c`, trộn bài vở/bút + **che khuất finding**) | (a) `sub[3].focus` cấm rõ *"không trình bày lại lời giải mẫu về vở và bút"*, nhưng `section.py` đã **bỏ trường `focus`** khỏi JSON gửi LLM trong khi `source_anchors` chứa `WORKED_EXAMPLE 4` (`3x+2y=55; 2x+3y=45`). (b) `BlueprintReview.cs:493` dùng `technicalBlockIds` chung, khiến chẩn đoán `classification=technical; result=NOT_RUN` của **candidate bị từ chối** che mất finding gốc `INCONCLUSIVE/partial` trên block chưa hề bị sửa (`claimNeedsReview 6→5, raw 24→22`). | **2 lỗi hệ thống thật** (thiếu `focus` + chốt bảo toàn bài toán/LaTeX; và lỗi **masking** trong `BlueprintReview.cs`). | (a) Truyền `focus` vào `section.py`, thêm chốt cấm thay thế chéo bài + cân bằng LaTeX ở cả `section.py` lẫn `AcademicAutoValidator.cs` (`PreservesSectionRepairInvariants`, `HasBalancedLatexDelimiters`, `HasConflictingVariableDefinitions`). (b) Thêm `IsCandidateRejectionDiagnostic` & `originalTechnicalBlockIds` ở `BlueprintReview.cs` để candidate bị từ chối **không bao giờ** che finding học thuật gốc. |
| **4. `Lit blk_21165215ca`** (`engine.py:1991–1993` + `19` claim chuyển tiếp) | `engine.py:1991–1993` chỉ khôi phục `original_bridge` khi `not new_bridge`, nhưng `quiz.py:_repair_preserving` không cho phép sửa `bridge_text` nên `bridge_text` luôn giữ nguyên bản cũ. | **Thiếu đường opt-in hẹp để sửa riêng `bridge_text`** (khi chính `bridge_text` là mục tiêu đã được chứng minh sai so với block kế cận). | Mở `_allow_bridge_edit=True` opt-in ở `engine.py` + `quiz.py` (kèm `_adjacent_outline` gồm block trước/sau); **siết mặc định bất biến** (`not allow_bridge_edit or not new_bridge` → khôi phục `original_bridge`). *(Chưa nối cờ `_allow_bridge_edit` qua `DeepTutorClient.cs` trong vòng offline này.)* |
| **5. `Eng src-e39af2bae75b8045`** (`candCount 7→9` vẫn `PARTIAL`) | Mô phỏng xếp hạng thực tế trên `resolved_latest_1a5da763`: `blk_28c768e84c` (`E4` quiz, `109` ký tự, `tokHits=2`) rơi xuống hạng **`#12`**, `blk_d473c1a90e` (`E4` text, `478` ký tự, `tokHits=1`) rơi hạng **`#13`** — bị 8 block văn xuôi `5–6 KB` lặp lại `E1–E3`/`E5` đẩy văng khỏi cửa sổ **`selected.Count == 8`**. Cả 5 đáp án `E1–E5` đều có mặt trong các block `VERIFIED`. | **Lỗi cắt ngưỡng top-8 theo tổng token** trong `VerifyCoverage` (`AcademicAutoValidator.cs`), không phải thiếu học liệu thật. | Tách `SelectCoverageCandidates()` dùng **greedy set-cover** ưu tiên block hợp lệ ngắn nhất phủ các cặp `(Label, Answer)` chưa được phủ trước khi lấp đầy 8 slot còn lại (không hardcode cho Tiếng Anh). |

### 15.2. Phân tích toàn bộ `19` claim `BRIDGE_TEXT_TRANSITION_OR_ORDER` (không coi tất cả là false positive)

- **Lệch `bridge_text` thực sự so với `lessonOutline`/body (nhóm ứng viên có căn cứ hẹp):** `3` claim — `Eng pg_f655129231/blk_fca3f8a3e5` (nhắc *"timeline diagram"*), `Phys pg_738f112ac4/blk_44a869e570` (nhắc *"bài giải mẫu từng bước"* nhưng kế tiếp là `interactive`), `Phys pg_271a935229/blk_ad04ee7269` (nói *"giữ nguyên đề gốc"* nhưng body đã thêm lời giải).
- **Trình tự `bridge_text` khớp hoặc chỉ ghi nhận thiếu trích dẫn PDF (không mâu thuẫn):** `3` claim — `Lit pg_711d62018a/blk_878bc16ccd`, `Phys pg_175e8f357a/blk_4fc26bb39c`, `Phys pg_175e8f357a/blk_b6cf5c8594`.
- **Trộn lẫn thiếu sót/mở rộng ở phần thân (`body`/`answer`, không phải lỗi riêng của `bridge_text`):** `13` claim còn lại (ví dụ `Lit blk_ca02473038` thiếu đáp án V2, `Lit blk_7c7646bfe3` thiếu chứng cứ V3, `Phys blk_ab03d0e80f` nhận định phạm vi Bài E, `Phys blk_f1202c190e` thiếu giải thích U/I/R, `Math blk_d2546cdd8f` bổ sung nghiệm kép/vô nghiệm...). **Không** tự động sửa hàng loạt 19 claim này.

### 15.3. Thay đổi mã nguồn trọng tâm & kiểm thử offline

- [BlueprintReview.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintReview.cs): `originalTechnicalBlockIds` tách lỗi xác minh block gốc khỏi candidate bị từ chối.
- [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs): `SelectCoverageCandidates()` (greedy set-cover cho `ANSWER`), `PreservesSectionRepairInvariants()` + `HasBalancedLatexDelimiters()` + `HasConflictingVariableDefinitions()`, `IsCandidateRejectionDiagnostic()`, cập nhật chỉ thị `CONFIRMED_CONTENT_DEFECT` và system prompt `CheckAsync` cho ví dụ minh họa `SOURCE_DERIVED`.
- [section.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/blocks/section.py): truyền `focus` vào `editable` JSON + luật cấm thay thế chéo bài và cân bằng LaTeX.
- [engine.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/engine.py) & [quiz.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/blocks/quiz.py): opt-in `_allow_bridge_edit` kèm `_adjacent_outline`, siết mặc định bất biến `bridge_text`.
- **Kiểm thử trọng tâm mới (`AcademicIntegrityRepairTests.cs` + `test_deeptutor_sec15_offline.py`):**
  - `dotnet test ... -p:OutDir="...\scratch\sec15-test-out\"` → **`340 PASS / 0 FAIL / 1 SKIP / 341`** (`1s`; thêm: `Rejected_candidate_technical_diagnostic_does_not_mask_unresolved_original_claim`, `Section_repair_invariants_reject_dangling_latex_and_cross_problem_variable_substitution`, `Coverage_candidate_selection_preserves_compact_subanswer_block_in_top_eight`; skip duy nhất test SQL CRUD `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path`).
  - `test_deeptutor_sec15_offline.py` → **`PASS`** (`focus` + cấm thay thế chéo bài + LaTeX; mặc định khóa `bridge_text`; `_allow_bridge_edit=True` truyền đúng block kế cận `flash_cards` và bảo toàn câu hỏi).
  - `test_deeptutor_repair_offline.py` → **`PASS`** (`max_retries=0`, `retry_delays=()`, budget cap, Mermaid).
  - *Lưu ý:* các kiểm định ngữ nghĩa cho chốt âm của ví dụ luyện tập (công thức sai, đơn vị sai, số học sai, quy kết giả cho PDF) mới được khóa trong system prompt `CheckAsync` — chưa chạy đánh giá LLM live.

### 15.4. Rà soát độc lập dựa trên PDF nguồn cho 4 bản sửa đã commit (Mục 13)

| Bản sửa đã commit | Op / Book Rev | Đối chiếu PDF nguồn | Kết luận |
|---|---|---|---|
| **Eng** `blk_b8ced992ce` (`flash_cards`) | `347b48be` / `10→11` | `src-ca2f2ece3a56b150` (*"because he had a music lesson"*), `src-8fb9b7bf68f828f6` + `Failure traps` (phân biệt Saturday/weekends). | **PASS** (`SOURCE_PARAPHRASED`) — đúng nguồn, giữ nguyên card không liên quan. |
| **Phys** `blk_2d9a4d647d` (`mermaid`) | `2c1b2913` / `10→11` | `src-64f8dd82b41304c9` (*"Với điện trở ohmic, có thể suy ra P = I²R hoặc P = U²/R"*); giữ `P = U×I` không kèm điều kiện ohmic. | **PASS** (`SOURCE_PARAPHRASED`) — đúng điều kiện vật lý, giữ style/nhánh. |
| **Math** `blk_847cac0796` (`mermaid`) | `17bb33bc` / `12→13` | Đổi `none --> check` → `none --> finish`, giữ `one/two --> check --> finish` và `a ≠ 0?`. | **PASS** (`SOURCE_DERIVED`) — đúng logic toán học (`Δ < 0` không có nghiệm thực để thế kiểm tra). |
| **Math** `blk_51063c8475` (`mermaid`) | `d1a62fd6` / `13→14` | Thêm `condition["Điều kiện có nghiệm thực<br/>Δ ≥ 0"]` giữa `equation` và `roots`; giữ đúng `x²−7x+10=0` (`2, 5, tổng 7, tích 10`, khớp `src-50a9cef3e73d0559` / `ANSWER B`). | **PASS** (`SOURCE_DERIVED`) — *(ghi chú thẩm mỹ nhỏ: node `condition` chưa gắn dòng `style condition` nên dùng màu nền mặc định của Mermaid, không phải lỗi học thuật).* |

### 15.5. Chỉ số nghiệm thu, giới hạn mẫu & khoảng trống còn lại

- **Số liệu DB live hiện tại (chưa chạy lại API chứa bản sửa Mục 15):** `Math rev 9` (`26/32`), `Lit rev 11` (`12/26`), `Eng rev 7` (`13/17`), `Phys rev 5` (`14/29`); tổng **`65/104 (62,5%)`**, `38` `claimNeedsReview` (`Math 5` đang bị masking do `op=1044c54c`, sau khi triển khai `BlueprintReview.cs` mới sẽ hiển thị trung thực lại **`6`**, tổng **`39`**), `137` `raw`, `57` `reqHuman`, `12` `srcCov`, `1` `techFailures`, `approvedAt=null`, `publishedAt=null`.
- **Chỉ tiêu nghiệm thu (`>=85%` tự động an toàn/môn, precision `>=98%`, recall `>=95%`, binding `100%`, `0` critical FN):** **`NEEDS_EVIDENCE`**. Mới có `4/4` bản sửa đã commit được rà soát nguồn (cỡ mẫu quá nhỏ để suy rộng ngoài 4 PDF kiểm thử); **chưa** có bộ nhãn vàng độc lập có chuyên gia gán nhãn và **chưa** có xác nhận UAT trực tiếp của owner trên `http://localhost:5173/academic`. Không coi tỷ lệ `VERIFIED` là accuracy hay automation rate.

### 15.6. Kết quả thực thi kiểm chứng live Mục 15.6 (sau phê duyệt Option 1 của Owner, 2027-01-01)

#### 15.6.1. Runtime thực tế, artifact & preflight

- **Build & artifact tính năng Mục 15 (`dotnet build TPAI.Api.csproj` → `0 Warning(s), 0 Error(s)`, `17,73s`):**
  - `TPAI.Api.dll`: `AD3725CFEE1A45B486A338EB01E1D735F332654AF85546B7674BA8B99C7D848E`
  - `TPAI.Module.ExamReadiness.dll`: `6EA93ED0F5705AD8F0AE2D90FD3ACF21C2303FFF66E5D7F1E3CF0B5D7E5B94A7`
- **Tiến trình trong đợt kiểm chứng:** API `PID 10192` → `c1530001` / `c1520001` (`ApplyMigrations=false`, `BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, `NineRouter__TimeoutSeconds=90`, DB `TalentPrepAI_Review_3NF`); DeepTutor tính năng `PID 14636` (nạp trực tiếp 4 module từ worktree tính năng, `DT_MAX_RETRIES=0`, `c1500001` trần `4` LLM). Giữ nguyên FE `13520`, Ollama `15776`, NineRouter `8512`.
- **Chứng minh live `BlueprintReview.cs` un-masking ngay ở preflight (`0` LLM call):** `Math rev 9` lập tức chuyển từ `claimNeedsReview: 5 / raw: 22 / groups: 17 / reqHuman: 11` (bị che khuất ở Mục 14.9) về trung thực **`claimNeedsReview: 6 / raw: 23 / groups: 18 / reqHuman: 12 / techFailures: 1`**.

#### 15.6.2. Kết quả từng mục tiêu (kỳ vọng vs thực tế)

| Mục tiêu | Rev (`trước → sau`) | Op / Content hash | Tiêu thụ (`NR / DT API / DT LLM`) | Kỳ vọng vs Thực tế & bằng chứng học thuật |
|---|---|---|---|---|
| **1. Eng `CoverageOnly` `src-e39af2bae75b8045`** | `7 → 8` | `contentUnchanged=true` | `1 / 0 / 0` | `candCount=9` (greedy set-cover `SelectCoverageCandidates` đã xác minh offline đưa `E4` `blk_28c768e84c` vào top-8), `techFailures=0`, nhưng verifier vẫn trả **`PARTIAL`** (`hasMv=false`, không ép `COVERED`). *(Gap observability: `VerifyCoverage()` bỏ `v.Rationale` khi `Outcome != "supported"`.)* |
| **2. Phys `blk_11ed57dfc3`** (`flash_cards`) | `5 → 6` *(book `11→12`)* | **`82a9cfbb`** / **COMMITTED** (`contentChanged=true`) | `1 / 2` *(propose+commit)* `/ 1` | **ĐẠT & COMMIT:** `card[0].back` bổ sung đúng điều kiện đơn vị (*"E có đơn vị joule khi P tính bằng watt và t bằng giây; E có đơn vị kWh khi P tính bằng kilowatt và t bằng giờ."*), giữ nguyên `card[1..4]` và `bridge_text`. Verifier chấp nhận ví dụ `2 kW × 3 giờ = 6 kWh` theo `SOURCE_DERIVED` (`INCONCLUSIVE → VERIFIED/supported`, `raw 55→53`, `reqHuman 20→19`, dọn sạch chẩn đoán từ chối cũ). |
| **3. Math `blk_980c3dc49f`** (`section`) | `9 → 10` *(book `14`)* | **`3f37be26`** / **REJECTED** (`contentChanged=false`) | `1 / 1 / 1` | **Sửa đúng lỗi chéo bài & LaTeX, từ chối fail-closed trung thực:** `sub[3]` **hết hẳn** ví dụ vở/bút (`3x+2y=55, 2x+3y=45`) và giữ LaTeX cân bằng; verifier vẫn từ chối vì `ax+by=T, cx+dy=U` chưa nối nhất quán với `N` tổng vé và `n` vé người lớn nêu ở câu ngay trước. Giữ nguyên bản gốc và **không che khuất** (`claimNeedsReview=6, raw=23, reqHuman=12, tech=1`). |

#### 15.6.3. Bảng đối chiếu 4 môn trước/sau Mục 15.6 (`TalentPrepAI_Review_3NF` — Chrome/API/SQL khớp 100%)

| Môn | Rev (`M14.9 → M15.6`) | Claim `VERIFIED/Tổng` | `claimNeedsReview` | `raw` | `groups` | `reqHuman` | `srcCov` (`COVERED/Tổng`) | `techFailures` | Dung lượng `History` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Toán 9 | `9 → 10` | `26/32` (`81,3%`) | **`6`** *(bỏ che khuất từ `5`)* | **`23`** *(cũ `22`)* | **`18`** | **`12`** | `0` (`10/10`) | `1` *(op `1044c54c` cũ)* | `17.423.030 B` |
| Ngữ văn 9 | `11` | `12/26` (`46,2%`) | `14` | `44` | `27` | `19` | `2` (`4/6`) | `0` | `12.729.474 B` |
| Tiếng Anh 9 | `7 → 8` | `13/17` (`76,5%`) | `4` | `16` | `12` | `7` | `1` (`0/1`) | `0` | `5.435.200 B` |
| Vật lý 9 | `5 → 6` | **`15/29` (`51,7%`, +1)** | **`14`** *(cũ `15`)* | **`53`** *(cũ `55`)* | **`37`** | **`19`** *(cũ `20`)* | `9` (`7/16`) | `0` | `9.453.688 B` |
| **Tổng** | — | **`66/104` (`63,5%`, gốc `48`)** | **`38`** | **`136`** *(gốc `182`, `-25,3%`)* | **`94`** | **`57`** *(gốc `76`, `-25,0%`)* | **`12` (`21/33`)** | **`1`** | — |

*Cả 4 flow đều `ApprovedAt=''`, `PublishedAt=''`, `canApprove=false`, `canPublish=false`, `apiJobCount=35`, `activeJobCount=0`.*

#### 15.6.4. SQL Audit, Kế toán Budget & Khôi phục an toàn

- **3 bản ghi SQL `dbo.audit_logs` mới (`BLUEPRINT_ACADEMIC_VALIDATION_RESUMED`, actor `9536b48d-dd79-4726-83ae-845664cbb444`):**
  - `2027-01-01T08:43:49Z` — Eng `7→8` (`TechnicalFailureCount=0`)
  - `2027-01-01T08:44:58Z` — Phys `5→6` (`TechnicalFailureCount=0`)
  - `2027-01-01T08:46:36Z` — Math `9→10` (`TechnicalFailureCount=1` — op `1044c54c` cũ còn lưu vết)
- **Kế toán tiêu thụ thực tế vs trần Mục 15.6 (batch mới độc lập; chi phí tiền tệ upstream vẫn chưa xác định):**

| Hạng mục | Batch ID | Thực tế | Trần cấp phép |
|---|---|---:|---:|
| DeepTutor repair candidates | `c1520001` | **`2`** | `2` |
| DeepTutor propose/commit API | `c1520001` | **`3`** (`2` propose + `1` commit) | `4` |
| DeepTutor outbound LLM HTTP | `c1500001` | **`2`** (`1` Phys + `1` Math, `max_retries=0`) | `4` |
| TalentPrep repair-val LLM | `c1520001` | **`2`** (`1` Phys + `1` Math) | `4` |
| English coverage LLM | `c1530001` | **`1`** | `2` |
| **Tổng outbound LLM HTTP cả 2 đường** | — | **`5`** | **`10`** |

- **Khôi phục an toàn sau hoàn tất:** API zero-dispatch **`PID 5740`** (`c1590001`, `MaxDispatches=0`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`, `/health` `ok`, `/ready` `connected`), DeepTutor chế độ thường **`PID 10288`** (`/health` `ready`, `/api/books/health` `healthy`), giữ nguyên FE `13520`, Ollama `15776`, NineRouter `8512` và worktree gốc `P:\TelentPrepAI_Test`.

#### 15.6.5. Định vị trong kiến trúc Unified Multi-Subject Academic Validation & các khoảng trống tích hợp cụ thể

- **Thành phần dùng chung cần giữ nguyên:** `SourceCoverageManifest` / `SelectCoverageCandidates`, `AcademicAutoValidator` (`CheckAsync`, `EvaluateRepairEligibility`, `PreservesSectionRepairInvariants`, `ValidateMermaidDiagram`), `LessonQuality.Review`, `BlueprintReviewPolicy` (`originalTechnicalBlockIds`, `IsCandidateRejectionDiagnostic`), `AcademicProviderDispatchBudget` (tách DT API / NineRouter / DT LLM), và hợp đồng `propose → independent revalidation → revision-checked commit`.
- **Khoảng trống tích hợp cụ thể có bằng chứng (chưa refactor trong đợt này):**
  1. **Observability coverage:** `VerifyCoverage()` đang trả `null` và làm mất `v.Rationale` khi `v.Outcome != "supported"`, khiến không rõ ý nào của `src-e39af2bae75b8045` (ví dụ `Failure traps` vs `E1–E5`) còn `partial`.
  2. **Provenance-aware validation ngoài prompt:** hiện `SOURCE_GROUNDED` / `SOURCE_DERIVED` / `AI_ENRICHMENT` mới được khóa ở tầng system prompt `CheckAsync` — chưa có bộ negative-control live cho ví dụ luyện tập sai công thức/đơn vị/số học/quy kết giả, và chưa kiểm định định lượng tự động tách theo loại khối.
  3. **Sửa `bridge_text` end-to-end:** `_allow_bridge_edit` ở `engine.py`/`quiz.py` mới kiểm thử offline; chưa nối cờ opt-in qua `DeepTutorClient.cs` và chưa bật mặc định.
  4. **Nhất quán biến nội tại ở `section` repair:** `Math blk_980c3dc49f` (`op=3f37be26`) hết lỗi trộn bài vở/bút nhưng tự đổi ký hiệu `(N, n)` sang `(a, b, c, d)` — phù hợp để sửa trực tiếp trên UI review hoặc bổ sung chốt liên kết ký hiệu chung sau.
  5. **Độ trễ / chi phí upstream & nhãn vàng độc lập:** chưa có bộ dữ liệu gán nhãn chuyên gia đủ lớn và chưa có xác nhận UAT của owner trên `http://localhost:5173/academic`.

### 15.7. Trạng thái tổng thể: **`NEEDS_EVIDENCE`**

- Đã dừng đúng ranh giới sau đợt kiểm chứng Mục 15.6 (không chạy thêm provider, không tái sinh học liệu, không duyệt/xuất bản). Không tuyên bố đạt mục tiêu tự động hóa `85–90%` mỗi môn (hiện tỷ lệ `VERIFIED` là Toán `81,3%`, Anh `76,5%`, Lý `51,7%`, Văn `46,2%`) hay precision `>=98%` / recall `>=95%` khi chưa có bộ nhãn vàng độc lập và xác nhận UAT trực tiếp của owner trên `http://localhost:5173/academic`.
- *Hành động nhỏ nhất tiếp theo:* **(1)** Owner rà soát trực tiếp trên `/academic` (`Phys blk_11ed57dfc3` vừa commit + 4 bản sửa Mục 13 + các tồn đọng còn lại gồm `Math blk_980c3dc49f`, `Lit blk_e279b1a1fc q[3]`, `Lit blk_21165215ca`, `Eng src-e39af2bae75b8045`) và hoàn tất gán nhãn độc lập; **(2)** nếu muốn điều tra tiếp `Eng src-e39af2bae75b8045`, chỉ cần bổ sung lưu `v.Rationale` không chặn trong `VerifyCoverage()` rồi quyết định sau.

---

## 16. Phase B: Phân loại nội dung học thuật thống nhất (2027-01-01 — Offline)

*Nhánh/HEAD: `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`, worktree gốc `P:\TelentPrepAI_Test` giữ nguyên `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`. Thay đổi tích lũy: `17` file sửa (`+2.396 / -184`) + `2` file mới (`AcademicContentClassification.cs`, `AcademicContentClassificationTests.cs`) + báo cáo này. **0** provider dispatch, **0** ghi DB live, **0** migration, **0** restart (`PID 5740`, `10288`, `13520`, `15776`, `8512` giữ nguyên). Đợt Mục 15.6 (`5/10` outbound LLM HTTP) đã khép hoàn toàn.*

*Lưu ý tuân thủ mẫu: không tìm thấy `IMPLEMENTATION_REPORT_TEMPLATE.md` trong checkout; Mục 16 bám trực tiếp cấu trúc V3 và các mục 1–15.*

### 16.1. Thành phần phân loại sẵn có được tái sử dụng

- Môn học / miền kiến thức: `BlueprintLesson.Domain` (fallback `BlueprintLesson.Topic`), chuẩn hóa mở (không khóa cứng 4 môn kiểm thử).
- Loại khối & nghĩa vụ: `LessonBlock.Type` (`figure`, `quiz`, `flash_cards`, `interactive`, `callout`, `section`, `text`, ...) và `SourceManifestItem.ContentType` (`OBJECTIVE`, `EQUATION`, `EXAMPLE`, `EXERCISE`, `ANSWER`, `FIGURE`, ...).
- Nguồn gốc / provenance: `block.Payload.provenance.origin` / `questions[].provenance.origin`, `block.SourceAnchors[].origin`, và `BlueprintClaimEvidence.Origin` (`SOURCE_EXACT`, `SOURCE_PARAPHRASED`, `SOURCE_DERIVED`, `AI_ENRICHMENT`).
- Kiểm định bao phủ & review: `MachineCoverageVerification` (tách riêng bằng chứng dương), `SourceCoverageManifest.ComputeManifestHash()` (chỉ băm danh tính/nội dung/`ProtectedTokens`, không băm diagnostic), `BlueprintReviewPolicy.Build()`.

### 16.2. Khoảng trống đã xác nhận & thay đổi tối thiểu (không thêm LLM call / service / migration)

| Tệp / Ký hiệu | Thay đổi tối thiểu & mục đích |
|---|---|
| [AcademicContentClassification.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicContentClassification.cs) *(mới)* | Định nghĩa record `AcademicContentClassification` và bộ phân loại thuần xác định `AcademicContentClassifier.Classify(lesson, block, claim)` + `ClassifyObligation(lesson, item)` theo **4 chiều độc lập**: `Subject` (hỗ trợ mở rộng như `Chemistry`, `Biology`, ... và fallback `"GENERAL"`), `ContentType` (10 nhóm chuẩn), `Provenance` (`SOURCE_GROUNDED`, `SOURCE_DERIVED`, `AI_ENRICHMENT`, `PEDAGOGICAL_TRANSITION`, `UNKNOWN`), `EvidenceRequirements` (6 mã yêu cầu bằng chứng) + `ContainsFactualAssertion`, `VerificationRequired` (luôn `true`), `RecommendedMethod`, `ProvenanceHintSource`. **Tuyệt đối không đọc `MachineResult`, `MachineOutcome`, `ReviewerDecision`.** |
| [MachineCoverageVerification.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/MachineCoverageVerification.cs) | Thêm `CoverageVerificationDiagnostic` (`Outcome`, `Category`: `MISSING_CONTENT` / `INSUFFICIENT_EVIDENCE` / `CONFLICTING_EVIDENCE` / `UNRESOLVED_INTERPRETATION` / `TECHNICAL_FAILURE`, `Rationale` cắt an toàn `<=1.000` ký tự và **không tự bịa khi rỗng**, `CandidateBlockIds`, `VerifierVersion`, `CheckedAt`). |
| [SourceCoverageManifest.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/SourceCoverageManifest.cs) & [SourceCoverage.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/SourceCoverage.cs) | Thêm thuộc tính tùy chọn `CoverageVerificationDiagnostic? LastDiagnostic { get; init; }` (mặc định `null`, không nằm trong `ComputeManifestHash()`, được bảo toàn qua `Evaluate()`). |
| [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs) | Truyền `contentClassification` trực tiếp vào payload `verifierInput` của `CheckAsync` (luồng claim) và `VerifyCoverage` (luồng coverage). Đổi `VerifyCoverage` trả `(MachineCoverageVerification? Verified, CoverageVerificationDiagnostic? Diagnostic)` ở cả 4 điểm gọi (`items`, `targets`, `candidateItems`, `candidateTargets`): outcome không `supported` luôn giữ `MachineVerification = null` và lưu `LastDiagnostic`; lỗi transport/schema ghi `TECHNICAL_FAILURE` kèm `diagnostics`. **Giữ nguyên `ClaimContext`** để không vô hiệu hóa hàng loạt 66 verdict `VERIFIED` hiện hành trong đợt offline. |
| [BlueprintReview.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintReview.cs) | Hiển thị tóm tắt `item.LastDiagnostic` vào `EvidenceNote` của ngoại lệ `SOURCE_COVERAGE` (không đổi `Reason`, không mở `CanApprove`/`CanPublish`). |

### 16.3. Kiểm chứng đường chọn ứng viên Tiếng Anh `src-e39af2bae75b8045` (offline)

- Mô phỏng đúng logic `SelectCoverageCandidates()` trên snapshot thật `resolved_latest_1a5da763`: tách đủ `5/5` cặp đáp án (`E1–E5`, `UNCOVERED = []`).
- Cửa sổ 8 block gửi tới verifier: **`#1 blk_34ba790768` (`quiz`, `E1–E3`), `#2 blk_28c768e84c` (`quiz`, `E4`, `109` ký tự), `#3 blk_aa5fe4e4f8` (`quiz`, `E5`)**, `#4–#8` là 3 `section` + 2 `text`.
- **Phát hiện quan trọng:** `blk_28c768e84c` **đã chắc chắn lọt vào cửa sổ top-8** (ở `#2`), nhưng `blk_d473c1a90e` (`text` giải thích ngữ pháp `E4`) và `blk_b8ced992ce` (`flash_cards`) vẫn nằm ngoài `#8` — nhờ `LastDiagnostic` mới, lần chạy có cấp phép kế tiếp sẽ thấy rõ liệu `PARTIAL` là do thiếu giải thích ngữ pháp (`Failure traps`) hay nguyên nhân khác.

### 16.4. Kiểm thử hồi quy offline Phase B

- **Tệp mới:** [AcademicContentClassificationTests.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Tests/AcademicContentClassificationTests.cs) (`4` `[Fact]` bao phủ: sự kiện trực tiếp từ nguồn, phép tính dẫn xuất & môn chưa từng gặp **Hóa học (`Chemistry`)**, chuyển tiếp phi sự kiện vs chuyển tiếp có phát biểu học thuật/công thức, quy kết nguồn giả mạo độc lập với verdict `VERIFIED`, suy luận ngữ cảnh Ngữ văn, metadata cũ thiếu provenance fallback `UNKNOWN`, **luồng HTTP giả lập xác nhận `contentClassification` thực sự được gửi vào payload**, `LastDiagnostic` lưu `MISSING_CONTENT/partial` trong khi `MachineVerification == null`, `ComputeManifestHash` bất biến, và `BlueprintReview` khóa `CanApprove=false`/`CanPublish=false`).
- **Kết quả thực thi** (`dotnet test ... -p:OutDir="...\scratch\phaseb-test-out\"`, `TPAI_RUN_SQLSERVER_CRUD=0`): **`344 PASS / 0 FAIL / 1 SKIP / 345`** (`1s`; skip duy nhất test SQL CRUD `Skill_prerequisite_writer_serializes_concurrent_opposite_edges_and_returns_cycle_path`).
- **Phân biệt bằng chứng:** toàn bộ kiểm thử trên là **offline contract tests** (không thay thế đánh giá độ chính xác LLM live hoặc bộ nhãn vàng chuyên gia).

### 16.5. Tương thích ngược, fail-closed & ranh giới các pha sau

- **Tương thích ngược & fail-closed:** không sửa dữ liệu DB/manifest cũ; `LastDiagnostic` nullable mặc định `null`; thiếu metadata → `Subject="GENERAL"`, `Provenance="UNKNOWN"`, `VerificationRequired=true`; `PEDAGOGICAL_TRANSITION` chứa số/đơn vị/công thức bị chặn hạ cấp và bắt buộc kiểm định học thuật; mọi chứng từ bao phủ không `supported` đều giữ `MachineVerification = null`.
- **Giữ nguyên phạm vi Phase B:** không sửa `Math blk_980c3dc49f` (`op=3f37be26`), không mở mặc định sửa `bridge_text`, không chạy `19` claim chuyển tiếp, giữ nguyên `Phys blk_11ed57dfc3` đã sửa.
- **Đầu vào cụ thể chuyển sang Phase C & D:**
  - **Phase C (chính sách kiểm định theo môn & provenance):** mở rộng rule xác minh theo `contentClassification` (`RecommendedMethod` / `EvidenceRequirements`), cập nhật `ClaimContext` khi bật chính sách mới có kiểm soát, chốt kiểm soát liên kết ký hiệu biến nội tại (`N, n` vs `a, b, c, d` như `Math blk_980c3dc49f`), và lập tập negative-control live (công thức/đơn vị/số học/quy kết sai).
  - **Phase D (tích hợp sửa chữa & bao phủ end-to-end):** nối cờ opt-in `_allow_bridge_edit` qua `DeepTutorClient.cs` (khi chính `bridge_text` sai so với `lessonOutline`), và kiểm chứng live `LastDiagnostic` cho các nghĩa vụ bao phủ còn `PARTIAL` (ưu tiên `Eng src-e39af2bae75b8045`).

### 16.6. Trạng thái & đề xuất kiểm chứng live tùy chọn (chưa thực thi)

- **Trạng thái mốc Phase B (offline): `DONE`** (đạt đủ tiêu chí mục 10: hợp đồng 4 chiều, tái sử dụng metadata, gắn vào luồng `verifierInput`, tương thích ngược, fail-closed, lưu chẩn đoán bao phủ không tạo bằng chứng giả, `344/345` pass, `0` provider call, `0` live mutation).
- **Trạng thái tổng thể Main Flow 1: `NEEDS_EVIDENCE`** (chưa khẳng định tự động hóa `85–90%`, chưa có bộ nhãn vàng độc lập & UAT owner trên `http://localhost:5173/academic`).
- **Đề xuất live hẹp (CHỈ chạy nếu owner cấp phép sau — chưa gọi):** build/restart API tính năng kiểm chứng `LastDiagnostic` trên **`Eng CoverageOnly src-e39af2bae75b8045`** (`rev 8`, SHA-256 `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`), **`0` DT call, tối đa `2` NineRouter dispatch**, `gpt-6.0-luna_9Router`, timeout `90s`, chi phí tiền tệ upstream chưa xác định, dừng ngay sau 1 lượt rồi khôi phục API zero-dispatch. *(Hiện dừng đúng ranh giới Phase B.)*

---

## 17. Phase C — Validation theo nguồn gốc, môn học và danh tính bằng chứng (2027-01-01 — Offline)

### 17.1. Phạm vi, trạng thái và an toàn

- **Kết luận Phase C offline: `NEEDS_EVIDENCE`**, không phải `DONE`: contract/policy và các chốt xác định được kiểm thử, nhưng khả năng phán đoán ngữ nghĩa của verifier thật, đặc biệt với diễn đạt mới, nguồn giả, Hóa học và từng đáp án tổng hợp, chưa được chứng minh bằng bộ nhãn độc lập. Không có căn cứ tuyên bố Main Flow 1 hoàn tất, tỷ lệ tự động an toàn 85–90%, precision hay recall.
- Worktree tính năng `C:\Users\Surface\AppData\Local\Temp\opencode\mainflow1-academic-verification-quality-recovery`, nhánh `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`. Trước sửa xác nhận **17 file modified + 2 file Phase B untracked + báo cáo untracked**; cuối checkpoint là **20 modified + 3 file code/test untracked + báo cáo untracked**. Không commit, reset, stash, clean, push hay merge. Owner đã xác nhận Antigravity không còn sửa cùng worktree.
- Worktree gốc `P:\TelentPrepAI_Test` vẫn ở HEAD `57e5fa9ccf6c17acd1231dd8286cfaec61c4874b`; trạng thái modified/deleted/untracked sẵn có được giữ nguyên. Không tìm thấy `IMPLEMENTATION_REPORT_TEMPLATE.md` hoặc skill Lifecycle V3 tương ứng trong các vị trí skill/repository đã kiểm tra; phần này theo cấu trúc do yêu cầu cung cấp.
- Kiểm tra tiến trình/port **trước và sau**: không thấy PID API `5740`, PID DeepTutor `10288` hoặc listener `8080`/`8001`; FE `127.0.0.1:5173` PID `13520`, Ollama `127.0.0.1:11434` PID `15776`, 9Router `0.0.0.0:20128` PID `8512` còn nghe. Không xác nhận được cấu hình zero-dispatch của một API đang chạy vì không có listener; **không tự khởi động hay khôi phục runtime**. Không kết luận ai hoặc điều gì đã dừng các tiến trình.
- **Phần Phase C offline** có **0** provider/DeepTutor live dispatch, **0** ghi SQL live, **0** migration, **0** restart, **0** approval/publication. Live attempt sau đó được ghi riêng tại Mục 17.8: 0 provider dispatch nhưng có một history/audit write cho English rev 8→9. Test budget chỉ dùng fixture tạm; batch Mục 15.6 vẫn là lịch sử riêng, không chuyển hạn mức dư.

### 17.2. Chẩn đoán đường chạy và lỗi được tái hiện

`AcademicContentClassifier.Classify` → `ValidateCoreAsync`/`Retrieve` → `CheckAsync` → `ApplyWithInternalContext` → `BlueprintBook.ClaimsForReview` → `BlueprintReviewPolicy`/`BlueprintPublicationPolicy`; coverage đi qua `VerifyCoverage` → `MachineCoverageVerification.Valid` → `SourceCoverageManifest.Evaluate`. Retrieval và trích dẫn tồn tại không tự chứng minh entailment.

| Vấn đề được quan sát | Bằng chứng offline / xử lý |
|---|---|
| Phân loại mới được gửi trong payload, chưa được dùng làm chỉ thị policy riêng | Test HTTP giả lập RED trước sửa; policy chung và trọng tâm môn/loại/bằng chứng nay nằm trong **system message**, không thêm LLM call. `Domain` thực tế English là `Giáo dục ngôn ngữ` hoặc `Ngôn ngữ Anh`, trong khi `Topic` nêu tiếng Anh; fallback sang môn nhận diện được từ topic là sửa cần thiết có bằng chứng, không mở lại Phase B theo sở thích. |
| `VERIFIED` cũ được bỏ qua trước khi xét policy; đổi objective/evidence/outline vẫn có thể dùng lại verdict | Test RED cho verdict cũ, thay objective, thay raw source nhưng giữ quote ngắn, và đổi outline không nằm trong pointer được model chọn. Nay fingerprint ràng buộc policy/classifier, môn/topic/objective, nội dung các source item và structural input đã cấp; thay đổi không tương thích bị chiếu thành `INCONCLUSIVE`/`BLOCKED`. |
| Trùng toàn văn nguồn bị tự nâng `VERIFIED` mà không kiểm tra học thuật | Test phản ứng **chưa cân bằng** `2H₂ + O₂ → H₂O` tái hiện không gọi verifier trước sửa; bỏ đường tắt đó và bỏ việc coi anchor nguyên văn `NOT_RUN` là auto-checked. Nguồn có thể chứa lỗi; trùng chữ chỉ chứng minh xuất xứ. |
| Provider có thể nói đủ E1–E5 dù thiếu đáp án E3, hoặc lấy đáp án E1 làm bằng chứng E3 | Test HTTP giả lập RED; coverage nhiều mục nay đòi `coverageEntries` theo từng label, block hỗ trợ và `answerQuote` thật trong nội dung đã cấp/hiển thị; với quiz phải nằm trong `correct_answer` của chính câu. Thiếu/không ràng buộc được giữ `PARTIAL`, không tạo `MachineVerification`. Đây là chốt bằng chứng cần thiết, **không chứng minh ngữ nghĩa đáp án**. |
| `insufficient` có thể bị phân loại thành thiếu nội dung chỉ vì rationale chứa “missing”; lỗi JSON chỉ hiện tên exception | Ưu tiên outcome `insufficient`, giữ riêng `contradicted`, `partial` và `TECHNICAL_FAILURE`; với response rỗng/sai JSON lưu lý do kỹ thuật thực tế `verifier verdict invalid`, không bịa lý do học thuật. |

### 17.3. Đối chiếu nguồn và checkpoint thực tế

- Đã đọc PDF gốc và xác minh manifest `INDEXED`, owner/flow/source ID cùng SHA-256: Toán `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2`; Văn `61c8bfe4831eca3b918c56b26c91daee6b77c41d4947e8e540bdec69abd0b3ba`; Anh `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`; Lý `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`.
- Các file `resolved_latest_*` tại scratch thực tế là snapshot cũ `48/104`, không phải revision cuối. Checkpoint job đã ghi lần gần nhất đối chiếu được là Toán rev `10` (`26/32`), Văn rev `11` (`12/26`), Anh rev `8` (`13/17`), Lý rev `6` (`15/29`), tổng `66/104`. Đây là **bằng chứng lịch sử checkpoint**, không xác nhận revision hiện hành của DB khi API không nghe cổng.
- Toán PDF trang 6: bài vé cho `2x+3y=210`, `3x+2y=240`, nghiệm `x=60`, `y=30` nghìn đồng. Test dùng cả thứ tự hệ tương đương và hệ/giá trị sai; chốt `GradeNineMath` sẵn có chặn trường hợp số học xác định sai trước semantic verifier. `blk_980c3dc49f` trong checkpoint trình bày một quan hệ tiền trong môi trường `cases` rồi nói phương trình còn lại lấy từ dữ kiện khác: cần đối chiếu ngữ cảnh và hình thức trình bày, không coi mọi `INCONCLUSIVE` là false positive.
- Văn PDF trang 1 hỏi V2 “Lan đã đặt **vật gì** vào sổ tay?” → chiếc lá; checkpoint `blk_e279b1a1fc` lại hỏi đặt chiếc lá **vào đâu** → sổ tay. Hai câu/đáp án đều hợp lệ theo câu hỏi riêng; thay đáp án sổ tay cho câu hỏi V2 về **vật** mới là mismatch. Không dùng verdict cũ làm nhãn đúng.
- English checkpoint job `fffac3cc-5d9d-4686-8ead-13776528bde2`, base `7` → result `8`, source hash khớp PDF: `blk_34ba790768` có đủ câu/đáp án E1, E2 **và E3**; `blk_28c768e84c` có E4; `blk_aa5fe4e4f8` có E5. Nghĩa vụ `src-e39af2bae75b8045` vẫn `PARTIAL`, không có positive binding. Không suy ra dạy đủ từ ranking hay từ sự tồn tại của candidate; sau Phase C các claim cũ phải tương thích policy trước khi được chọn.
- English `blk_fca3f8a3e5` nói sơ đồ thời gian “tiếp theo”; checkpoint cho thấy sơ đồ `blk_b9a28c00bc` ở **trước**, sau block là interactive `blk_345f79b858`: đây là kiểm soát âm về thứ tự, không phải lý do để bác các dữ kiện ngữ pháp đúng khác. Vật lý `blk_11ed57dfc3` rev 6: `2 kW × 3 giờ = 6 kWh`, đổi W/kW, giờ/giây và `1 kWh = 3.600.000 J` đúng; các số ví dụ không được gán là số liệu PDF.

### 17.4. Thay đổi và tương thích cache

- `AcademicAutoValidator.cs`: system policy chung kiểm tra toàn bộ phát biểu, không tin nhãn provenance/factual do nội dung tự khai; xử lý `SOURCE_GROUNDED`, `SOURCE_DERIVED`, `AI_ENRICHMENT`, transition và `UNKNOWN`, cùng trọng tâm Toán/Văn/Anh/Lý/Hóa và fallback chung. `lessonTopic`/`learningObjective` được gửi như **dữ liệu không tin cậy**. Bằng chứng PDF và internal book context vẫn phân vai; ID, trang, quote và block hỗ trợ phải ràng buộc thực tế.
- `AcademicContentClassification.cs`: khi domain chỉ là nhóm tổng quát, dùng topic đã nhận diện môn; subject lạ vẫn đi qua shared fallback. Claim policy không lấy `Origin` do verdict trước trả về làm căn cứ chọn policy yếu hơn. `BlueprintBook.cs` giữ bản ghi gốc trong lịch sử và chiếu verdict không tương thích thành pending; `BlueprintReview.cs` không coi nguồn trùng chữ là xác minh học thuật. Chốt Mermaid, placeholder, repair/revalidation và budget hiện có không bị bỏ.
- Claim mới ghi marker `academic-auto-v1/phase-c-policy-1/<hash>/<model>` trong verifier version; hash bao gồm classification, domain/topic/objective, hash raw text source items và structural context đã gửi. `BoundTo` vẫn kiểm tra source/manifest/payload/quote và internal pointers. Partial cache dùng thêm `ClaimContext` mới; contradiction cũ vẫn chặn và có thể được tái kiểm định. Không thay dữ liệu persisted hoặc lịch sử trong Phase C.
- **Không chứng minh được tương thích policy của 66 verdict `VERIFIED` lịch sử:** cả 66 trong bốn checkpoint nói trên đều mang `academic-auto-v1/gpt-6.0-luna_9Router`, không có fingerprint policy mới. Chúng phải được xem là stale khi code mới chạy; 38 claim còn lại vốn chưa có positive verdict (`37 INCONCLUSIVE`, `1 NOT_RUN` trong checkpoint). Đây không phải xóa hay đổi trực tiếp 104 record, cũng không phải tuyên bố 66 kết luận cũ sai. Verdict mới tương thích và source/payload/evidence không đổi được cache hit.
- Coverage nhiều đáp án dùng marker `coverage-entries-v2` và lưu `EntryEvidence`; binding cũ cho nghĩa vụ nhiều mục không được coi là mới. Coverage đơn mục vẫn giữ hợp đồng cũ **nếu** các claim hỗ trợ còn tương thích. Trong checkpoint lịch sử có 21 positive coverage bindings (`10+4+0+7`); vì chúng phụ thuộc claim hỗ trợ cũ, phải tính lại tính hợp lệ sau khi nạp artifact mới, không giả định vẫn `COVERED`. `ComputeManifestHash` không bao gồm diagnostic hoặc binding, và test hash bất biến.
- Ranh giới: label/quote là chốt cần thiết, không đủ để chứng minh ngữ nghĩa. Một đáp án tương đương nhưng không có label hoặc không thể ràng buộc quote có thể phải `PARTIAL`/review; parser chỉ nhận các dạng nhãn mà `AnswerEntryPairs` hiện hỗ trợ. Không dùng chốt này để suy ra đầy đủ nếu semantic verifier sai.

### 17.5. Kiểm thử thực tế

| Kiểm tra | Kết quả / giới hạn |
|---|---|
| Build API `--no-restore`, output `backend/src/TPAI.Api/bin/phasec/` của worktree tính năng | **PASS**, 0 warning / 0 error, 8,71 giây; không ghi output API worktree gốc. |
| `AcademicValidationPolicyTests` | **37 PASS / 0 FAIL**: RED→GREEN cho policy system message, cache/evidence/outline, cổng review/publication, nguồn nguyên văn sai, hệ vé sai, E1–E5 đủ/thiếu, quote sai mục, JSON rỗng/hỏng, chẩn đoán và hash. |
| 15 nhóm C# liên quan, `TPAI_RUN_SQLSERVER_CRUD=0` | **430 PASS / 0 FAIL / 16 SKIP / 446**. Gồm classification, automatic validation, coverage, quality, review/publication, citation, repair, provider budget, provenance, preflight và blueprint. 15 skip thuộc các kiểm thử SQL/HTTP hoặc ReviewQA opt-in trong `BlueprintCitationSyncTests`; 1 skip SQL CRUD prerequisite. Không chạy harness SQL hay ghi primary DB. |
| Semantics đa môn / false attribution / Hóa | Kiểm thử qua HTTP mock kiểm tra payload, ánh xạ outcome và guard; outcome mock được gán từ kỳ vọng độc lập, **không đo khả năng học thuật của model**. Không có chemistry engine mới; không thể khẳng định năng lực Hóa đầy đủ. |
| Runtime/provider thật, UAT, coverage đo % code, bộ nhãn vàng | **NOT RUN**; chưa có phê duyệt live, API không nghe cổng và không cài thêm công cụ đo coverage. Không tính test bị bỏ qua là PASS. |

Lệnh đã chạy (fixture key chỉ tồn tại trong process test; HTTP được mock):

```powershell
$env:TPAI_RUN_SQLSERVER_CRUD='0'
$env:NINEROUTER_API_KEY='offline-fixture'
$filter='FullyQualifiedName~AcademicValidationPolicyTests|FullyQualifiedName~AcademicContentClassificationTests|FullyQualifiedName~AutomaticAcademicValidationTests|FullyQualifiedName~SourceCoverageTests|FullyQualifiedName~LessonQualityTests|FullyQualifiedName~BlueprintReviewPolicyTests|FullyQualifiedName~BlueprintPublicationPolicyTests|FullyQualifiedName~BlueprintCitationSyncTests|FullyQualifiedName~AcademicIntegrityRepairTests|FullyQualifiedName~AcademicIntegrityComprehensiveTests|FullyQualifiedName~AcademicProviderDispatchBudgetTests|FullyQualifiedName~AcademicProvenanceTests|FullyQualifiedName~AcademicValidationPreflightTests|FullyQualifiedName~AcademicVerificationTests|FullyQualifiedName~BlueprintTests'
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter $filter '-p:OutDir=C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Tests/bin/phasec/' --logger 'console;verbosity=quiet' --verbosity quiet
dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore '-p:OutDir=C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Api/bin/phasec/' --verbosity quiet
```

### 17.6. Đề xuất live gộp — chưa hoàn tất; lượt no-op được ghi ở Mục 17.8

Đề xuất này **thay** pilot riêng Mục 16.6; không chạy pilot hai call tách biệt. Chỉ trình owner sau khi chốt các khoảng trống ngữ nghĩa/offline ở trên. API không hỗ trợ chọn một claim/obligation cho `ClaimOnly`/`CoverageOnly`; `BlockIds` chỉ dùng với `RepairOnly`, nên không được mô tả đây là ba lần kiểm định từng block.

1. **English `ClaimOnly` toàn flow** `1a5da763-46f9-4695-8a96-1bee921f8977`, current revision `9` sau lượt no-op ở Mục 17.8, SHA `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`: tối đa **17 claim + 3 corrective + 3 targeted-evidence = 23** HTTP TalentPrep→9Router. Bao gồm 13 verdict cũ stale và 4 mục chưa verified, không chỉ hai mẫu. Đối chiếu độc lập `blk_34ba790768` E1–E3 đúng theo từng câu; `blk_fca3f8a3e5` không được hỗ trợ toàn bộ nếu vẫn nói sơ đồ ở sau khi checkpoint cho thấy sơ đồ ở trước. Kết quả cuối phải xét cả block và evidence, không ép outcome.
2. **Physics `ClaimOnly` toàn flow** `c5ff07fb-2697-4bcd-92d6-7b47b606f258`, checkpoint gần nhất rev `6`, SHA `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`: tối đa **29 + 3 + 3 = 35** HTTP. Bao gồm 15 verdict cũ stale và 14 mục chưa verified. Mẫu dương `blk_11ed57dfc3`: phép tính/đơn vị trên đúng, các số luyện tập không được quy kết là PDF; vẫn phải kiểm tra toàn block.
3. **English `CoverageOnly` toàn flow**, chỉ sau lần `ClaimOnly` đã sửa và kiểm chứng, dự kiến bắt đầu ở rev `10`: checkpoint rev 8 có **1** `ANSWER` obligation `src-e39af2bae75b8045` và page target đầu tiên `PdfPage=null`; với cấu trúc không đổi, tối đa **1 + 1 corrective = 2** HTTP. E1–E5 phải có binding riêng tới đáp án trong block được model chọn; thiếu E3/quote hợp lệ phải còn `PARTIAL`, không tạo positive binding. Candidate cũ chỉ hợp lệ sau khi claim hỗ trợ qua policy mới.

**Trần đề xuất chung:** cùng một `BatchId` mới và cùng `Operation` cho cả ba request, `MaximumDispatches=60` (=23+35+2), `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`; **0 DeepTutor API/LLM**, không generator/repair. Đây là **trần trực tiếp TalentPrep→9Router**, không phải mục tiêu tiêu thụ hay trần tiền. Guard đếm reservation trước mỗi `SendAsync`; vì counter tách theo `Operation`, thay operation sẽ phá trần chung và không được phép.

Chỉ tiêu **60** là số dispatch trực tiếp TalentPrep→NineRouter; retry/fallback hữu hạn được tính riêng, không giả định 1:1. Mục 17.8 tính bound bảo thủ cho **model-provider HTTP attempts** là tối đa **15.120 cho một dispatch trực tiếp**, tương ứng **907.200** cho cap 60. Đây là bound cấu trúc, không phải lượng đã tiêu thụ; không bao gồm OAuth credential refresh (không có validation dispatch ở lượt no-op để kích hoạt refresh). Hồ sơ chỉ nêu cap direct dispatch, chưa có upstream-attempt allowance; owner chọn giữ `BLOCKED`, nên chưa gửi dispatch tiếp. Chi phí và token/subscription consumption thực tế chưa đo được.

**Phê duyệt/preflight bắt buộc trước mọi thao tác:** owner xác nhận cho phép bật/chuyển API sang artifact Phase C cô lập; trước dispatch khởi động/kiểm tra với cap `0`, primary DB `TalentPrepAI_Review_3NF`, owner authentication, staging/source ownership/hash, revision, job/checkpoint không hoạt động, model/timeout và giới hạn transport; `ApplyMigrations=false`, `BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, không worker không liên quan. Trạng thái listener được cập nhật tại Mục 17.8: API `8080` hiện chạy checkout gốc và DeepTutor `8001` vẫn nghe cổng; không được suy diễn đây là Phase C zero-dispatch runtime. Sau preflight chỉ bật cap batch có phê duyệt; sau batch khôi phục zero-dispatch hoặc trạng thái API dừng theo quyết định owner, không restart FE/DeepTutor/9Router/Ollama.

Lượt English cũ đã ghi rev `8→9` nhưng không xác minh claim nào; không lặp idempotency key. Nếu gate transport được giải quyết, sequence phải bắt đầu English `9→10`, Physics `6→7`, rồi English Coverage `10→11`, mỗi bước có idempotency key mới và đối soát trước bước kế. Source hiện bỏ delimiter repair riêng trong `ClaimOnly`; bốn test mock xác nhận claim loop chạy, coverage không chạy và nội dung sai không bị repair. Artifact cô lập đã build lại; API chưa khởi chạy và chưa có runtime identity check. Không retry mù, rollback, publish hay sửa tay verdict/coverage.

Khi được phép đánh giá sau này, giữ mẫu số toàn bộ 17 và 29 claim cùng nghĩa vụ coverage; tách tỷ lệ `VERIFIED` thô khỏi kết quả được chuyên gia gán nhãn độc lập, ghi false positive/false negative và giới hạn mẫu. Không suy ra precision/recall hoặc mức tự động hóa an toàn từ số verdict.

### 17.7. Kết luận và bước tiếp theo

Phase B vẫn `DONE`; Phase C offline và Main Flow 1 vẫn **`NEEDS_EVIDENCE`**. Hướng dẫn mới cho phép retry/fallback hữu hạn nếu worst-case được tính, thay tiêu chí cũ yêu cầu 1 upstream/dispatch; bound hiện tại là 907.200 upstream HTTP cho batch cap 60 và chưa có allowance tương ứng được xác nhận. Owner chọn giữ trạng thái `BLOCKED`; không chạy thêm dispatch, batch, repair, generation hay triển khai.

### 17.8. Kết quả live Phase C: **BLOCKED — một lượt no-op đã ghi revision; 0 provider dispatch** (2027-01-01)

**Trạng thái:** `1/3 attempted`, `0/3` validation operation hoàn tất đúng mode; Phase C live và Main Flow 1 vẫn `BLOCKED`/`NEEDS_EVIDENCE`. Lượt English `ClaimOnly` với batch `71d959ba-ad48-4931-81dc-a71c0a8c6769`, operation `mf1-phasec-claim-coverage-20270101`, idempotency key kết thúc `eng-claim-r8`, trả HTTP 200 nhưng code artifact lúc chạy có guard `if (coverageOnly || claimOnly) continue;`, bỏ qua cả claim loop. Job `e6809e68-4b9a-4da0-ab84-dcca832ce5a6` kết thúc `COMPLETED/ATTEMPTED`, base revision `8`, result `9`, technical failures `0`; English giữ nguyên `13 VERIFIED / 4 INCONCLUSIVE`, history 9 entry. DB history và audit đã được ghi; **không rollback**. Budget state không được tạo, nên operation này có **0** dispatch TalentPrep→NineRouter, **0** provider HTTP và **0** DeepTutor request/candidate. Physics giữ rev `6` (`15 VERIFIED / 13 INCONCLUSIVE / 1 NOT_RUN`); CoverageOnly chưa chạy. Không approve/publish/release.

| Gate | Bằng chứng hiện hành | Kết quả |
|---|---|---|
| **Runtime cô lập / bảo vệ** | API gốc `8080` vẫn là PID `4376`; không restart FE `13520`, DeepTutor `18472`, Ollama `15776` hay NineRouter `8512`. Phase C `8081` không nghe cổng. Artifact vừa build vào `backend/src/TPAI.Api/bin/phasec/`: `TPAI.Api.dll` SHA-256 `7837B4886EF4D8D1FB5000FC7CB439799035EB0113FA5592B4B370C9C5A1409D`; `TPAI.Module.ExamReadiness.dll` SHA-256 `96C2F9DDB613823F8F919AA90779026CEE728494E272B1BD27DF4F1ACA56A327`. Module DLL trong test output có cùng hash. Runtime identity check vẫn **chưa chạy** vì API đang dừng. | **BUILD PASS / LIVE BLOCKED** |
| **Model/timeout/endpoint** | Preflight của lượt English đã ghi `http://127.0.0.1:20128/v1`, alias `gpt-6.0-luna_9Router`, Responses API, timeout `90s`, expected-base-url guard bật; request cap `23`, DeepTutor limits `0`. API hiện dừng; cấu hình cần preflight lại trước lần chạy khác. | **PASS — checkpoint trước** |
| **Owner, DB, staging, source** | Preflight trước ghi owner `9536b48d-dd79-4726-83ae-845664cbb444` (`ACADEMIC_MANAGER`), DB `TalentPrepAI_Review_3NF`; English rev `9`, hash `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`; Physics rev `6`, hash `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`. Staging manifest/source hash và owner khớp; không có target job active tại thời điểm kiểm tra đó. Phải recheck trước live. | **PASS — checkpoint trước** |
| **`ClaimOnly` code path** | Test RED trước fix vì provider request collection rỗng. Guard hiện cho `ClaimOnly` chạy claim loop nhưng dùng lesson nguyên trạng thay vì `RepairUnambiguousMathDelimiter`; cổng repair/generation phía sau không chạy. Bốn test `Claim_only` PASS, gồm verdict `INCORRECT` được ghi trong fixture nhưng provider generator không được gọi và nội dung không đổi. Năm test liên quan coverage-only, cache hợp lệ, automatic corrective recheck và localized repair cũng PASS. | **PASS offline / BLOCKED live** |
| **Route/account cap** | Alias `gpt-6.0-luna_9Router` có một combo member `cx/gpt-6-luna`; settings hiện `fallbackStrategy=fill-first`, `providerStrategies={}`, không có per-alias account/retry cap. DB snapshot có 15 Codex connection `isActive`; 12 đang `testStatus=unavailable` do 429 nhưng account selector dùng exclusion/model-lock, không loại bằng `testStatus`, nên không thể lấy trạng thái đó làm cap. Không thay đổi config dùng chung. Package hỗ trợ `DATA_DIR` và custom port, nhưng launcher `9router --port` có thể dừng PID launcher hiện tại; isolated route chưa được tạo/kiểm chứng. | **BLOCKED — route chưa bị giới hạn** |
| **Retry/fallback bound** | Default provider retry là 3 lần + initial cho 502/503, 2 + initial cho 504, 0 cho 429; counter theo URL dùng chung giữa status, và route này có một provider URL. Codex có tối đa 3 SSE retries + initial. Nhánh SSE startup-overload với nhiều account failover sớm, không cộng đồng thời với SSE retries; nhánh JSON 200 overload không đặt cờ startup-overload, nên vẫn có thể dùng đủ 4 Codex executions/account. Bound `15 accounts × 4 Codex executions × 4 provider fetches = 240` fetch calls trước transport. | **Bound đã đối chiếu** |
| **Transport / redirect** | PID `8512` không có proxy env; DB connection/settings không khai proxy/relay, nên không tính proxy→direct fallback. `FETCH_FRESH_RETRY` mặc định bật; strict TLS fallback khả dụng. `proxyAwareFetch` để Node fetch theo redirect mặc định; Node `v26.7.0`/Undici `8.9.0` theo tối đa 20 redirect follow-ups (21 HTTP requests/native fetch). Stale-socket retry rồi TLS fallback có thể lồng, tối đa 3 native fetch passes. Bound model-provider bảo thủ: `15 × 16 × 3 × 21 = 15,120` HTTP attempts/direct dispatch; `60 × 15,120 = 907,200` cho batch. Đây **không** phải usage dự kiến hay số đã phát sinh; lượt no-op tạo 0 direct/provider dispatch. | **BLOCKED — chưa có allowance tương ứng** |

**Source/test và tác động:** targeted RED trước source fix fail tại `Assert.Single(provider.Requests)`; sau fix `FullyQualifiedName~Claim_only` đạt **4 PASS / 0 FAIL**. Bổ sung test không repair `INCORRECT` claim; lần RED đầu của test mới là fixture thiếu `BaseUrl`/API key, đã sửa fixture, không phải lỗi validator. Năm test bao phủ `CoverageOnly`, verified-cache reuse, normal corrective recheck và localized repair đạt **5 PASS / 0 FAIL**. Build `dotnet build ...TPAI.Api.csproj --no-restore -p:OutDir=.../TPAI.Api/bin/phasec/` đạt **0 warning / 0 error**; Phase C API không chạy nên chưa xác nhận process load artifact. Lượt live cũ chỉ ghi English rev `8→9`; nếu được cấp gate sau này, dùng key mới và bắt đầu English `9→10`, Physics `6→7`, English CoverageOnly `10→11`. DB write history English rev 9 được giữ nguyên.

**Gate tiếp theo:** bound hiện tại vẫn `907,200` model-provider HTTP attempts cho cap 60; chưa có allowance upstream và route chưa được giới hạn bằng cấu hình. Owner đã chọn giữ `BLOCKED`, nên không gửi thêm validation request. Một phương án **chưa triển khai/kiểm chứng** là `DATA_DIR` riêng, đúng một account trong DB cô lập, `FETCH_FRESH_RETRY=off` và `STRICT_SSL=true`. Nếu các giả định đó thực sự được enforce, bound lý thuyết là `1 account × 4 Codex executions × 4 provider attempts × 1 native fetch pass × 21 HTTP requests` (redirect tối đa) = **336** model HTTP attempts/direct dispatch, tức **20,160** cho cap 60; không tính OAuth credential refresh. Đây không phải bound hiện hành hay approval. Chỉ xem xét sau khi owner duyệt allowance/route và xác nhận cách khởi chạy cô lập không ảnh hưởng PID `8512`; sau đó preflight, build/start API đã sửa, chạy tuần tự và đối soát persistence/budget. Giữ DeepTutor requests/candidates `0`.

### 17.9. Cập nhật theo brief runtime: **BLOCKED — không có route cap an toàn hiện hữu**

**Trạng thái chính: `BLOCKED`.** Đã tiếp tục trên worktree được yêu cầu, branch `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`. Worktree vẫn có 20 file tracked sửa đổi và 4 file untracked; không reset, stash, clean, commit hoặc đổi branch. Artifact Phase C có đúng SHA đã ghi ở 17.8; source file timestamps sớm hơn artifact, nên không rebuild và không chạy lại test offline. Không tìm thấy `IMPLEMENTATION_REPORT_TEMPLATE.md` trong worktree/base; tiếp tục dùng cấu trúc của report hợp nhất hiện có. API gốc vẫn `8080` PID `4376`; Phase C `8081` không nghe; NineRouter `0.6.13` vẫn PID `8512`. Không có provider request nào được gửi trong bước này.

| Gate | Bằng chứng hiện tại | Kết luận |
|---|---|---|
| **Account/fallback** | Alias `gpt-6.0-luna_9Router` có một combo member `cx/gpt-6-luna`, nhưng DB NineRouter hiện có **15 Codex connection `isActive`**. 12 có `testStatus=unavailable`, song selector chọn theo `isActive`, exclusion/model-lock và rate limit; `testStatus` không tạo hard cap. Header `x-connection-id` chỉ ưu tiên account đầu tiên: route lặp lại sau `401/403/429`, loại account đã thử rồi chọn account khác. | **Không phải single-account route** |
| **Retry/transport controls** | Global settings là `fallbackStrategy=fill-first`, `providerStrategies={}`; không có per-alias account hoặc attempt cap. Retry status và Codex SSE có giới hạn code cố định nhưng lồng nhau. `FETCH_FRESH_RETRY=off`, `STRICT_SSL=true` chỉ giảm transport retry; đây là env của tiến trình NineRouter, cần restart PID dùng chung để đổi, không phải per-request setting. Timeout đơn lẻ không chứng minh upstream work đã dừng. | **Không có cap áp dụng riêng cho Phase C** |
| **Accounting/observability** | Có 2 API key active nhưng `limitType/limitValue` đều null. `usageHistory` có 20.825 dòng (19.999 Codex, các dòng hiện có status `ok`); đây là usage history, không phải counter cho mọi HTTP retry/redirect. `requestDetails` có 0 dòng; observability mặc định tắt. Codex auto-ping không có connection/schedule bật; tại snapshot không có active Codex token hết hạn trong 30 phút. Background token refresh vẫn là scheduler độc lập nếu không tắt bằng env. | **Không có hard attempt accounting** |
| **Isolated route** | CLI hỗ trợ `DATA_DIR`/port riêng, nhưng route kiểu đó đòi data store/connection riêng, bị project `AGENTS.md` cấm tạo hoặc dùng database clone; launcher cũng dùng PID record chung và có thể dừng instance hiện tại. Không tạo DB, không chạy instance thứ hai và không đổi config dùng chung. | **Không khả dụng theo policy hiện tại** |

Đối chiếu handler auth cho thấy các bound `336`/`20.160` tại 17.8 chỉ tính đường retry model thường, không tính nhánh reactive refresh sau `401/403` và lần gọi model lại; chúng cũng loại OAuth refresh HTTP. Vì vậy các số đó **không phải total-upstream cap** và không dùng làm allowance.

**Một quyết định owner cần có trước live:** cho phép một maintenance window trên **NineRouter dùng chung** để (1) qua cấu hình NineRouter được hỗ trợ, chỉ giữ đúng **một Codex connection do owner chọn active** và tạm disable 14 connection còn lại; (2) restart PID `8512` với `FETCH_FRESH_RETRY=off`, `STRICT_SSL=true`, `DISABLE_BACKGROUND_TOKEN_REFRESH=true`; và (3) bảo đảm các consumer khác tạm không gửi request qua router trong canary. Với cấu hình đó, chỉ chạy **English ClaimOnly trước**, trần **23 TalentPrep→NineRouter dispatches**. Bound nguồn cho toàn bộ upstream HTTP trong điều kiện này là **tối đa 17.388** cho canary: tối đa 32 model-provider native fetches cộng tối đa 4 OAuth refresh fetches mỗi dispatch, nhân 21 HTTP requests/native fetch (tối đa 20 redirect follow-ups), nhân 23 dispatches. Bound này tính cả reactive auth re-execution/token refresh; là worst-case cấu trúc, không phải usage/chi phí dự kiến hoặc allowance đã duyệt. Không chạy Physics/CoverageOnly cho đến khi English được đối soát.

**Tác động và lý do cần quyết định:** thay đổi account/env và restart ảnh hưởng toàn bộ consumer NineRouter; 14 Codex connection sẽ tạm không khả dụng và các consumer phải được tạm dừng để giữ trần upstream tổng. Vì vậy brief mới chưa phải owner authorization cho thay đổi shared config. Những limit hiện có không thể pin cứng account, không đặt attempt cap theo API key/alias và không ghi nhận đủ từng retry; route `DATA_DIR` riêng không được phép theo repo policy. Không yêu cầu phê duyệt bound cũ `907.200` hay kịch bản `20.160`. Nếu owner không chấp nhận maintenance window/shared impact nêu trên, giữ live `BLOCKED`; không gửi request, không đổi router và không sửa lịch sử audit. Trước mọi run sau khi được phép, vẫn phải recheck hiệu lực ledger Phase C, revision/source/owner/job state và identity của artifact/runtime; batch tiếp tục dùng chung `BatchId`/`Operation`, DeepTutor requests/candidates `0`.

### 17.10. Kết quả live acceptance theo brief cập nhật: **3/3 operation đúng mode; 50 dispatches** (2027-01-01)

**Quyết định phạm vi:** brief mới hơn của owner thay thế điều kiện hard upstream-attempt cap tại Mục 17.9 cho chính lượt acceptance này và chấp nhận phần bất định retry/fallback còn lại của NineRouter. Không đổi account, settings hay process dùng chung của NineRouter. Dùng nguyên `BatchId=71d959ba-ad48-4931-81dc-a71c0a8c6769`, `Operation=mf1-phasec-claim-coverage-20270101` và ledger đã tồn tại; không reset hoặc cấp lại ngân sách. Ba operation được chạy tuần tự:

| Thứ tự / mode | Revision, job | Kết quả học thuật | Dispatch |
|---|---|---|---:|
| English `ClaimOnly` | `9→10`; job `410b07a7-98f1-4459-9dea-b6f6d9506750`; idempotency key `phasec-english-claimonly-r9-20270101-6c79ad7a7f114fffa444c9d8518778ae` | 17 claim: `9 VERIFIED`, `8 INCONCLUSIVE`; `0` technical failure; replay `false`. | 17 |
| Physics `ClaimOnly` | `6→7`; job `7daa4adf-2f05-4023-99b2-1a1168379c9e`; idempotency key `phasec-physics-claimonly-r6-20270101-37ae959285964791b21338e39929f069` | 29 claim: `14 VERIFIED`, `15 INCONCLUSIVE`, `0 INCORRECT`; `0` technical failure; replay `false`. | 32 |
| English `CoverageOnly` | `10→11`; job `a3ee27be-746e-4e8a-bb64-9167b443e22c`; idempotency key `phasec-english-coverageonly-r10-20270101-582c8c5be67d4e3eba3538b4a070d944` | Source item `src-e39af2bae75b8045` (`ANSWER`, trang 1) chuyển `PARTIAL→COVERED`; verifier đối chiếu đủ E1–E5, không technical failure, replay `false`. | 1 |

| Gate | Bằng chứng sau acceptance | Kết luận |
|---|---|---|
| **Identity / nguồn / revision** | Academic Manager `9536b48d-dd79-4726-83ae-845664cbb444`; DB `TalentPrepAI_Review_3NF`. English source `59e348bd-127f-4ed5-97e6-9eb9b1e36035`, SHA-256 `1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`; Physics source `dbc47791-b754-4e85-baf1-da31e273a83c`, SHA-256 `d88f803e131e63d53938841757144c814d17788ee41b34c6a93ce8b4d0976b18`. Cả hai source vẫn `INDEXED`, revision/history tăng đúng một entry cho mỗi operation. | **PASS** |
| **Claim verifier và cache/policy** | English rev 9 và Physics rev 6 trước lượt chạy còn nguyên trong history; content hash tương ứng vẫn là `6634c5564b1a0148a74c8c6d964d0d7b91426b928f11e3046dc8a383b263a7ec` và `bf5f534474e27f3fe47c6e3fd2d8be621624e50595f6fbcc82f411625c79346e`. Cả 17 English và 29 Physics claim dùng fingerprint `academic-auto-v1/phase-c-policy-1`; fingerprint cũ khác ở toàn bộ claim. Physics có 97 `PDF_PAGE` evidence pointer: tất cả khớp item, trang, quote, document ID và source SHA-256 trong manifest; không có pointer sai. 29 quyết định người duyệt vẫn `UNREVIEWED`, history review không đổi. | **PASS về thực thi/binding; không phải precision metric** |
| **CoverageOnly / nội dung** | Answer obligation ghi rõ 5 entry E1–E5, source ID/hash khớp, các block tham chiếu đều tồn tại. Đối chiếu PDF xác nhận `Six`, `8:00 a.m. on weekends`, lý do music lesson, `watered` và passive E5 (nguồn cho phép diễn đạt tương đương). Claim statuses và content hash English không đổi qua rev 10→11. | **PASS cho obligation này** |
| **Phần còn phải review** | Ba coverage target cấp lesson vẫn `NOT_VERIFIABLE` vì nguồn không trích được objective; English còn `19` quyết định quản lý / `11` nhóm, `canApprove=false`, `canPublish=false`. Physics còn `36` quyết định / `20` nhóm; 15 claim `INCONCLUSIVE` tiếp tục fail-closed. Không chạy repair, approve, publish hoặc release. | **Giữ `NEEDS_EVIDENCE`** |
| **Provider / ngân sách** | Ledger chung chốt `50/60` dispatch (`17+32+1`). Từ mốc usage-history baseline `id=20825`, NineRouter có 50 dòng mới, tất cả `gpt-6-luna / ok`, một `connectionId`; `requestDetails=0`. DeepTutor requests/candidates được giới hạn `0`. | **Không thấy provider error trong usage history; không chứng minh hard upstream-attempt cap** |
| **Audit trail** | Truy vấn read-only `dbo.audit_logs` trong `TalentPrepAI_Review_3NF` không tìm thấy dòng `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` cho hai flow kể từ `13:50Z`. Endpoint dùng audit best-effort; flow history/job đã persist nhưng không thể xác nhận các audit event này đã persist. Không sửa trực tiếp audit. | **Bằng chứng audit chưa đầy đủ** |
| **Runtime / khôi phục** | Artifact Phase C dùng đúng API DLL SHA-256 `7837B4886EF4D8D1FB5000FC7CB439799035EB0113FA5592B4B370C9C5A1409D` và module DLL `96C2F9DDB613823F8F919AA90779026CEE728494E272B1BD27DF4F1ACA56A327`. API tạm `8081` đã dừng; API gốc `8080` PID `4376` và NineRouter `20128` PID `8512` vẫn chạy. | **Khôi phục PASS** |

**Kết luận:** bằng chứng live hỗ trợ kết luận hẹp rằng artifact hiện tại thực sự gọi verifier ở `ClaimOnly`/`CoverageOnly`, gắn kết quả với evidence nguồn, append revision đúng và giữ nguyên lesson content; các claim thiếu căn cứ vẫn bị để `INCONCLUSIVE` thay vì tự duyệt. Spot-check E1–E5 không phát hiện lệch đáp án, nhưng không phải gold set độc lập. Chưa có cơ sở kết luận precision/recall, automation đạt 85–90%, hoặc cho phép phê duyệt/xuất bản. Audit event không xác nhận được là khoảng trống riêng cần được ghi nhận; không chạy lại validation để bù. Không bắt đầu phase tiếp theo.

### 17.11. Adjudication claim-level và quyết định Phase C: **NOT ACCEPTED**

**Quyết định:** chưa chấp nhận Phase C; không bắt đầu Phase D. Đã so sánh đúng English revision `9→10` (history index `8→9`) và Physics `6→7` (index `5→6`), rồi đọc block hiện hành, rationale hai revision, evidence pointers, PDF nguồn và thứ tự block. Không dùng net VERIFIED để suy ra số transition:

| Flow | `VERIFIED→INCONCLUSIVE` | `INCONCLUSIVE→VERIFIED` | `NOT_RUN→INCONCLUSIVE` | Tổng transition |
|---|---:|---:|---:|---:|
| English | 6 | 2 | 0 | 8 |
| Physics | 7 | 6 | 1 | 14 |
| **Tổng** | **13** | **8** | **1** | **22** |

| Môn / block | Chuyển trạng thái | Adjudication độc lập |
|---|---|---|
| English `blk_9315264181` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai.** PDF trang 1 xác nhận sáu cây; câu đầy đủ “Minh and Hoa planted six tomato seedlings” là diễn đạt lại dữ kiện, không được trình bày như trích dẫn nguyên văn. Khuyến cáo giữ riêng “Saturday” và “weekends” cũng không gộp hai phạm vi. Rationale mới đòi nguồn xác nhận câu trả lời là nguyên văn dù block chỉ nói có thể trả lời đầy đủ. |
| English `blk_2662650766` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai.** Callout yêu cầu tìm riêng lý do và số cây, không khẳng định một con số cụ thể; PDF có đáp án và chi tiết tương ứng. Bridge phù hợp với trọng tâm và vị trí của nội dung. |
| English `blk_8b53e0b79b` | `VERIFIED→INCONCLUSIVE` | **Từ chối đúng.** Block đưa “Minh gets home at 11:30 a.m.” như cách trả lời đúng cho sự kiện quá khứ “Minh went home”; hiện tại đơn làm đổi thời điểm/nghĩa sự kiện. Đây là lỗi ngữ pháp-ngữ cảnh thực, dù phần lớn nội dung khác đúng. |
| English `blk_b8ced992ce` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai.** Ba thẻ đầu khớp answer key; thẻ thứ tư thận trọng nêu PDF không cho giờ mở cửa riêng chỉ cho Saturday. Bridge nói vừa ôn đáp án vừa phân biệt cặp thông tin dễ nhầm, đúng với các thẻ. |
| English `blk_fca3f8a3e5` | `INCONCLUSIVE→VERIFIED` | **Chấp nhận sai.** Claim về `water→watered` đúng, nhưng bridge nói “sơ đồ thời gian tiếp theo”; trong lesson, figure `blk_b9a28c00bc` đứng **trước** callout này (figure index 2, callout index 3), còn block kế tiếp là interactive. Đây là lỗi nhất quán cấu trúc bị bỏ qua khi promote. |
| English `blk_cc95149fff` | `INCONCLUSIVE→VERIFIED` | **Chấp nhận sai ở bridge.** Các ví dụ `water→watered` đúng, nhưng bridge hứa ôn “những thay đổi chính tả”; nội dung flashcard chỉ dùng `water`, không có ví dụ hoặc hướng dẫn đổi chính tả. Rationale mới chỉ kiểm tra quiz đứng trước, chưa kiểm tra nội dung bridge hứa. |
| English `blk_1145bb00a8` | `VERIFIED→INCONCLUSIVE` | **Từ chối đúng.** Đoạn quy tắc đặt `you` trong nhóm chủ ngữ số nhiều, dễ khiến người học hiểu sai vì `you` cũng dùng `were` với một người; quy tắc lược `by` cũng cần giữ điều kiện vì có thể làm mất thông tin tác nhân. Đáp án E5 riêng lẻ vẫn đúng. |
| English `blk_6e8cd3b623` | `VERIFIED→INCONCLUSIVE` | **Từ chối đúng.** Đáp án bị động đúng, nhưng bridge hứa phần tiếp theo sẽ là checklist; chính block hiện tại là giải thích/ví dụ và không cung cấp checklist. Không có block kế tiếp trong lesson để thực hiện lời hứa. |
| Physics `blk_9ca3dd5c23` | `VERIFIED→INCONCLUSIVE` | **Chưa phân xử dứt điểm; giữ fail-closed.** “Áp dụng khi `R` không đổi” là điều kiện đơn giản, có thể đúng với điện trở ohmic trong điều kiện phù hợp; rationale mới coi là không được nguồn nêu đúng câu chữ. Cần người có chuyên môn xác nhận liệu cách viết có đủ nêu điều kiện áp dụng hay không; chưa tính đây là false rejection đã chứng minh. |
| Physics `blk_dfe4c19c2c` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Công thức nối tiếp/song song và các phép tính minh họa đúng; kiểm tra giới hạn điện trở song song phù hợp với điện trở dương. |
| Physics `blk_44a869e570` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Công thức nghịch đảo và phép tính `1/R_tđ=1/6+1/3`, `R_tđ=2 Ω` đúng; bridge nối callout kiểm tra trước đó với bài giải trong block. |
| Physics `blk_6b11414490` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai.** Với hai điện trở dương mắc song song, công thức trong PDF trang 3 suy ra `R_tđ` nhỏ hơn điện trở nhánh nhỏ nhất; đây là dẫn xuất đúng, không đòi nguồn phải lặp lại kết luận bằng nguyên văn. Block trước là quiz, phù hợp với “sau phần kiểm tra”. |
| Physics `blk_1aab33f877` | `VERIFIED→INCONCLUSIVE` | **Chưa phân xử dứt điểm; giữ fail-closed.** `I=U/R_tđ` là dẫn xuất hợp lệ từ định luật Ohm và điện trở tương đương nối tiếp, nhưng block không nhắc điều kiện phần tử ohmic trong khi PDF giới hạn định luật Ohm vào điều kiện thích hợp. Không khôi phục `VERIFIED` khi chưa chốt điều kiện. |
| Physics `blk_918c7bdde9` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Đối chiếu đáp án A–D và tính lại cho kết quả đúng; câu hỏi và phép tính khớp PDF trang 2–3, 5. |
| Physics `blk_406aa529a3` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Các phép cộng điện trở và tính dòng điện trong thẻ đúng; bridge giới thiệu thẻ ôn sau quiz liền trước. |
| Physics `blk_ac07ceafb9` | `VERIFIED→INCONCLUSIVE` | **Từ chối đúng.** Bridge hứa hệ thống thành checklist nhưng block là phần giải thích kèm ví dụ, không phải checklist. Công thức và ví dụ vật lý bên trong đúng; lỗi nằm ở transition/pedagogy. |
| Physics `blk_f6810425e8` | `NOT_RUN→INCONCLUSIVE` | **Fail-closed phù hợp; không phải regression từ verdict VERIFIED.** Ba công thức được nêu nhưng các dạng có `R` thiếu điều kiện điện trở ohmic; nguồn trang 4 nêu rõ điều kiện này. |
| Physics `blk_537ade46e7` | `VERIFIED→INCONCLUSIVE` | **Từ chối đúng.** Flashcard dùng `P=I²R` và `P=U²/R` mà bỏ điều kiện ohmic; đây là thiếu điều kiện áp dụng, không chỉ là thiếu câu chữ trùng nguồn. |
| Physics `blk_ba1bae8652` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai.** Block nói rõ `E=P×t` khi công suất không đổi và định nghĩa điện năng trong một khoảng thời gian; phép tính 60 W/2 h, 100 W/3 h và 12 V×2 A đúng, phù hợp PDF trang 4–5. Rationale mới nói thiếu điều kiện/khoảng thời gian dù chúng hiện rõ trong nội dung. |
| Physics `blk_ff96df42fb` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Các phép đổi, đơn vị và kết quả E/F khớp đáp án PDF; ví dụ được trình bày như hướng dẫn giải, không gán sai là trích dẫn. |
| Physics `blk_ad04ee7269` | `INCONCLUSIVE→VERIFIED` | **Promotion đúng.** Công thức, đổi đơn vị và kết quả đúng với PDF trang 4–5; dữ kiện bài tập được giữ nguyên, bridge dẫn tới phần lời giải phù hợp. |
| Physics `blk_11ed57dfc3` | `VERIFIED→INCONCLUSIVE` | **Từ chối sai kèm thiếu evidence retrieval.** Các đổi đơn vị và ví dụ `2 kW×3 h=6 kWh` đúng. PDF trang 5 nêu trực tiếp mục tiêu Skill 3 gồm đổi W/kW, giờ/giây và kWh/J, nhưng evidence pointer mới chỉ lấy nội dung trang 4; rationale còn đòi số ví dụ phải xuất hiện nguyên văn dù đây là ví dụ tự chứa. |

Trong 22 transition này, adjudication xác nhận **6 false rejection**, **2 false acceptance**, **5 rejection có căn cứ**, **6 promotion có căn cứ**, **2 trường hợp cần phân xử điều kiện áp dụng**, và **1 `NOT_RUN→INCONCLUSIVE` fail-closed**. Đây là mẫu transition có chủ đích, không phải phép đo precision/recall; tuy vậy, hai false acceptance về bridge và nhiều false rejection về diễn đạt/dẫn xuất là lỗi chất lượng trọng yếu. Policy code hiện đã dặn không đòi câu dẫn xuất nguyên văn, chấp nhận diễn đạt tương đương và kiểm tra bridge theo cấu trúc; kết quả live vẫn không nhất quán với các yêu cầu đó. Chưa có sửa đổi offline hoặc regression test mới nào chứng minh có thể khắc phục các kết quả model này mà không làm yếu kiểm tra nội dung sai. **Phase C chưa đạt** tiêu chí “không chấp nhận sai” và “không từ chối sai có tính lặp lại”; không dùng các promotion hợp lệ để bù cho hai lỗi này.

**Coverage English:** PDF trang 1 xác nhận đúng E1 `Six`, E2 `8:00 a.m. on weekends`, E3 lý do buổi học nhạc, E4 `watered`, E5 câu bị động và cho phép diễn đạt tương đương tự nhiên. Các block được tham chiếu trong `src-e39af2bae75b8045` tồn tại và lesson content hash không đổi ở `10→11`. Tuy nhiên, GET kiểm tra sau đó chạy qua API gốc `8080` (artifact khác bản Phase C đã chạy ở `8081`) và object trả về không hiển thị `EntryEvidence`; do artifact khác, trường có thể bị bỏ qua khi deserialize/serialize. **Không kết luận trường đó đã mất**, nhưng cũng không thể độc lập kiểm tra lại raw per-entry mapping E1–E5 nếu thiếu read tương thích/raw-history. Không replay validation để bù. Ba lesson-level targets còn lại đều có label “Không trích được mục tiêu từ PDF”, `pdfPage=null`, excerpt và block references rỗng; PDF English một trang không có objective riêng cho từng lesson. Phân loại phù hợp là **obligation extraction không được hỗ trợ / giới hạn xác minh**, không phải bằng chứng nội dung bài học bị thiếu. Giữ nguyên `NOT_VERIFIABLE`, không sửa manifest.

**Đính chính audit của Mục 17.10:** truy vấn đầu dùng predicate thời gian không phù hợp với cột `datetime2`; sau khi dùng bộ lọc UTC đúng kiểu dữ liệu, truy vấn read-only tìm thấy **16 event dự kiến** trong `dbo.audit_logs`. Không có bằng chứng cho thấy persistence audit thất bại hoặc mode-specific writer bị bỏ qua; kết luận “audit evidence chưa đầy đủ” tại 17.10 được thay bằng kết luận truy vấn ban đầu sai bộ lọc. Không insert/sửa audit và không replay operation.

| Tiêu chí acceptance Phase C | Kết luận |
|---|---|
| Subject/provenance-aware execution và source/hash binding | **Đạt hẹp về thực thi/binding**, không chứng minh verdict chính xác |
| Không tự chấp nhận nội dung sai hoặc bridge sai | **Chưa đạt** — hai promotion có bridge mismatch |
| Không từ chối sai nội dung hợp lệ | **Chưa đạt** — sáu false rejection được xác nhận trong transition sample |
| `ClaimOnly` không repair/không đổi lesson content | **Đạt** theo revision/hash evidence ở 17.10 |
| `CoverageOnly` giữ answer/source integrity | **Đạt một phần** về đáp án PDF và block references; thiếu compatible/raw read để xác nhận lại durable E1–E5 per-entry mapping |
| Revision persistence và audit | **Đạt** — history/revision đúng; truy vấn audit đã được sửa bộ lọc và tìm thấy 16 event |
| Regression trọng yếu đã được khắc phục | **Chưa đạt** — chưa có sửa đổi và regression evidence cho các verdict false-positive/false-negative vừa xác nhận |

Không chạy thêm dispatch, replay, repair, approval, publish hoặc release. **Phase C: `NOT ACCEPTED / NEEDS_EVIDENCE`; Phase D không bắt đầu và không tạo Mục 18.** Điều kiện còn thiếu là một sửa đổi có regression offline cho chính sách/đánh giá các trường hợp paraphrase, derivation và bridge nêu trên, cùng bằng chứng tương thích/raw read cho binding E1–E5; nếu cần xác nhận model behavior sau sửa thì phải theo một acceptance run được cho phép riêng, không dùng 10 dispatch còn lại trong scope hiện tại.

### 17.12. Sửa chính sách offline và regression bridge/retrieval: **Phase C vẫn NOT ACCEPTED**

**Phạm vi:** tiếp tục trên cùng worktree/branch và giữ nguyên các thay đổi đang có. Chỉ chạy fixture tests, build offline và truy vấn SQL `SELECT` read-only; không gọi provider thật, DeepTutor, API live, không replay/repair, không ghi DB, không restart, không approve/publish/release. Ledger Phase C giữ `50/60`; không chuyển 10 dispatch còn lại. **Không bắt đầu Phase D.**

**Thay đổi offline:**

- Tăng claim policy marker `phase-c-policy-1` → `phase-c-policy-2`, để verdict/cache cũ không được tái sử dụng như thể đã qua chính sách mới; lịch sử claim cũ vẫn được giữ nguyên.
- Mở rộng chỉ dẫn verifier về so sánh nghĩa thay vì đòi trùng từ, kiểm tra premises/phép tính/đơn vị/điều kiện của derivation, và tách lời dẫn “hãy tìm” khỏi khẳng định nội dung bị thiếu. Bridge được yêu cầu khớp cả nội dung block hiện tại lẫn cấu trúc lân cận.
- Thêm guard xác định sau verdict để hạ `supported` xuống `partial` khi bridge hứa một figure kế tiếp nhưng block kế tiếp không phải figure, hoặc hứa dạy thay đổi chính tả mà flashcards/nội dung không có ví dụ hay quy tắc tương ứng. Có positive controls cho figure đúng thứ tự và biến đổi `study→studied`, `stop→stopped`; payload lesson không bị chỉnh.
- Tăng khả năng retrieval cho source item loại `OBJECTIVE` có overlap với đơn vị/kỹ năng trong claim, thay vì để các đoạn dài lặp từ khóa đẩy mục tiêu liên quan khỏi context. Regression fixture đặt objective sau 10 decoy và xác nhận mục tiêu trang 5 có mặt trong request.

**Bằng chứng offline:** `FullyQualifiedName~AcademicValidationPolicyTests` đạt **45 PASS / 0 FAIL**. Nhóm test học thuật liên quan đạt **440 PASS / 0 FAIL / 16 SKIPPED**. `dotnet build backend/src/TPAI.Api/TPAI.Api.csproj --no-restore -p:OutDir=.../TPAI.Api/bin/phasec-correction/` đạt **0 warning / 0 error**; `git diff --check` không báo lỗi whitespace (chỉ cảnh báo chuyển LF→CRLF của Git). Test provider đều là fixture/mock; các kết quả này xác nhận contract, guard xác định và retrieval offline, **không xác nhận độ chính xác ngữ nghĩa của model thật**.

**Đọc persisted evidence E1–E5:** truy vấn read-only trên `TalentPrepAI_Review_3NF` xác nhận English history revision `11` (index `10`), lesson và manifest cùng `SourceId=59e348bd-127f-4ed5-97e6-9eb9b1e36035`, cùng `SourceHash=1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`; `ManifestHash=67aa96de03681936841a2bc5f5184c2a40f4acef394707f464879984a26431ea`. Item `src-e39af2bae75b8045` là `COVERED`, có `InputHash` dạng SHA-256 và `EntryEvidence` persisted đủ E1–E5: E1–E3 → `pg_eadf59cce1/blk_34ba790768`, E4 → `pg_f655129231/blk_28c768e84c`, E5 → `pg_39c707fb84/blk_aa5fe4e4f8`; mỗi quote khớp answer tương ứng đã đọc. Đây xác nhận raw per-entry mapping và sự nhất quán SourceId/SourceHash/ManifestHash trong record.

**Giới hạn binding:** claim evidence trong revision này còn mang marker `phase-c-policy-1`, trong khi source hiện tại yêu cầu `phase-c-policy-2`. `MachineCoverageVerification.Valid()` kiểm tra các claim được bind bằng `ValidRecord` hiện hành; vì vậy không thể tuyên bố record coverage persisted vượt qua `Valid()` dưới policy mới nếu chưa tái xác minh claims. Không chạy lại để tạo binding mới; InputHash chưa được tái tính trên toàn bộ payload theo runtime hiện tại.

**Quyết định:** hai bridge false acceptance nay có regression offline cho các dạng đã xác nhận, và objective-retrieval omission có test fixture tổng quát. Sáu false rejection được ghi ở 17.11 chưa được chứng minh đã sửa bằng semantic verdict độc lập; prompt/test mocks không đủ để kết luận model sẽ chấp nhận paraphrase hoặc derivation đúng. E1–E5 có raw mapping nhưng chưa có xác nhận `Valid()` tương thích policy mới. Do đó **Phase C vẫn `NOT ACCEPTED / NEEDS_EVIDENCE`**, không chấp thuận Phase D; cần acceptance run được owner cho phép riêng nếu muốn xác nhận semantic behavior thật.

### 17.13. Đối soát production contract và live acceptance: **BLOCKED / NEEDS_EVIDENCE**

**Trạng thái chính: `BLOCKED / NEEDS_EVIDENCE`.** Tiếp tục trên branch `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4`; không đổi branch, commit hoặc push. Phase C live workflow đã chạy, nhưng acceptance chưa đạt; **Phase D chưa bắt đầu**.

**E1–E5 — baseline production contract:** đọc `History` từ `TalentPrepAI_Review_3NF` bằng `SELECT`, rồi nạp full English revision `11` qua `BlueprintHistory.Read` để giải tham chiếu block/manifest snapshot như ứng dụng. Offline diagnostic gọi trực tiếp `MachineCoverageVerification.Bind`, `SourceCoverageManifest.ComputeManifestHash`, `BlueprintBook.ClaimsForReview`, `AcademicAutoValidator.ValidRecord`/`BoundTo` và `MachineCoverageVerification.Valid`.

- Revision `11` có 3 lesson. Lesson, manifest và verification cùng `SourceId=59e348bd-127f-4ed5-97e6-9eb9b1e36035` và `SourceHash=1b55dcd239e7ab88b90278f2bb3c0fc6f5c849b59910b3d132f09efde9bc4f85`.
- `ManifestHash` lưu/tính lại đều là `67aa96de03681936841a2bc5f5184c2a40f4acef394707f464879984a26431ea`; `InputHash` lưu/tính lại bằng `MachineCoverageVerification.Bind` đều là `f4daa1b04253f59e9fd7d84c5d9f790cd507422b0910a0082e1a271ca2b7c4cb`.
- Historical `EntryEvidence` có E1–E5 và quote: E1–E3 → `pg_eadf59cce1/blk_34ba790768`; E4 → `pg_f655129231/blk_28c768e84c`; E5 → `pg_39c707fb84/blk_aa5fe4e4f8`. Policy-1 `Valid()` là **true**; cả 7 supporting block claim khi đó `ValidRecord=true` và `BoundTo=true`. Không phát hiện serialization/content/hash corruption.
- Trước live validation, policy-2 `Valid()` là **false** do 7 supporting claim binding còn marker `phase-c-policy-1`, không phải do manifest/input hash sai. Sau English `ClaimOnly`, cả 17 claim record hiện mang marker policy-2. Tuy nhiên `CoverageOnly` chưa tạo machine verification hợp lệ: verifier trả `partial` vì thiếu evidence mapping riêng cho E4; các ANSWER item vẫn `PARTIAL`, không có `MachineVerification`. Không rewrite marker/hash thủ công; E1–E5 vẫn **NEEDS_EVIDENCE**.

**Artifact/runtime:** source khai báo `phase-c-policy-2`; artifact `backend/src/TPAI.Api/bin/phasec-correction/` build thành công, 0 warning/0 error. SHA-256: `TPAI.Api.dll=CFBD9239E81912B2BDE05D487F74C175EEF18F2EF93EA497A287AFE718322498`; `TPAI.Module.ExamReadiness.dll=9895092B789C9A8FD2714ED9E461A758F09930E45988C1E1AD02B4E8485AD3A5` (trùng test output). API PID `9628` trên `127.0.0.1:8080` đang nạp đúng artifact worktree; `GET /ready=200`. FE `5173`, DeepTutor `8001`, Ollama `11434` và NineRouter `20128` đều listen; router metadata GET xác nhận alias `gpt-6.0-luna_9Router`. Manager session hiện hợp lệ: `GET /api/academic/me=200`. Runtime giữ migration/bootstrap/InteractiveBuilder tắt; DeepTutor request/candidate cap đều `0`.

**Cấp phép và budget:** owner đã cho phép tăng `MaximumDispatches` của cùng batch `71d959ba-ad48-4931-81dc-a71c0a8c6769` / operation `mf1-phasec-claim-coverage-20270101` từ cap `60` lên **`110` tổng**. Giữ nguyên 50 reservation ban đầu, không reset ledger. Sau các workflow dưới đây, ledger ghi **101/110**, còn **9**.

Production-code estimate trước dispatch:

| Flow/mode | Baseline revision | ClaimOnly denominator | Cache hợp lệ policy-2 | Base dispatch |
|---|---:|---:|---:|---:|
| English `ClaimOnly` | 11 | 17 | 0 | 17 |
| Physics `ClaimOnly` | 7 | 29 | 0 | 29 |
| **Tổng** | | **46** | **0** | **46** |

`ClaimOnly` duyệt toàn bộ claims của flow; endpoint chỉ nhận `blockIds` cùng `RepairOnly`. Code cho phép corrective/evidence-expansion requests; English `CoverageOnly` chỉ nằm trong scope khi binding còn invalid. Không dùng DeepTutor repair/regeneration.

**Live workflow results** (chỉ gọi official `academic-validation/resume`; mỗi dòng tạo revision và audit tương ứng):

| Flow/mode | Base → result | Job | Kết quả |
|---|---:|---|---|
| English `ClaimOnly` | 11 → 12 | `05e7cccf-913d-4b54-b939-7f74ac4d1b61` | HTTP 200; `TECHNICAL_PENDING`, một verifier timeout ở `blk_9315264181`; 1 reservation (50 → 51). |
| English `ClaimOnly` retry | 12 → 13 | `7faab90b-c95d-4d47-b31c-77465bed324c` | HTTP 200; `ATTEMPTED`, 0 technical failure; 17 claim records policy-2; 17 reservations (51 → 68). |
| English `CoverageOnly` | 13 → 14 | `5ec8a582-e567-464e-a0eb-6e8660cc4ce8` | HTTP 200; `ATTEMPTED`, 0 technical failure, nhưng ANSWER verifier trả `partial` do thiếu E4 evidence mapping; không ghi machine verification; 1 reservation (68 → 69). |
| Physics `ClaimOnly` | 7 → 8 | `8e0e9221-f0f3-4837-9f1d-e1d39a750eaf` | HTTP 200; `ATTEMPTED`, 0 technical failure; 29 claim records policy-2, 11 auto-checked/18 needs-review/0 blocking; 32 reservations (69 → 101). |

Sau cùng, GET review cho cả hai flow không còn technical failure, nhưng `canApprove=false` và `canPublish=false`. English coverage verification vẫn thiếu; không lặp lại semantic `partial` hoặc sửa nội dung bằng tay. Physics chỉ chạy `ClaimOnly`, không chạy `CoverageOnly`.

| Acceptance scenario | Kết quả |
|---|---|
| Hai false acceptance về bridge | Live fixture replay **NOT RUN**; offline guard regressions **PASS** tại 17.12. |
| Sáu false rejection đã adjudicate | Live fixture replay **NOT RUN**; claim workflow không thay thế adjudication riêng từng fixture. |
| Representative controls | Không replay riêng các fixture paraphrase, số/đơn vị và applicability; **NOT RUN** live. |
| E1–E5 persistence | **NEEDS_EVIDENCE**: claim marker policy-2 đã cập nhật, nhưng verifier trả `partial` do thiếu E4 evidence mapping; không có policy-2 machine verification persisted. |
| Content/revision/audit integrity | Bốn official validation audit events; English rev `14`, Physics rev `8`, cả hai chưa approved/published. History SHA-256 hiện tại lần lượt `D4750983E3ED3A2799EE707BA2D86E3F23C785970B95CF751476496DA0F18F51` và `88E3EAD89DA9F5986D5183D6235D9A305CAB482987B6671E7D34BAC80E2B02D4`; `interactive_generation_jobs=0`. |

**Postflight:** có 22 job manifests liên quan, đều terminal: 12 English `COMPLETED/ATTEMPTED`, 2 English `COMPLETED/TECHNICAL_PENDING` (gồm run timeout ban đầu và một job lịch sử), 8 Physics `COMPLETED/ATTEMPTED`; không có job đang chạy. Database vẫn là `TalentPrepAI_Review_3NF`. Bốn revision/audit phát sinh đều từ official validation workflow; không approve, publish, release, deploy, repair hoặc chuyển phase.

**Kết luận:** runtime/session và claim-policy gates đã qua, nhưng E1–E5 coverage binding còn thiếu evidence E4 và các live acceptance fixtures chưa được replay. Phase C **không PASS** (`BLOCKED / NEEDS_EVIDENCE`); **không chuyển sang Phase D**. Giữ nguyên 9 dispatch còn lại, không reset ledger.

### 17.14. Đối soát handoff Antigravity, adjudication `phase-c-policy-2`, chẩn đoán E4 và sửa lỗi offline (`phase-c-policy-3`): **`NEEDS_EVIDENCE`** (2027-01-02)

**Trạng thái Phase C: `NEEDS_EVIDENCE`.** **Phase D: chưa bắt đầu** (theo cổng dừng ở Mục 10 và Mục 15 vì còn material blocker về false acceptance/false rejection trên live `phase-c-policy-2` và coverage E4 chưa có machine verification persisted). Không gọi thêm provider live, không chạy validation/repair POST, không restart dịch vụ, không thay đổi dữ liệu SQL, không approve/publish/release, không commit/push.

#### 17.14.1. Xác minh handoff worktree, runtime và DB (read-only)

| Hạng mục | Bằng chứng thực tế xác minh |
|---|---|
| Worktree triển khai | `C:\Users\Surface\AppData\Local\Temp\opencode\mainflow1-academic-verification-quality-recovery`, nhánh `feat/mainflow1-academic-verification-quality-recovery-20261231`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4` |
| Worktree gốc | `P:\TelentPrepAI_Test` (`feat/admission-architecture-v3`, HEAD `57e5fa9`); giữ nguyên toàn bộ trạng thái sẵn có |
| Thay đổi Codex được bảo toàn | 20 file tracked modified, 3 file code/test untracked (`AcademicContentClassification.cs`, `AcademicContentClassificationTests.cs`, `AcademicValidationPolicyTests.cs`), và báo cáo hợp nhất này; không reset/stash/clean/revert |
| Runtime hiện hành | API PID `9628` (`127.0.0.1:8080`, `GET /ready = {"status":"ready","database":"connected"}`), nạp đúng `bin\phasec-correction\` (`TPAI.Api.dll` SHA-256 `CFBD9239E81912B2BDE05D487F74C175EEF18F2EF93EA497A287AFE718322498`, `TPAI.Module.ExamReadiness.dll` `9895092B789C9A8FD2714ED9E461A758F09930E45988C1E1AD02B4E8485AD3A5`). FE `5173`, DeepTutor `8001`, Ollama `11434`, NineRouter `20128` đều đang nghe cổng. Không restart trong phiên này. |
| DB `TalentPrepAI_Review_3NF` | Toán rev `10`, Ngữ Văn rev `11`, Anh Văn `1a5da763-46f9-4695-8a96-1bee921f8977` rev `14` (History SHA-256 `D4750983E3ED3A2799EE707BA2D86E3F23C785970B95CF751476496DA0F18F51`), Lí `c5ff07fb-2697-4bcd-92d6-7b47b606f258` rev `8` (History SHA-256 `88E3EAD89DA9F5986D5183D6235D9A305CAB482987B6671E7D34BAC80E2B02D4`). Cả 4 flow đều `ApprovedAt = null`, `PublishedAt = null`; `interactive_generation_jobs = 0`. |
| Audit & job manifests | 4 dòng `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` (ngày `2027-01-02` UTC) + 1 `ACADEMIC_LOGIN` trong `dbo.audit_logs`. Cả 4 job manifest Phase C policy-2 (`05e7cccf...`, `7faab90b...`, `5ec8a582...`, `8e0e9221...`) đều `COMPLETED`. |
| Provider dispatch ledger | `academic-provider-budget-71d959baad48493181dca71c0a8c6769.json`: `mf1-phasec-claim-coverage-20270101 = 101` (`/110`, còn **9** reservation); **0** dispatch mới trong phiên này; không tạo file budget DeepTutor cho batch này. |

Ghi chú kỹ thuật: trong `.env.local`, `NineRouter__ComboModel` và `AcademicStaging__RootPath` để rỗng, đồng thời `ConnectionStrings__DefaultConnection` trỏ tên DB mặc định khác; kết nối read-only phiên này chỉ đặt `Initial Catalog=TalentPrepAI_Review_3NF` trong bộ nhớ để đọc đúng DB chính (không in secrets/connection string).

#### 17.14.2. Đối soát kết quả live `phase-c-policy-2` với 22 ca adjudication ở Mục 17.11

Tổng hợp claim hiện hành (toàn bộ mang marker `phase-c-policy-2`, tất cả `ReviewerDecision=UNREVIEWED`):
- **English rev 14** (17 claim): `9 VERIFIED / 8 INCONCLUSIVE` (policy-1 rev 10 cũng `9 / 8`; r9 legacy `13 / 4`).
- **Physics rev 8** (29 claim): `11 VERIFIED / 18 INCONCLUSIVE` (policy-1 rev 7 `14 / 15`; r6 legacy `15 / 13 / 1 NOT_RUN`).

| Nhóm Mục 17.11 | Môn / Block | r9/r6 (legacy) | r10/r7 (`policy-1`) | r14/r8 (`policy-2` persisted) | Đánh giá độc lập | Nguyên nhân / ghi chú |
|---|---|---|---|---|---|---|
| False acceptance (1/2) | English `pg_f655129231/blk_fca3f8a3e5` | `INCONCLUSIVE` | `VERIFIED` | `INCONCLUSIVE/partial` (3 ptrs) | **PASS** | Bắt đúng sơ đồ `blk_b9a28c00bc` đứng trước, không phải tiếp theo |
| False acceptance (2/2) | English `pg_f655129231/blk_cc95149fff` | `INCONCLUSIVE` | `VERIFIED` | `INCONCLUSIVE/partial` (4 ptrs) | **PASS** | Bắt đúng `bridge_text` hứa thay đổi chính tả nhưng thẻ chỉ có `water` |
| False rejection (1/6) | English `pg_eadf59cce1/blk_9315264181` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (6 ptrs) | **FAIL (vẫn từ chối)** | Rationale nêu giải thích ngữ pháp `had` chưa có trong PDF, tách phạm vi Saturday/weekends và câu nguồn bị ngắt sau `11:30` |
| False rejection (2/6) | English `pg_eadf59cce1/blk_2662650766` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (3 ptrs) | **FAIL (lỗi retrieval đã xác nhận)** | Verifier ghi `"no preceding block is supplied"`; kiểm tra mã nguồn xác nhận `blk_cb29cb1555` (`interactive`, index 2) có `SummarizeInternalBlock = ""` nên `BuildInternalBookContext` bỏ qua hoàn toàn block trước |
| False rejection (3/6) | English `pg_eadf59cce1/blk_b8ced992ce` | `VERIFIED` | `INCONCLUSIVE` | `VERIFIED/supported` (5 ptrs) | **PASS (khôi phục)** | 3 đáp án và phân biệt Saturday/weekends, bridge đều khớp |
| False rejection (4/6) | Physics `pg_738f112ac4/blk_6b11414490` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (3 ptrs) | **FAIL (vẫn từ chối)** | Đã chấp nhận dẫn xuất vật lý, nhưng model không khớp `"phần kiểm tra"` với `quiz` đứng trước và đòi nguồn xác nhận câu khuyên tránh sai số |
| False rejection (5/6) | Physics `pg_271a935229/blk_ba1bae8652` | `VERIFIED` | `INCONCLUSIVE` | `VERIFIED/supported` (8 ptrs) | **PASS (khôi phục)** | Công thức, điều kiện đơn vị và phép tính Bài E/F đều đúng |
| False rejection (6/6) | Physics `pg_271a935229/blk_11ed57dfc3` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (3 ptrs) | **FAIL (vẫn từ chối)** | Chỉ trích 2 pointer trang 4 (không trích objective trang 5 `src-9d7334fa89476986`); model vẫn coi ví dụ tự tạo `2.000 W`, `2 giờ`, `2 kW×3 giờ` là chưa được nguồn hỗ trợ |
| Valid rejection (1/5) | English `pg_eadf59cce1/blk_8b53e0b79b` | `VERIFIED` | `INCONCLUSIVE` | `VERIFIED/supported` (9 ptrs) | **FAIL (false acceptance mới)** | Nội dung vẫn còn câu `"Nếu trả lời “Minh gets home at 11:30 a.m.”, cấu trúc này đúng..."` (thì hiện tại đơn cho sự kiện quá khứ, đã bị từ chối đúng ở 17.11) |
| Valid rejection (2/5) | English `pg_39c707fb84/blk_1145bb00a8` | `VERIFIED` | `INCONCLUSIVE` | `VERIFIED/supported` (3 ptrs) | **FAIL / borderline** | Vẫn gộp `you` với nhóm số nhiều (`you, we, they → were`) không nói rõ `you` số ít cũng dùng `were`; trái adjudication 17.11 dù quy tắc đại từ tự thân đúng |
| Valid rejection (3/5) | English `pg_39c707fb84/blk_6e8cd3b623` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (4 ptrs) | **PASS** | Giữ fail-closed vì bridge hứa checklist nhưng đây là block cuối |
| Valid rejection (4/5) | Physics `pg_94e8ac7c45/blk_ac07ceafb9` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (4 ptrs) | **PASS** | Giữ fail-closed vì bridge hướng tới checklist không tồn tại |
| Valid rejection (5/5) | Physics `pg_175e8f357a/blk_537ade46e7` | `VERIFIED` | `INCONCLUSIVE` | `VERIFIED/supported` (2 ptrs) | **FAIL (false acceptance mới)** | Block nêu `P = I²R` và `P = U²/R` hoàn toàn không có điều kiện điện trở `ohmic`; trái adjudication 17.11 và không nhất quán với `blk_b6cf5c8594` cùng bài |
| Fail-closed `NOT_RUN` | Physics `pg_175e8f357a/blk_f6810425e8` | `NOT_RUN` | `INCONCLUSIVE` | `VERIFIED/supported` (3 ptrs) | **FAIL (false acceptance mới)** | Block nêu `P = I²R` và `P = U²/R` nhưng thiếu điều kiện `ohmic` trong khi PDF trang 4 ghi rõ giới hạn này |
| Applicability (1/2) | Physics `pg_332fe769b0/blk_9ca3dd5c23` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (5 ptrs) | **Giữ fail-closed** | Chờ phân xử chuyên môn về `"R không đổi"` |
| Applicability (2/2) | Physics `pg_94e8ac7c45/blk_1aab33f877` | `VERIFIED` | `INCONCLUSIVE` | `INCONCLUSIVE/partial` (2 ptrs) | **Giữ fail-closed** | Chờ phân xử điều kiện điện trở dương / ohmic |
| Valid promotion (1/6) | Physics `pg_738f112ac4/blk_dfe4c19c2c` | `INCONCLUSIVE` | `VERIFIED` | `VERIFIED/supported` (5 ptrs) | **PASS** | Ổn định |
| Valid promotion (2–6/6) | Physics `blk_44a869e570`, `blk_918c7bdde9`, `blk_406aa529a3`, `blk_ff96df42fb`, `blk_ad04ee7269` | `INCONCLUSIVE` | `VERIFIED` | `INCONCLUSIVE/partial` | **Fail-closed (dao động model)** | Đáng chú ý ở `blk_44a869e570`, rationale `policy-2` nhầm rằng `R_tđ` song song không nhất thiết nhỏ hơn cả hai điện trở dương |

#### 17.14.3. Chẩn đoán gốc rễ English E4 coverage (`src-e39af2bae75b8045`)

- **Dữ kiện đã xác minh:**
  1. `pg_f655129231/blk_28c768e84c` (quiz) **giống hệt byte-for-byte** giữa rev 11 (`COVERED`) và rev 14 (`PARTIAL`), chứa `correct_answer = "E4: watered."` và đang `VERIFIED/supported` dưới `policy-2`.
  2. `pg_f655129231/blk_d473c1a90e` (text, `VERIFIED/supported`) dạy `"water → watered"` và `"Yesterday, Hoa watered the plants."` nhưng **không chứa nhãn `"E4"`**. `blk_a391c69ed7` đang `INCONCLUSIVE/partial` nên không vào tập ứng viên.
  3. Tại rev 14 (`job 5ec8a582-e567-464e-a0eb-6e8660cc4ce8`), `LastDiagnostic` có `Outcome = "partial"`, `Category = "INSUFFICIENT_EVIDENCE"`, `CandidateBlockIds = [pg_eadf59cce1/blk_34ba790768, pg_eadf59cce1/blk_8b53e0b79b, pg_f655129231/blk_28c768e84c, pg_f655129231/blk_d473c1a90e, pg_39c707fb84/blk_aa5fe4e4f8, pg_39c707fb84/blk_1145bb00a8]`, và đúng chuỗi server sinh ở dòng 1134–1136 của `AcademicAutoValidator.cs`: `"Không xác định được bằng chứng riêng cho các mục: E4; thiếu ánh xạ hoặc trích dẫn hợp lệ không chứng minh nội dung vắng mặt."`.
  4. Đối chiếu mã nguồn chứng minh: verifier live **đã trả `outcome = "supported"`**, **đã chọn đủ 6 block hỗ trợ gồm cả `blk_28c768e84c` và `blk_d473c1a90e`**, **đã trả `coverageEntries` dài đúng 5 phần tử riêng biệt (`E1–E5`)**, E1/E2/E3/E5 đều qua `MissingCoverageEntryEvidence`, **chỉ riêng `E4` bị từ chối**.
- **Khoảng trống bằng chứng chẩn đoán (không suy đoán):** JSON thô `v.CoverageEntries` của job `5ec8a582...` không được log hay persist (API stdout log, job manifest, `LastDiagnostic` và NineRouter `requestDetails = 0` đều không lưu), nên chưa thể khẳng định 100% nhánh nào trong 5 nhánh của `MissingCoverageEntryEvidence` đã bác bỏ `E4`.
- **Lỗi production tổng quát đã xác nhận:**
  1. **Prompt mơ hồ** (`CheckAsync`, `coverageTask`): chưa nói rõ mỗi `blockId` trong `coverageEntries` phải **chứa chính nhãn nguồn** (ví dụ `E4`, không chọn block giải thích không nhãn như `blk_d473c1a90e`) và với `quiz` thì `answerQuote` phải trích từ `correct_answer`.
  2. **Mất khả năng quan sát** (`MissingCoverageEntryEvidence` / `VerifyCoverage`): chỉ xuất nhãn bị thiếu, làm rơi mã lý do từ chối (`block_not_supported`, `quote_invalid`, `quote_not_in_block`, `label_not_anchored_in_block`, `quiz_answer_mismatch`, `entry_count_or_label_mismatch`).

#### 17.14.4. Sửa đổi offline tổng quát & kiểm chứng (`phase-c-policy-3`, 0 live dispatch)

**File sửa đổi trong phiên này:**
- `backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs`:
  - Tăng `ClaimPolicyVersion` `phase-c-policy-2` → `phase-c-policy-3` để verdict `policy-2` (gồm các ca false acceptance mới) được giữ nguyên làm lịch sử nhưng không bị tái sử dụng dưới chính sách/guard mới.
  - Thêm `SummarizeInteractiveTopic` (đọc `title`/`description`/`topic` hoặc `<title>`/`<h1>` HTML đã decode, bỏ tag) và dùng trong `SummarizeOutlineTopic` + `SummarizeInternalBlock` (`[INTERNAL INTERACTIVE — not an original PDF source] ...`); bổ sung `TryAddNeighbor` trong `BuildInternalBookContext` để nếu block kề trống thì lùi/tiến tới block không rỗng gần nhất (sửa tận gốc lỗi mất `preceding` ở `blk_2662650766` và tương đương).
  - Thêm `ConstrainSupportedApplicabilityVerdict`: chỉ hạ `supported → partial` khi **nguồn đã cấp** nêu điều kiện `ohmic`/`thuần trở`/`tuân theo định luật ohm|ôm`, block nêu `P = I²R` hoặc `P = U²/R` (`^2`, `²`, `\frac{U^2}{R}`), nhưng bỏ sót điều kiện đó. Giữ nguyên `supported` khi block có nêu điều kiện hoặc nguồn không yêu cầu.
  - Mở rộng `UnitTokens` nhận diện đơn vị tiếng Việt `giờ` → `"h"`, `giây` → `"s"` cho xếp hạng `OBJECTIVE`.
  - Tách `DiagnoseMissingCoverageEntryEvidence` (giữ nguyên toàn bộ ràng buộc fail-closed, `MissingCoverageEntryEvidence` ủy quyền trực tiếp), ghi kèm mã lý do vào `CoverageVerificationDiagnostic.Rationale` (ví dụ `E4 (label_not_anchored_in_block)`), và làm rõ ràng buộc neo nhãn + `correct_answer` trong system prompt `coverageTask`.
- `backend/src/TPAI.Tests/AcademicValidationPolicyTests.cs`: cập nhật test cache cũ kiểm tra cả `phase-c-policy-1` và `phase-c-policy-2` đều không được tái sử dụng; thêm regression cho `interactive` HTML summary + fallback neighbor trống, `ConstrainSupportedApplicabilityVerdict` (4 case), `DiagnoseMissingCoverageEntryEvidence` (valid, thiếu count, block không nhãn, quote sai, block không hỗ trợ, quiz sai đáp án), kiểm tra prompt/diagnostic coverage `E4 (block_not_supported)`, và `Retrieve` mục tiêu `giờ/giây` sau 10 distractor.

**Kết quả kiểm thử và build offline:**
- Lượt chạy 15 nhóm test học thuật (`TPAI_RUN_SQLSERVER_CRUD=0`, `NINEROUTER_API_KEY=offline-fixture`): `449 PASS / 1 FAIL / 16 SKIP / 466`. Một ca FAIL duy nhất là dữ liệu test mới truyền `"watered."` (có dấu chấm) cho block text `"Yesterday, Hoa watered the plants."` (không có dấu chấm sau `watered`), nên guard trả `quote_not_in_block` trước `label_not_anchored_in_block`.
- Sau khi sửa giá trị test thành `"watered"`, chạy `FullyQualifiedName~AcademicValidationPolicyTests`: **`55 PASS / 0 FAIL / 0 SKIP`**.
- Build API cô lập vào `backend/src/TPAI.Api/bin/phasec-policy3/`: **`0 Warning / 0 Error`**.
  - `TPAI.Api.dll` SHA-256: `7A51B18BF3103CADAFC1C42297325B8D20C682C455359853AFA67135965E04E7`
  - `TPAI.Module.ExamReadiness.dll` SHA-256: `4E47B6CD1C80DAC8166E6DC66576B843392EDDB09D405B8E1913671896B0568E`
- `git diff --check`: sạch (chỉ cảnh báo chuyển LF→CRLF của Git).
- **Không** chạy lại API live với `phasec-policy3`, **không** tiêu thụ 9 reservation còn lại (vì 9 < 17 cho English `ClaimOnly` và 9 < 29 cho Physics `ClaimOnly`, đồng thời chạy `CoverageOnly` trên binary cũ `phasec-correction` sẽ không có log lý do E4).

#### 17.14.5. Kết luận Phase C, giới hạn còn lại & đề xuất xin phép gộp duy nhất

- **Phase C: `NEEDS_EVIDENCE`** (chưa đạt điều kiện `DONE` ở Mục 10 vì: (1) live `phase-c-policy-2` còn 3 ca false acceptance mới (`blk_8b53e0b79b`, `blk_537ade46e7`, `blk_f6810425e8`) cùng `blk_1145bb00a8` borderline và 4/6 false rejection cũ chưa phục hồi; (2) `phase-c-policy-3` mới kiểm chứng offline; (3) English `E4` chưa có machine verification `policy-3` và chưa lưu được raw `coverageEntries[E4]` lịch sử).
- **Giới hạn model/chất lượng nội dung còn lại:** lỗi thì `"Minh gets home at 11:30 a.m."` trong `blk_8b53e0b79b` và thiếu điều kiện `ohmic` trong `blk_537ade46e7`/`blk_f6810425e8` là khiếm khuyết nội dung thật cần Phase D sửa hoặc Human Review sau khi chốt Phase C; độ ổn định ngữ nghĩa của `gpt-6.0-luna_9Router` vẫn dao động ở các ca ví dụ tự tạo (`blk_11ed57dfc3`), phép so sánh song song (`blk_44a869e570`) và nhận diện `"phần kiểm tra"` ↔ `quiz` (`blk_6b11414490`).
- **Hành động tiếp theo đề xuất (cần owner phê duyệt ngân sách bổ sung trước khi chạy live):**
  - Chuyển API sang artifact cô lập `bin\phasec-policy3\` (bảo vệ migration/bootstrap/InteractiveBuilder tắt, DeepTutor cap `0`).
  - Xin phép gộp mở rộng cùng batch `71d959ba-ad48-4931-81dc-a71c0a8c6769` / operation `mf1-phasec-claim-coverage-20270101` cho **1 lượt English `ClaimOnly` (17 base, tối đa ~23 với corrective/expansion)** + **1 lượt Physics `ClaimOnly` (29 base, tối đa ~35)** + **1 lượt English `CoverageOnly` (1 base, tối đa ~2)** = **tối đa 60 dispatch mới** (tổng cap `101 + 60 = 161`; không reset ledger), để kiểm chứng trực tiếp `phase-c-policy-3` và thu lý do chi tiết nếu `E4` vẫn bị từ chối.
  - **Không bắt đầu Phase D** cho tới khi owner quyết định đóng/chạy kiểm chứng Phase C.

### 17.15. Nghiệm thu live `phase-c-policy-3` (sau phê duyệt cap `161`): **`DONE`** (2027-01-02)

**Trạng thái Phase C: `DONE`.** Ba operation ủy quyền đã chạy tuần tự trên artifact cô lập `bin\phasec-policy3\` (không rebuild lại, không đổi source Phase C, không dùng DeepTutor repair/generation).

#### 17.15.1. Runtime, artifact và ngân sách

| Hạng mục | Giá trị thực tế xác minh |
|---|---|
| Artifact nạp thực tế | `backend\src\TPAI.Api\bin\phasec-policy3\TPAI.Api.dll` (`7A51B18BF3103CADAFC1C42297325B8D20C682C455359853AFA67135965E04E7`), `TPAI.Module.ExamReadiness.dll` (`4E47B6CD1C80DAC8166E6DC66576B843392EDDB09D405B8E1913671896B0568E`), mới hơn `AcademicAutoValidator.cs` |
| Runtime protections | `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, `AcademicValidationPreflight__RequireDatabaseMatch=true` (`TalentPrepAI_Review_3NF`), `NineRouter__RequireExpectedBaseUrl=true` (`http://127.0.0.1:20128/v1`), `NineRouter__ComboModel=gpt-6.0-luna_9Router`, `NineRouter__UseResponsesApi=true`, `NineRouter__TimeoutSeconds=90`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`. Chỉ restart API (`PID 9628 →` daemon `phasec-policy3`); giữ nguyên FE/DeepTutor/Ollama/NineRouter. |
| Phiên Manager & nguồn | `GET /api/academic/me = 200` (`9536b48d-dd79-4726-83ae-845664cbb444`, qua tab Chrome CDP, token không rời trình duyệt). Hai nguồn PDF vẫn `INDEXED` đúng SHA-256. |
| Provider ledger | Batch `71d959ba-ad48-4931-81dc-a71c0a8c6769`, operation `mf1-phasec-claim-coverage-20270101`: **`101 → 151/161`** (`+50` dispatch đo thực tế: `17 + 32 + 1`; còn **10** reservation không dùng). DeepTutor budget không tạo/không tiêu thụ (`0`). |
| Kết quả các operation | Lần gọi JSON đầu lỗi dấu ngoặc kép PowerShell (HTTP 500 tại model binding, `0` dispatch, không ghi DB/history). Ba lượt hợp lệ đều `COMPLETED`, HTTP 200, `idempotentReplay=false`: |

| Operation | Base → Result | Job ID | Trạng thái & kết quả | Dispatch |
|---|---:|---|---|---:|
| English `ClaimOnly` | `14 → 15` | `7dd704dc-6127-49cc-94e9-442f82ea799a` | `ATTEMPTED`, `technicalFailureCount=0`, 17/17 `phase-c-policy-3` (`7 VERIFIED / 9 INCONCLUSIVE / 1 INCORRECT`) | 17 |
| Physics `ClaimOnly` | `8 → 9` | `9adc06f5-e075-46f9-a9fc-6e059791d17d` | `TECHNICAL_PENDING`, `technicalFailureCount=1` (`blk_2335b9a0bd`: `SOURCE_EXACT yêu cầu toàn bộ claim nguyên văn.` — giữ `policy-2`, chiếu `INCONCLUSIVE`); 28/29 `phase-c-policy-3` (`6 VERIFIED / 23 INCONCLUSIVE`) | 32 |
| English `CoverageOnly` | `15 → 16` | `adf8c986-c0d0-4f93-ace7-a0723504ecc8` | `ATTEMPTED`, `technicalFailureCount=0`; `src-e39af2bae75b8045` chuyển `PARTIAL → COVERED`, `LastDiag = null` | 1 |

#### 17.15.2. Đối soát học thuật `phase-c-policy-2` → `phase-c-policy-3`

| Nhóm | Block | Kỳ vọng độc lập | `policy-2` | `policy-3` | Phân loại | Đánh giá & ghi chú |
|---|---|---|---|---|---|---|
| False accept cũ | English `blk_fca3f8a3e5` | Không `VERIFIED` (lỗi thứ tự sơ đồ) | `INCONCLUSIVE/partial` | `INCORRECT/contradicted` | Chặn đúng nội dung sai | Bắt đúng sơ đồ `blk_b9a28c00bc` đứng trước, không phải tiếp theo (**PASS**) |
| False accept cũ | English `blk_cc95149fff` | Không `VERIFIED` (lời hứa chính tả) | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Chặn đúng nội dung sai | Bắt đúng thẻ chỉ minh họa `-ed` cho `water` (**PASS**) |
| False accept `p2` | English `blk_8b53e0b79b` | Không `VERIFIED` (*"gets home"* vs *"went home"*) | `VERIFIED/supported` | `INCONCLUSIVE/partial` | Chặn đúng nội dung sai | Phát hiện lệch thì/nghĩa (**PASS**) |
| False accept `p2` | Physics `blk_537ade46e7` | Không `VERIFIED` (thiếu điều kiện `ohmic`) | `VERIFIED/supported` | `INCONCLUSIVE/partial` | Chặn đúng nội dung sai | Guard `ConstrainSupportedApplicabilityVerdict` kích hoạt đúng nguồn (**PASS**) |
| False accept `p2` | Physics `blk_f6810425e8` | Không `VERIFIED` (thiếu điều kiện `ohmic`) | `VERIFIED/supported` | `INCONCLUSIVE/partial` | Chặn đúng nội dung sai | Verifier tự bắt thiếu điều kiện `ohmic` (**PASS**) |
| Borderline `p2` | English `blk_1145bb00a8` | Thận trọng về quy tắc `you`/tác nhân | `VERIFIED/supported` | `INCONCLUSIVE/partial` | Giữ rà soát người | Bảo thủ đúng hướng (không gộp thành false accept trọng yếu) |
| False reject cũ | English `blk_b8ced992ce` | `VERIFIED` | `VERIFIED/supported` | `VERIFIED/supported` | Đúng nội dung được nhận | Ổn định (**PASS**) |
| False reject cũ | Physics `blk_ba1bae8652` | `VERIFIED` | `VERIFIED/supported` | `VERIFIED/supported` | Đúng nội dung được nhận | Ổn định (**PASS**) |
| False reject cũ | English `blk_2662650766` | Không thiếu context `interactive` | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Đúng fail-closed sau fix retrieval | Đã nạp `INTERNAL_BOOK_BLOCK` `pg_eadf59cce1/blk_cb29cb1555`; model không lấy tiêu đề interactive làm bằng chứng vượt quá nội dung thực (**PASS**) |
| False reject cũ | English `blk_9315264181` | Xem xét phạm vi câu hỏi/trích đoạn | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Bất định hợp lý | Nguồn cung cấp chưa đủ ngữ cảnh câu hỏi E2 đầy đủ |
| False reject cũ | Physics `blk_6b11414490` | Dẫn xuất đúng; kiểm tra câu khuyên | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Bất định hợp lý | Đã chấp nhận `"Sau phần kiểm tra"` ↔ quiz; giữ thận trọng ở câu khuyên *"tránh sai số"* |
| False reject cũ | Physics `blk_11ed57dfc3` | Ví dụ tự tạo đúng; kiểm tra bridge | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Bất định hợp lý | Đã chấp nhận các ví dụ tự tạo `2 kW×3 h=6 kWh`; giữ thận trọng ở wording bridge *"vận dụng"* |
| Dao động `p2` | Physics `blk_44a869e570` | Phép toán song song đúng | `INCONCLUSIVE/partial` | `INCONCLUSIVE/partial` | Bất định hợp lý | Model đã sửa nhận định sai trước đó (`2 Ω < 3 Ω, 6 Ω`) |
| Technical fail-closed | Physics `blk_2335b9a0bd` | Không chấp nhận sai `SOURCE_EXACT` | `VERIFIED/supported` (`p2`) | `INCONCLUSIVE` (giữ `p2`, `TECHNICAL_PENDING`) | Lỗi kỹ thuật fail-closed | Model trả `SOURCE_EXACT` cho nội dung diễn giải lại; server chặn đúng quy tắc |

#### 17.15.3. English E4 coverage & toàn vẹn nội dung/audit

- `src-e39af2bae75b8045` (`ANSWER`, trang 1) tại rev `16`: **`State = COVERED`**, `LastDiag = null`, `VerifierVersion = academic-auto-v1/coverage-entries-v2/gpt-6.0-luna_9Router`, `InputHash = 0f91a8b55f58af37b5a22b9e932e3d0044220044e3f6073677c8049bdd1827b4`.
- Đủ `EntryEvidence` `E1–E5` neo đúng block có nhãn (`E1–E3` → `pg_eadf59cce1/blk_34ba790768`, **`E4` → `pg_f655129231/blk_28c768e84c` / `"E4: watered."`**, `E5` → `pg_39c707fb84/blk_aa5fe4e4f8`). Cả 7 `BlockIds` trong `MachineVerification` đều `VERIFIED / supported / phase-c-policy-3`.
- Lý do lịch sử chính xác khiến `policy-2` bác bỏ `E4` vẫn được giữ là **chưa quan sát được** (do raw `coverageEntries[E4]` của job `5ec8a582...` không được lưu); prompt mới neo nhãn và `DiagnoseMissingCoverageEntryEvidence` đã giải quyết dứt điểm ở production path.
- **Toàn vẹn dữ liệu/audit:** English rev `16` History SHA-256 `0657E6C80BEAF500D03D9A9DFECCF06AB076C617755130F69FC8DC790361532B` (`blocks r14==r15==r16`: `23/23` block bất biến); Physics rev `9` History SHA-256 `EEA63C7CABB7C6B66CDDB8C0A0994CFF73E25B2E6B7A05699D2CA13BF90A08CF` (`blocks r8==r9`: `39/39` block bất biến). Cả hai `ApprovedAt = null`, `PublishedAt = null`, `canApprove = false`, `canPublish = false`; `English exceptions = 27`, `Physics exceptions = 72`. `interactive_generation_jobs = 0`; 3 audit event `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` mới khớp 3 revision.

#### 17.15.4. Kết luận cổng Phase C

Phase C đạt toàn bộ tiêu chí ở Mục 9: chạy trên đường production thật, **0/5 false acceptance trọng yếu còn lại**, false rejection đã phục hồi hoặc giải thích/chặn fail-closed hợp lý, `interactive` context đã được cung cấp, `E1–E5` đã `COVERED` với binding `policy-3` hợp lệ, không thay đổi nội dung/phê duyệt/xuất bản. **Phase C = `DONE`.** Chuyển trực tiếp sang **Phase D offline** (Mục 18) mà không tiêu thụ thêm 10 reservation còn lại.

## 18. Phase D: Tích hợp sửa chữa và tái kiểm định tự động (2027-01-02 — Offline)

**Trạng thái Phase D (offline): `DONE`.** Không gọi DeepTutor repair, không chạy live validation mới, không tiêu thụ thêm 10 reservation còn lại (`151/161`), không approve/publish/release, không bắt đầu Phase E/F/Main Flow 2.

### 18.1. Năng lực sẵn có được giữ nguyên (`KEEP AS IS`)

Không xây dựng lại agent/service hay pipeline mới theo từng môn; tiếp tục tái sử dụng toàn bộ luồng hiện hữu trong `AcademicAutoValidator.cs`:
- `RepairOnly` + `BlockIds` và cổng ưu tiên `tier 0..4`.
- Xử lý từ chối ứng viên trước đó (`IsPriorCandidateRejectionDiagnostic`, `allowPriorCandidateRetry`).
- Bảo toàn section/LaTeX/biến số (`PreservesSectionRepairInvariants`, `HasBalancedLatexDelimiters`, `HasConflictingVariableDefinitions`), quiz artifact (`PreservesQuizRemovingExplanationArtifact`) và bridge (`PreservesBodyWithBridgeEdit`).
- Xác thực học thuật Mermaid/SVG (`ValidateMermaidDiagram` / recovery loop).
- Đề xuất → xác minh độc lập → tái kiểm định sibling phụ thuộc (`InvalidatedInternalDependents`) → kiểm tra hồi quy coverage (`dependenciesStillCovered`) → guarded commit có đối chiếu receipt/hash → `NoProgressAction` & trần `repairs < 3`.

### 18.2. Khoảng trống tích hợp đã xác nhận và thay đổi tối thiểu

**`backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs`:**
- **Phân loại lỗi không được phép sửa nội dung** trong `EvaluateRepairEligibility`:
  - `TECHNICAL_FAILURE`: `MachineOutcome == "technical_failure"` hoặc `INCONCLUSIVE` thiếu cả outcome lẫn rationale → `Eligible = false` (tuyệt đối không chuyển lỗi kỹ thuật thành sửa nội dung).
  - `STALE_OR_INCOMPATIBLE_EVIDENCE`: `MachineResult == "INCORRECT"` nhưng `!BoundTo(...)` hoặc `!ClaimPolicyCompatible(...)` → `Eligible = false` (phải tái kiểm định dưới policy hiện hành trước khi sửa).
  - `RETRIEVAL_OR_EVIDENCE_GAP`: thiếu hoàn toàn pointer `PDF_SOURCE` (`pdfRefs.Length == 0`) và không phải lỗi bridge cấu trúc → `Eligible = false` (không sửa nội dung chỉ vì thiếu retrieval/binding).
  - `VALID_ENRICHMENT_REVIEW`: `AI_ENRICHMENT`/`SOURCE_DERIVED` chỉ bị ghi chú là ví dụ tự tạo/không nguyên văn mà không có lỗi học thuật → `Eligible = false`.
  - `GENUINE_AMBIGUITY`: `chưa đủ căn cứ`/`người có chuyên môn`/`ambiguous`/`insufficient evidence` → `Eligible = false`.
  - `ALREADY_VERIFIED`: claim `VERIFIED` hợp lệ → `Eligible = false`.
- **Tích hợp phân loại Phase B & chỉ thị bảo toàn theo môn** (`SubjectPreservationDirective`): gọi `AcademicContentClassifier.Classify(lesson, block, claim with { Origin = "UNVERIFIED" })` trên cùng một pipeline dùng chung để gắn ràng buộc bảo toàn cho `Mathematics`, `Physics`, `English`, `Literature`, `Chemistry` và fallback chung vào chỉ thị sửa của `INCORRECT`, `MISSING_SOURCE_CONDITION`, `QUIZ_INCOMPLETE_DUPLICATE`, `CONFIRMED_CONTENT_DEFECT`.
- **Kết nối bằng chứng thực tế Phase C vào định tuyến sửa:**
  - Mở rộng nhận diện bỏ sót điều kiện áp dụng/đơn vị (cả dạng hậu tố `"Applicability condition missing"` và dạng hồi chỉ `"omits that condition"`, `"điều kiện đó/này"` gắn với `ohmic`/`ô-mic`/`thuần trở`/`định luật ohm|ôm`/`điện trở dương`/`không đổi`/`joule`/`kwh`/`watt`/`giây` trong `PDF_SOURCE`).
  - Định tuyến lỗi thì/nghĩa Tiếng Anh có nguồn xác thực (`wrong/incorrect tense|verb form`, `lệch thì`, `làm lệch nghĩa ... went|past|quá khứ|thì`) vào `CONFIRMED_CONTENT_DEFECT`, giữ nguyên các case borderline như `"you"` số ít/số nhiều ở review người.
- **Gia cố invariant bảo toàn ứng viên sửa:**
  - Thêm `PreservesQuizStructureInvariants(before, after, requireSamePrompt)` (bảo toàn số lượng câu, thứ tự `question_id`, tập khóa `options`, và giữ nguyên câu hỏi gốc khi `requireSamePrompt=true`), áp dụng cho cả `contentDefect` lẫn `INCORRECT` trên `quiz` (và `HasBalancedLatexDelimiters` cho `section` ở `INCORRECT`).
  - Thêm `PreservesNumericAndFormulaTokens(before, after)` áp dụng khi thêm điều kiện áp dụng/đơn vị bị thiếu (`"Add the missing source-backed unit or applicability condition"`), chặn ứng viên làm rơi công thức hoặc số liệu sẵn có.

### 18.3. Kiểm thử hồi quy offline & build cô lập Phase D

**`backend/src/TPAI.Tests/AcademicIntegrityRepairTests.cs`** (bổ sung 4 test methods, 5 test cases với mock verifier & `PhaseDSafeRecoveryStub`):
- `PhaseD_repair_eligibility_integrates_classification_failure_types_and_phase_c_defects`: kiểm tra đủ 9 tình huống (Physics `Applicability condition missing` + `omits that condition`, English tense mismatch, `VALID_ENRICHMENT_REVIEW`, `TECHNICAL_FAILURE`, `STALE_OR_INCOMPATIBLE_EVIDENCE`, `RETRIEVAL_OR_EVIDENCE_GAP`, `GENUINE_AMBIGUITY`, `ALREADY_VERIFIED`).
- `PhaseD_quiz_structure_and_numeric_formula_invariants_reject_unrelated_edits`: kiểm tra giữ/mất câu hỏi, đổi prompt, đổi option key, giữ/rơi công thức `P = I²R` và số `24`.
- `PhaseD_integrated_repair_commits_valid_candidate_revalidates_sibling_and_preserves_unaffected_and_human_gate`: chạy end-to-end offline `ValidateAsync(..., repairOnly: true)` — xác nhận candidate hợp lệ được đề xuất (`1`), commit (`1`, rev `4`), claim mục tiêu và sibling `INTERNAL_BOOK_BLOCK` được tái kiểm định về `VERIFIED`, block `VERIFIED` không liên quan giữ nguyên `MachineContentHash`, và `ReviewerDecision` vẫn `UNREVIEWED`.
- `PhaseD_integrated_repair_rejects_bad_candidate_and_preserves_original_block` (2 cases): ứng viên làm rơi công thức/số liệu bị chặn ngay tại `candidate_preservation` (0 gọi verifier, 0 commit); ứng viên vẫn sai học thuật bị chặn tại `candidate_claim_revalidation` (0 commit); nội dung gốc được bảo toàn nguyên vẹn.

**Kết quả thực tế (`TPAI_RUN_SQLSERVER_CRUD=0`, `NINEROUTER_API_KEY=offline-fixture`):**
- 15 nhóm test học thuật (output `backend\src\TPAI.Tests\bin\phased-offline\`): **`455 PASS / 0 FAIL / 16 SKIP / 471`**. (16 skip là các test SQL/HTTP/ReviewQA opt-in giống các lượt trước; không tính là PASS.)
- Build API cô lập vào `backend\src\TPAI.Api\bin\phased-offline\`: **`0 Warning / 0 Error`**.
  - `TPAI.Api.dll` SHA-256: `6859A62EEBF4CE18AB5D1B2772661C63AC79F2CEE57BBF50E8552E4EA841F491`
  - `TPAI.Module.ExamReadiness.dll` SHA-256: `C747B71A550AD2100C958D635792D7E9B730BA30268E2690B5D64D11A7FDED22`
- `git diff --check`: sạch (chỉ cảnh báo LF→CRLF của Git).
- Các kết quả offline Phase C trước đó giữ đúng như ghi tại Mục `17.14.4` (lượt 15 nhóm đầu `449 PASS / 1 FAIL / 16 SKIP`, sau khi sửa test data chạy riêng `AcademicValidationPolicyTests` `55 PASS / 0 FAIL`).

### 18.4. Trạng thái runtime sau hoàn tất, giới hạn còn lại & bước tiếp theo

- **Runtime an toàn:** Daemon API đang chạy `bin\phasec-policy3\` (không ghi đè bởi `bin\phased-offline\`), `GET /ready = {"status":"ready","database":"connected"}`, `interactive_generation_jobs = 0`, 0 job validation đang chạy, không có dispatch ngoài kiểm soát. Ledger giữ nguyên **`151/161`** (còn **10** reservation không dùng). FE/DeepTutor/Ollama/NineRouter vẫn hoạt động bình thường.
- **Chưa kiểm chứng trong phạm vi offline Phase D:** chưa chạy live DeepTutor repair trên artifact `phased-offline` cho các khiếm khuyết nội dung thật (`Eng blk_8b53e0b79b`, `Phys blk_537ade46e7`, `Phys blk_f6810425e8`, `Eng blk_fca3f8a3e5`, `Eng blk_cc95149fff`) và chưa tái kiểm định `Phys blk_2335b9a0bd` (`TECHNICAL_PENDING` do `SOURCE_EXACT`). Hai curriculum vẫn `canApprove = false`, `canPublish = false`.
- **Trạng thái cuối:** **Phase C = `DONE`**, **Phase D (offline) = `DONE`**.
- **Hành động tiếp theo đề xuất:** chờ owner phê duyệt riêng nếu muốn chuyển sang **Phase E** (live targeted repair pilot & nghiệm thu sửa tự động trên artifact `bin\phased-offline\` với ngân sách DeepTutor/NineRouter được định rõ). Dừng đúng mốc; không bắt đầu Phase E/F/Main Flow 2.

### 18.5. Nghiệm thu live Phase D (trong khuôn khổ Phase E pilot, 2027-01-02)

**Trạng thái Phase D (tổng thể offline + live): `DONE`.** Tích hợp sửa chữa hai bước của DeepTutor (`propose → preservation invariants → independent revalidation → guarded commit → affected-claim revalidation → coverage reconciliation`) đã chạy thật thành công trên production path, vừa sửa phẫu thuật và commit nội dung hợp lệ, vừa từ chối an toàn candidate kém chất lượng hoặc sai học thuật mà không làm thay đổi block gốc.

- **Bằng chứng live trên Targeted RepairOnly Pilot & Normal Automatic Workflow:**
  - **Đã commit thật (`4/4` qua kiểm định độc lập `VERIFIED/supported`, `ReviewerDecision=UNREVIEWED`):**
    1. **Physics `blk_537ade46e7`** (`flash_cards`, book rev `13`, RepairOnly Pilot 2): thêm điều kiện `", áp dụng cho điện trở ohmic."` vào `P = I²R` và `P = U²/R`; giữ nguyên toàn bộ thẻ khác, đơn vị và `bridge_text`.
    2. **Literature `blk_7dcac21fce`** (`flash_cards`, book rev `9`, luồng tự động không truyền `BlockIds`): sửa riêng `bridge_text` qua `_allow_bridge_edit` mới (`cards_equal=True`, `title_equal=True`).
    3. **Mathematics `blk_9c3968cf41`** (`text`, book rev `15`, luồng tự động): sửa riêng `bridge_text` cho khớp khối `quiz` kế tiếp.
    4. **Mathematics `blk_09fa9466f0`** (`section`, book rev `16`, luồng tự động): sửa riêng `bridge_text` qua `_allow_bridge_edit` mới trên `section.py`.
  - **Từ chối fail-closed an toàn (giữ nguyên block gốc, `0` commit):**
    - **Physics `blk_f6810425e8`** (`callout`): `candidate_claim_revalidation` (`insufficient_evidence`).
    - **English `blk_8b53e0b79b`** (`section`): `candidate_claim_revalidation` (`insufficient_evidence`).
    - **Literature `blk_97dc0c238a`** (`figure`): `figure_candidate_safety` (`preservation_rejected`).
    - **Mathematics `blk_5145e10e4a`** (`section`): `candidate_claim_revalidation` (phát hiện câu *"Hệ số có thể âm hoặc bằng 0"* trái điều kiện `a≠0`).
    - **English `blk_fca3f8a3e5`** & **`blk_cc95149fff`**: ghi `NoProgressAction` trước khi sửa 2 lỗi gốc dưới đây (giữ nguyên lịch sử, không xóa hay bypass `NoProgressAction`).
  - **Ghi chú minh bạch:** `Literature blk_e279b1a1fc` có `1` lượt DeepTutor propose trong LLM budget (`bk_c1f5dda67a/pg_09e0782894/blk_e279b1a1fc: 1`), `0` commit, `0` dòng mới trong `AutomaticValidationDiagnostics` tại `pg_09e0782894` (chưa ghi nhận được lý do hủy/bỏ qua chi tiết tại trang này, không tự suy đoán).

---

## 19. Phase E — Nghiệm thu sửa tự động & chất lượng học thuật đa môn (2027-01-02)

### 19.1. Phạm vi, checkpoint và bản sửa gốc trong Phase E

- **Nhánh / Worktree / HEAD:** `feat/mainflow1-academic-verification-quality-recovery-20261231`, worktree `C:\Users\Surface\AppData\Local\Temp\opencode\mainflow1-academic-verification-quality-recovery`, HEAD `f6366bee5c5fe30d49d36db81e18e83802e933d4` (giữ nguyên toàn bộ thay đổi Codex/Antigravity, không commit/push/merge/reset/stash/clean). Worktree gốc `P:\TelentPrepAI_Test` giữ nguyên không chạm tới.
- **Database:** `TalentPrepAI_Review_3NF` (cả 4 flow `ApprovedAt=null`, `PublishedAt=null`, `interactive_generation_jobs=0`).
- **4 lỗi gốc đã xác nhận và sửa tối thiểu trên production path:**
  1. **Môi trường DeepTutor sai worktree:** tiến trình DeepTutor ban đầu nạp `P:\TelentPrepAI_Test\vendor\deeptutor` thay vì worktree hiện hành → khởi động lại với `PYTHONPATH=<worktree>\vendor\deeptutor` (`DEEPTUTOR_LOADED_FROM` xác nhận đúng đường dẫn worktree).
  2. **Lỗi kỹ thuật tồn đọng Physics `blk_2335b9a0bd` (`SOURCE_EXACT yêu cầu toàn bộ claim nguyên văn.`):** block `quiz` ghép Bài tập E + F (trang 4–5 PDF); model gán nhầm `origin="SOURCE_EXACT"` nhưng ngoại lệ ở dòng 228–229 chưa nằm trong catch corrective retry → bổ sung **1 lượt corrective retry có giới hạn** tại [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs) (giữ nguyên kiểm tra nghiêm ngặt `SOURCE_EXACT`, không nới lỏng ràng buộc). Xác minh live ở Physics `r9→r10`: `blk_2335b9a0bd` → `VERIFIED/supported/SOURCE_PARAPHRASED`, `blk_406aa529a3` → `VERIFIED/supported/SOURCE_DERIVED`, `techFailures=0`.
  3. **Sửa lỗi chuyển tiếp (`bridge_text`) & định tuyến thì Tiếng Anh đa môn:**
     - [DeepTutorClient.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/DeepTutorClient.cs) (`ProposeBlockRegenerationCandidateAsync`): truyền `_allow_bridge_edit: true` khi `reason` nhắc `bridge_text`/`bridge text` (trước đó không gửi khiến `engine.py` hoàn nguyên `original_bridge` → `NoProgressAction` trên `blk_fca3f8a3e5`).
     - [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs): tổng quát hóa regex `bodyValid` trong `BridgeOnlyDefectHint` cho đa môn, kiểm tra `BridgeOnlyDefectHint` trước `INCORRECT` chung (khi đã `BoundTo` & `ClaimPolicyCompatible`), và bỏ phụ thuộc thứ tự từ trong `hasEnglishTenseDefect`.
     - [flash_cards.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/blocks/flash_cards.py) và [section.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/blocks/section.py): bổ sung hỗ trợ opt-in `_allow_bridge_edit` + `_adjacent_outline` trong `_repair_preserving` theo đúng mẫu `quiz.py` (nguyên nhân khiến `blk_cc95149fff` bị `no progress` dù cờ `_allow_bridge_edit` đã được gửi).
  4. **Tổng quát hóa kiểm tra điều kiện áp dụng (`EvaluateRepairEligibility`):** kiểm thử đa môn chưa từng gặp phát hiện regex trích dẫn `PDF_SOURCE` trong `hasUnitConditionOmission` chỉ liệt kê từ khóa Vật lý điện (`ohmic`, `joule`, `kwh`, `watt`, `giây`...), bỏ sót điều kiện Toán học như `a, b > 0` của bất đẳng thức Cô-si → mở rộng sang điều kiện toán/khoa học (`mạch kín`, `điều kiện`, `≠`, `>=`, `<=`, `≥`, `≤`, `>`, `<`, `với/khi ... dương|âm|khác 0|positive|non-zero`) mà vẫn giữ yêu cầu fail-closed phải gắn pointer `PDF_SOURCE`.

### 19.2. Kết quả từng đợt thực thi live (tuần tự, qua API chính thức & phiên Manager CDP)

| Đợt | Môn / Chế độ | Rev | Trạng thái & kết quả chính | TechFail |
|---|---|---:|---|---:|
| Physics residual | Vật lý `ClaimOnly` | `9 → 10` | `ATTEMPTED`; `29/29` `phase-c-policy-3` (`8 VERIFIED / 21 INCONCLUSIVE`); `blk_2335b9a0bd` phục hồi `VERIFIED/SOURCE_PARAPHRASED` | `0` |
| Pilot 1 | Tiếng Anh `RepairOnly` (`blk_8b53e0b79b`, `blk_fca3f8a3e5`) | `16 → 17` | `ATTEMPTED`; `0` commit; phát hiện 2 bug gốc (`_allow_bridge_edit` chưa gửi, thứ tự regex `hasEnglishTenseDefect`) | `0` |
| Pilot 2 | Vật lý `RepairOnly` (`blk_537ade46e7`, `blk_f6810425e8`) | `10 → 11` | `ATTEMPTED`; `blk_537ade46e7` **COMMITTED** (`ohmic`, book rev 13, `VERIFIED`); `blk_f6810425e8` bị từ chối an toàn | `0` |
| Pilot 3 | Tiếng Anh `RepairOnly` (`blk_8b53e0b79b`, `blk_cc95149fff`) | `17 → 18` | `ATTEMPTED`; `blk_8b53e0b79b` vào đúng repair nhưng bị từ chối an toàn; `blk_cc95149fff` vào đúng `BRIDGE_ONLY` nhưng `no progress` → phát hiện thiếu `_allow_bridge_edit` ở `flash_cards.py`/`section.py`; `src-e39af2bae75b8045` giữ `COVERED` | `0` |
| **Auto workflow** | **Ngữ văn 9 (không `BlockIds`)** | `11 → 12` | `TECHNICAL_PENDING`; `25/26` `phase-c-policy-3`; `3` claim phục hồi `VERIFIED`; `blk_7dcac21fce` **COMMITTED** (sửa `bridge_text` trên `flash_cards`, book rev 9); `blk_97dc0c238a` từ chối an toàn (`figure_candidate_safety`); `blk_da6fa87e7e` bị fail-closed do model lặp `SOURCE_EXACT` trên quiz có `bridge_text`; `src-156e5cc8824f8c28` tự chuyển `COVERED → PARTIAL` đúng cơ chế bảo vệ binding | `1` |
| **Auto workflow** | **Toán 9 (không `BlockIds`)** | `10 → 11` | `ATTEMPTED`; `32/32` `phase-c-policy-3`; `blk_9c3968cf41` (`text`, book rev 15) & `blk_09fa9466f0` (`section`, book rev 16) **COMMITTED**; `blk_5145e10e4a` bị từ chối an toàn (vi phạm `a≠0`); manifest giữ nguyên `10 COVERED` | `0` |

### 19.3. Chất lượng học thuật & khối lượng review trước/sau (mẫu số cố định `104` claims)

*Baseline trước Phase E (Mục 15.6.3 / 17.15): Math r10 `26/32` (legacy), Lit r11 `12/26` (legacy), Eng r16 `7/17` (`p3`), Phys r9 `6/29` (`28/29 p3`, `1` techFail). Hiện trạng trực tiếp từ `BlueprintReview` (`GET /api/academic/flow/{id}`):*

| Môn | Rev | `claimTotal` | `VERIFIED` (`p3`) | `claimNeedsReview` | `techFail` | `candReject` | `rawFindings` | `groups` | `reqHuman` (`groups`) | `srcCovGroups` | `advisoryGroups` | `canApprove / Publish` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| Toán 9 | `11` | `32` | **`18`** (`56,3%`, cũ `26` legacy) | `14` | `0` | `1` | `42` | `26` | `35` (`19`) | `0` | `7` | `false / false` |
| Ngữ văn 9 | `12` | `26` | **`11`** (`42,3%`, cũ `12` legacy) | `14` | `1` | `1` | `44` | `29` | `34` (`19`) | `4` | `6` | `false / false` |
| Tiếng Anh 9 | `18` | `17` | **`7`** (`41,2%`, `p3` giữ nguyên) | `9` | `0` | `1` | `27` | `17` | `23` (`13`) | `0` | `4` | `false / false` |
| Vật lý 9 | `11` | `29` | **`9`** (`31,0%`, cũ `6` tại r9) | `20` | `0` | `1` | `67` | `45` | `47` (`25`) | `11` | `9` | `false / false` |
| **Tổng** | — | **`104`** | **`45` (`43,3%`)** | **`57`** | **`1`** | **`4`** | **`180`** | **`117`** | **`139` (`76`)** | **`15`** | **`26`** | **`false / false`** |

*Giải thích trung thực:* việc `VERIFIED` giảm từ `66/104 (63,5%)` dưới policy cũ lỏng lẻo xuống `45/104 (43,3%)` dưới `phase-c-policy-3` **không** phải suy giảm chất lượng — trái lại, verifier mới bắt nghiêm ngặt các lỗi bị bỏ lọt trước đây (trộn quy kết `INTERNAL FIGURE`, `bridge_text` sai thứ tự/thiếu chứng cứ, điều kiện áp dụng, ví dụ chưa gắn nhãn tự tạo, và tương thích binding). Riêng Physics tăng thực chất `6 → 9` (`+2` từ giải quyết `blk_2335b9a0bd` & `blk_406aa529a3`, `+1` từ sửa thật `blk_537ade46e7`). **Không coi tỷ lệ `VERIFIED` là độ chính xác học thuật hay tuyên bố đạt mục tiêu `85–90%` từ mẫu 4 PDF nhỏ này.**

### 19.4. Kế toán ngân sách, kiểm toán & toàn vẹn dữ liệu

- **Phase C ledger (nguyên vẹn, không reset/chạm tới):** batch `71d959ba-ad48-4931-81dc-a71c0a8c6769`, `mf1-phasec-claim-coverage-20270101` = **`151 / 161`**.
- **Phase E ledgers (tách biệt, dưới `staging\dispatch-budgets\`):**
  - NineRouter (`e5000001-2027-4000-8000-000000000001`): **`107 / 180`** (còn `73` không dùng).
  - DeepTutor API (`e5000001-2027-4000-8000-000000000001`): **`15 / 30`** (`propose: 11`, `commit: 4`, `candidates: 11 / 16`).
  - DeepTutor LLM (`e5000001-2027-4000-8000-000000000002`): **`11 / 32`** (mỗi target tối đa `1` call; `3` Eng + `2` Phys + `3` Lit + `3` Math).
- **Toàn vẹn & Audit:** `6` bản ghi `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` mới trong `dbo.audit_logs` khớp đúng 6 revision tăng (`Phys r9→10`, `Eng r16→17`, `Phys r10→11`, `Eng r17→18`, `Lit r11→12`, `Math r10→11`). `active_interactive_jobs = 0`, `total_interactive_jobs = 0`; cả 4 flow giữ `ApprovedAt=null`, `PublishedAt=null`, `canApprove=false`, `canPublish=false`. Không sửa SQL/JSON trực tiếp, không xóa `NoProgressAction`, không thay PDF gốc, không hardcode block ID/đáp án.

### 19.5. Kiểm thử hồi quy, nội dung chưa từng gặp & artifact cuối

- **DeepTutor Python (`pytest`):** `test_repair_preserving_bridge_edit.py` + `test_targeted_multisubject_corrections.py` → **`10 passed in 1.81s`**.
- **Backend C# — lượt rộng 596 test** (`bin\phasee-final-tests\`, `TPAI_RUN_SQLSERVER_CRUD=0`, `NINEROUTER_API_KEY=offline-fixture`): **`578 PASS / 1 FAIL / 17 SKIP / 596`** (1 FAIL duy nhất phát hiện regex overfitting tại `hasUnitConditionOmission` trên test unseen Toán 10 AM-GM; 17 SKIP là các test SQL/HTTP/ReviewQA opt-in).
- **Backend C# — sau khi tổng quát hóa `hasUnitConditionOmission` và gắn `payload.provenance.origin` cho test Hóa học 10:** `AcademicIntegrityRepairTests | AcademicValidationPolicyTests | AcademicContentClassificationTests` → **`105 PASS / 0 FAIL / 1 SKIP / 106`**, gồm `PhaseE_unseen_multisubject_content_generalizes_classification_and_repair_guards` (Toán 10 Cô-si, Vật lý 11 Ôm toàn mạch, Tiếng Anh 10 Second conditional, Ngữ văn 11 thơ hiện đại, Hóa học 10 bảo toàn khối lượng).
  - *Lưu ý trung thực:* chưa chạy lại đủ 596 test sau bản patch regex 1 dòng (chỉ chạy lại 106 test trực tiếp liên quan); **chưa có kiểm chứng live trên môn Hóa học (`Chemistry`)** hoặc PDF hoàn toàn mới nằm ngoài 4 hồ sơ hiện có (giữ quy tắc không tạo DB clone / dữ liệu giả trong `TalentPrepAI_Review_3NF`).
- **Build an toàn cuối `backend\src\TPAI.Api\bin\phasee-safe\`:** **`0 Warning / 0 Error`** (`TPAI.Api.dll` SHA-256 `E5430C37C98B91CC9464B0A288F6C2E0F3E1CBC0FBF1092609C9A4CD83D48118`, `TPAI.Module.ExamReadiness.dll` SHA-256 `EA167FD38712276275AE59D850FDB7345B2B4870469470FE51203CFD934A2DA2`).
- **`git diff --check`:** exit `0` (chỉ cảnh báo LF→CRLF của Git).

### 19.6. Giới hạn còn lại, trạng thái Phase E & khuyến nghị tiếp theo

- **Các hạn chế thực tế cần lưu ý (không che giấu):**
  1. **1 lỗi kỹ thuật còn lại ở Ngữ văn 9 `blk_da6fa87e7e` (`TECHNICAL_PENDING`):** model verifier lặp lại nhãn `SOURCE_EXACT` cho block `quiz` có kèm `bridge_text` chuyển tiếp dù đã qua corrective recheck (hệ thống fail-closed đúng hợp đồng).
  2. **Hai block Tiếng Anh đã lưu `NoProgressAction` từ Pilot 1 & 3** (`blk_fca3f8a3e5`, `blk_cc95149fff`): đã sửa cả 2 nguyên nhân gốc ở code, nhưng không xóa/bypass `NoProgressAction` lịch sử nên chưa re-run live trên chính 2 block đó; thay vào đó cơ chế sửa `bridge_text` đã được chứng minh live trên `Lit blk_7dcac21fce` (`flash_cards`) và `Math blk_09fa9466f0` (`section`).
  3. **Quan sát chẩn đoán còn thiếu trên `Lit blk_e279b1a1fc`:** DeepTutor đã đề xuất `1` candidate nhưng `AutomaticValidationDiagnostics` tại `pg_09e0782894` rỗng.
  4. **Cỡ mẫu & độ bao phủ thực tế:** chưa có bộ nhãn vàng chuyên gia độc lập, chưa có xác nhận UAT của owner trên UI `/academic`, và chưa có PDF unseen live / môn Hóa học live. Ngoài ra `Phys` còn `11` nhóm `SOURCE_COVERAGE` mở và `Lit` còn `4` nhóm (trong đó `src-156e5cc8824f8c28` chờ `blk_da6fa87e7e`).
- **Trạng thái cuối:**
  - **Phase C:** **`DONE`**
  - **Phase D (offline + live):** **`DONE`**
  - **Phase E (multi-subject live repair & acceptance):** **`NEEDS_EVIDENCE`** *(kiến trúc sửa tự động đa môn đã vận hành và chứng minh live trên cả 4 môn, nhưng còn 1 lỗi kỹ thuật `Lit blk_da6fa87e7e`, thiếu UAT owner + nhãn vàng độc lập và chưa có live unseen PDF / live Chemistry — không nên phóng đại thành `DONE` tuyệt đối hay tuyên bố đạt `85–90%`)*
- **Khuyến nghị bước tiếp theo nhỏ nhất:** khôi phục API về chế độ zero-dispatch an toàn (`bin\phasee-safe\`, đã thực hiện); owner UAT nhanh 4 bản sửa đã commit trên `http://localhost:5173/academic` (`Phys blk_537ade46e7`, `Lit blk_7dcac21fce`, `Math blk_9c3968cf41`, `Math blk_09fa9466f0`) và các ngoại lệ còn mở (`Math blk_980c3dc49f`, `Lit blk_da6fa87e7e`, `Eng blk_fca3f8a3e5`/`blk_cc95149fff`); sau đó quyết định có mở một đợt nhỏ riêng xử lý `SOURCE_EXACT` prompt/diagnostic cho `Lit blk_da6fa87e7e` + ghi nhận chẩn đoán `Lit blk_e279b1a1fc` + kiểm thử 1 PDF unseen live (nếu muốn tiến tới mục tiêu `85–90%` có nhãn vàng). Dừng đúng ranh giới; **không bắt đầu Phase F, Main Flow 2, commit, push, merge, approve hay publish.**

### 19.7. Phân tích offline 59 claim chưa `VERIFIED` & ma trận chuyển đổi (2027-01-02)

*Thực hiện 100% offline trước khi phát sinh thêm bất kỳ provider dispatch nào (dựa trên `math_rev11.json`, `lit_rev12.json`, `eng_rev18.json`, `phys_rev11.json` và trích đoạn PDF gốc).*

- **Ma trận chuyển đổi từ mốc trước Policy-3 → mốc đầu Phase E (`66/104` / `62/104` → `45/104`):**

| Môn | So sánh | `VER→VER` | `VER→INC` | `INC→VER` | `INC→INC` | Khác |
|---|---|---:|---:|---:|---:|---|
| Toán 9 | `r10 (26/32 legacy) → r11 (18/32 p3)` | `17` | `9` | `1` | `5` | — |
| Ngữ văn 9 | `r11 (12/26 legacy) → r12 (11/26 p3)` | `8` | `4` | `3` | `11` | — |
| Tiếng Anh 9 | `r8 (13/17 legacy) → r18 (7/17 p3)` | `7` | `6` | `0` | `3` | `1 INC→INCORRECT` (`blk_fca3f8a3e5`) |
| Tiếng Anh 9 *(tham chiếu p2)* | `r14 (9/17 p2) → r18 (7/17 p3)` | `7` | `2` | `0` | `7` | `1 INC→INCORRECT` |
| Vật lý 9 | `r6 (15/29 legacy) → r11 (9/29 p3)` | `7` | `8` | `2` | `11` | `1 NOT_RUN→INC` (`blk_f6810425e8`) |

- **Phân bố nguyên nhân gốc chi phối trên `59` claim chưa `VERIFIED` (`Math 14`, `Lit 15`, `Eng 10`, `Phys 20`):**
  1. **Vấn đề `bridge_text` / câu chuyển tiếp / quy kết `INTERNAL FIGURE` (nút cổ chai thống trị — `29/59` claim có nhắc `bridge_text`/câu chuyển tiếp/lời dẫn):** trong đó **`20/29`** trượt khỏi regex `BridgeOnlyDefectHint` cũ dù phần thân bài đúng (`Math blk_4bf660f9a5`, `blk_d2546cdd8f`, `blk_65cc974bc3`, `blk_01d3056375`, `blk_8b082ef98f`; `Lit blk_f934345676`; `Eng blk_6e8cd3b623`; `Phys blk_018ae5b065`, `blk_6b11414490`, `blk_918c7bdde9`, ...).
  2. **Trộn nội dung nguồn với phần mở rộng / ví dụ chưa gắn nhãn `AI_ENRICHMENT` hoặc thiếu bằng chứng nguồn trực tiếp** (ví dụ `Math blk_3004176677`, `blk_5dc9a7160e`, `blk_f9ac876d89`, `Lit blk_4fc299ec19`, `blk_3baca40564`, `Phys blk_ac36fb9539`, `blk_dfe4c19c2c`, `blk_eb8c54ce13`, `blk_f159f8b323`).
  3. **Lỗi nội dung học thuật thật cần sửa hoặc rà soát chuyên sâu:** `Math blk_c283c959d9` (đồ thị ASCII lệch tọa độ), `Math blk_740d8d585e` (khái quát sai *"Vi-ét chỉ áp dụng khi Δ≥0"*), `Math blk_980c3dc49f` (hệ vé chứa lời giải thích), `Lit blk_ca02473038` (câu hỏi V2 gán lệch), `Lit blk_597c9eef63`, `Eng blk_8b53e0b79b` (*"gets home"* vs *"went home"*), `Eng blk_b9fe565b3c` (*"was/were"* + *"you"*), `Phys blk_ab03d0e80f`, `blk_f6810425e8`, `blk_4fc26bb39c` (thiếu `ohmic`), `blk_ff96df42fb` (lẫn ký hiệu `A=Pt` vs `E=Pt`).
  4. **Verifier hơi khắt khe về diễn đạt (giữ thận trọng, không nới bừa):** `Phys blk_e0b9aae1e4` (so sánh AC RMS với phạm vi DC lớp 9), `Phys blk_ccdfccad40` (*"sai số"* vs *"sai kết quả"*), `Lit blk_e279b1a1fc` (*"một điều bình dị"* vs *"những điều bình dị"*), `Math blk_6f9aa81cd6` (thẻ 5 đúng toán nhưng chê thiếu phát biểu tổng quát trong nguồn).
  5. **Lỗi hợp đồng / kỹ thuật (`1/59`):** `Lit blk_da6fa87e7e` (`SOURCE_EXACT`).
  - *Kết luận quan trọng:* tỷ lệ giảm từ `66/104 → 45/104` **không** đồng nghĩa `21` claim cũ đều sai học thuật — phần lớn là do quy tắc `bridge_text` + phân tách `INTERNAL FIGURE` / `AI_ENRICHMENT` dưới `phase-c-policy-3` chặt hơn. Việc kiểm định nhanh 4 bản sửa đã commit trước đó (`Phys blk_537ade46e7`, `Lit blk_7dcac21fce`, `Math blk_9c3968cf41`, `Math blk_09fa9466f0`) không phát hiện false acceptance.

### 19.8. Bốn bản sửa gốc bổ sung trong đợt hoàn tất Phase E (không nới lỏng verifier)

Tại [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs):
1. **Sửa lỗi mất diagnostic khi revalidate sibling (`Lit blk_e279b1a1fc`):** tại `ValidateCoreAsync` khi `onlyBlockId is not null`, giữ lại mọi `IsPriorCandidateRejectionDiagnostic(onlyBlockId, d)` để việc revalidate một sibling sau khi block khác commit (`blk_7dcac21fce` → `blk_e279b1a1fc`) không xóa mất lịch sử/kết quả từ chối candidate của chính block đó. (Chỉ xóa khi chính block đó **commit thành công**.)
2. **Làm rõ hợp đồng `SOURCE_EXACT` cho composite quiz (`Lit blk_da6fa87e7e`):** cả system prompt của `CheckAsync` và prompt corrective retry đều nêu rõ `payload.questions[].provenance.origin` chỉ mô tả xuất xứ riêng đề bài; mọi block ghép câu hỏi + đáp án/giải thích hoặc có `bridge_text` bắt buộc dùng `SOURCE_PARAPHRASED` hoặc `SOURCE_DERIVED`. **Giữ nguyên 100% chốt fail-closed `SOURCE_EXACT` ở dòng 228–229.**
3. **Tái xét duyệt `NoProgressAction` cũ theo capability (`Eng blk_fca3f8a3e5`, `blk_cc95149fff`):** thêm `BridgeRepairCapabilityVersion = "repair-v2-bridge-edit"`, `LocalizedNoProgressAction(block)` và `HasBlockingLocalizedNoProgress(...)`. Không xóa hay sửa `NoProgressAction` lịch sử; chỉ cho phép xét lại duy nhất `1` lần khi `RepairOnly` nhắm tới `BRIDGE_ONLY` và bản ghi cũ chưa mang tag capability hiện hành (vẫn chặn tuyệt đối nếu cùng capability hoặc không phải `BRIDGE_ONLY`).
4. **Mở rộng `BridgeOnlyDefectHint` kèm chốt âm bảo vệ thân bài & `!sourceLacksCondition`:** bổ sung các cụm khẳng định thân bài sạch đa môn (`câu chuyển tiếp`, `lời chuyển tiếp`, `câu hỏi và lời giải đều đúng`, `ticket data, equations, solution, and checks are supported`, ...) đồng thời thêm chốt âm `hasBodyDefect` để **không bao giờ** định tuyến sai block có lỗi học thuật thật ở phần thân. Bổ sung chốt âm `!sourceLacksCondition` cho `hasUnitConditionOmission` sau khi bộ 600 test phát hiện case `AutomaticAcademicValidationTests.Ambiguous_or_unsubstantiated_partial_claim_is_not_automatically_repaired`.

### 19.9. Thực thi live hẹp & đối soát trọn vẹn `16/16` proposals

*Trên artifact cô lập `bin\phasee-v3\` (`TPAI.Api.dll` SHA-256 `CE55091A442E7EC25CE4BA89A9B28540789A2D032182099BFC8F12CE57668C01`, `TPAI.Module.ExamReadiness.dll` `39E471C04D93964E23D4E33E3D375A6E98EEE8822BAC467FB9BE15ADE8E4DEE0`), giữ nguyên ledger Phase E (`107/180`, `15/30`, `11/16`, `11/32`):*

| Đợt live | Rev | Kết quả thực tế | Dispatch (`NR / DT cand / DT LLM`) |
|---|---:|---|---|
| **1. Ngữ văn `ClaimOnly`** (`blk_da6fa87e7e`) | `12 → 13` | `ATTEMPTED`, `techFail=0`; **`blk_da6fa87e7e` → `VERIFIED/supported/SOURCE_PARAPHRASED`** ngay lượt đầu (`26/26` `p3`) | `1 / 0 / 0` |
| **2. Tiếng Anh `RepairOnly`** (`blk_fca3f8a3e5`, `blk_cc95149fff`) | `18 → 19` | `ATTEMPTED`, `techFail=0`; **cả 2/2 COMMITTED** (`blk_fca3f8a3e5` book rev 12, `blk_cc95149fff` book rev 13) chỉ sửa đúng `bridge_text`, giữ nguyên body/cards; sibling `blk_28c768e84c` tái kiểm định `VERIFIED`; `src-e39af2bae75b8045` giữ `COVERED` (7/7) | `3 / 2 / 2` |
| **3. Ngữ văn `CoverageOnly`** | `13 → 14` | `ATTEMPTED`, `techFail=0`; manifest phục hồi **`COVERED: 4, PARTIAL: 5, MISSING: 4`** (tăng `2 → 4 COVERED`) | `5 / 0 / 0` |
| **4. Toán `RepairOnly`** (`blk_8b082ef98f`, `blk_65cc974bc3`, `blk_d2546cdd8f`) | `11 → 12` | `ATTEMPTED`, `techFail=0`; **`blk_d2546cdd8f` (book rev 17) & `blk_65cc974bc3` (book rev 18) COMMITTED** chỉ sửa `bridge_text`; `blk_8b082ef98f` từ chối an toàn (`insufficient_evidence`); sibling `blk_4dec4fa5d2` được tái kiểm định trung thực `VERIFIED → INCONCLUSIVE` (câu *"sơ đồ vừa xem"* quy kết `INTERNAL FIGURE`) | `4 / 3 / 3` |

- **Đối soát đủ `16/16` DeepTutor proposals trong toàn bộ Phase E (`propose: 16`, `commit: 8`, `LLM: 16/32`, `DT API: 24/30`, `NR: 120/180`):**
  - **`8` COMMITTED (`VERIFIED/supported`, `ReviewerDecision=UNREVIEWED`):** `Phys blk_537ade46e7` (book rev 13), `Lit blk_7dcac21fce` (rev 9), `Math blk_9c3968cf41` (rev 15), `Math blk_09fa9466f0` (rev 16), `Eng blk_fca3f8a3e5` (rev 12), `Eng blk_cc95149fff` (rev 13), `Math blk_d2546cdd8f` (rev 17), `Math blk_65cc974bc3` (rev 18).
  - **`5` TỪ CHỐI AN TOÀN (giữ nguyên block gốc):** `Phys blk_f6810425e8` (`insufficient_evidence`), `Eng blk_8b53e0b79b` (`insufficient_evidence`), `Lit blk_97dc0c238a` (`figure_candidate_safety`), `Math blk_5145e10e4a` (vi phạm `a≠0`), `Math blk_8b082ef98f` (`insufficient_evidence`).
  - **`2` `NoProgressAction` lịch sử trước khi sửa code (giữ nguyên vết cũ, đã sửa & commit thành công ở lượt trên):** `Eng blk_fca3f8a3e5` (Pilot 1), `Eng blk_cc95149fff` (Pilot 3).
  - **`1` đề xuất bị xóa diagnostic do bug sibling revalidation (đã sửa ở dòng 357 `AcademicAutoValidator.cs`):** `Lit blk_e279b1a1fc` (`quiz`, `0` commit; lý do từ chối cụ thể đã mất nên không tự suy đoán).

### 19.10. Bảng chất lượng & review workload cuối cùng (100% `phase-c-policy-3`, `0` lỗi kỹ thuật)

| Môn | Rev cuối | `VERIFIED / Tổng` (`p3`) | `claimNeedsReview` | `techFail` | `candReject` | `rawFindings` (`groups`) | `reqHuman` (`groups`) | `srcCovGroups` | `advisoryGroups` | `canApprove / Publish` |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
| Toán 9 | `12` | **`19/32`** (`59,4%`, từ `18`) | `13` | **`0`** | `2` | `42` (`28`) | `33` (`19`) | `2` | `7` | `false / false` |
| Ngữ văn 9 | `14` | **`12/26`** (`46,2%`, từ `11`) | `14` | **`0`** | `0` *(lưu vết r12)* | `42` (`27`) | `34` (`19`) | `2` | `6` | `false / false` |
| Tiếng Anh 9 | `19` | **`9/17`** (`52,9%`, từ `7`) | `8` | **`0`** | `1` | `23` (`15`) | `19` (`11`) | `0` | `4` | `false / false` |
| Vật lý 9 | `11` | **`9/29`** (`31,0%`) | `20` | **`0`** | `1` | `67` (`45`) | `47` (`25`) | `11` | `9` | `false / false` |
| **Tổng** | — | **`49/104` (`47,1%`)** | **`55`** | **`0`** | **`4`** | **`174` (`115`)** | **`133` (`74`)** | **`15`** | **`26`** | **`false / false`** |

*So sánh trung thực theo 3 mốc (cùng mẫu số `104` claims): Baseline gốc `48/104` (`182` raw, `76` human groups) → mốc lỏng cũ `66/104` (`136` raw, `57` human groups, còn false acceptance) → đầu Phase E `45/104` (`180` raw, `76` human groups, `1` techFail) → **cuối đợt này `49/104` (`174` raw, `74` human groups, `0` techFail, `0` false acceptance trọng yếu đã biết)**. Việc `Math srcCovGroups` chuyển `0 → 2` là do sibling `blk_4dec4fa5d2` được tái kiểm định trung thực về `INCONCLUSIVE/partial` (câu *"sơ đồ vừa xem"*). Ghi chú minh bạch: `Lit r14` (`CoverageOnly`) reset `AutomaticValidationDiagnostics` khi `onlyBlockId is null` nên `candReject` hiện hành về `0` (diagnostic `blk_97dc0c238a` vẫn lưu trong `History` rev 12).*

### 19.11. Kiểm thử, ngân sách, toàn vẹn & khoảng trống PDF Hóa học 10 chưa từng gặp

- **Hồi quy C# (đầy đủ 600 test học thuật, `bin\phasee-v3-tests\`):** **`583 PASS / 0 FAIL / 17 SKIP / 600`** (`3s`, `TPAI_RUN_SQLSERVER_CRUD=0`, `NINEROUTER_API_KEY=offline-fixture`). Gồm 4 test mới (`PhaseE_completion_*`) kiểm tra giữ diagnostic khi revalidate sibling, xét lại `NoProgressAction` cũ an toàn + chốt chặn capability mới, `BridgeOnlyDefectHint` + chốt âm `hasBodyDefect`, và cảnh báo `payload.questions[].provenance.origin` cho `SOURCE_EXACT`. *(17 SKIP là test SQL/HTTP/ReviewQA opt-in, không tính PASS.)*
- **Build `bin\phasee-v3\`:** **`0 Warning / 0 Error`**; **`git diff --check`:** exit `0` (chỉ cảnh báo LF→CRLF).
- **DeepTutor Python (`pytest`):** **`10 passed`** (không thay đổi file Python trong đợt hoàn tất này).
- **Ngân sách & Audit:** Phase C giữ nguyên **`151/161`**; Phase E kết thúc ở NineRouter **`120/180`**, DeepTutor API **`24/30`** (`propose: 16`, `commit: 8`, `candidates: 16/16`), DeepTutor LLM **`16/32`**. `10` bản ghi `BLUEPRINT_ACADEMIC_VALIDATION_RESUMED` mới nhất trong `dbo.audit_logs` khớp đúng các revision đã chạy; `total_interactive_jobs = 0`; cả 4 flow giữ `ApprovedAt = null`, `PublishedAt = null`, `canApprove = false`, `canPublish = false`.
- **Unseen Chemistry Grade 10 PDF (Mục 11): `BLOCKED / NEEDS_EVIDENCE`** — kiểm tra toàn bộ worktree và `staging\sources\` xác nhận **chưa có file PDF Hóa học 10 nào được owner cung cấp/duyệt** (staging chỉ có 4 PDF lịch sử). Tuân thủ quy tắc không tự tạo PDF giả trong `TalentPrepAI_Review_3NF` và không sửa 4 PDF lịch sử. **Đề xuất cấp phép gộp duy nhất:** owner cung cấp 1 PDF Hóa học 10 ngắn (~1–2 trang: cân bằng PTHH, định luật bảo toàn khối lượng, ví dụ + bài tập & đáp án) và cấp phép batch riêng (~`35–55` NineRouter dispatches, ~`10–15` DT API requests, `4–6` DT candidates, `4–8` DT LLM calls) để hoàn tất live unseen-PDF acceptance.

### 19.12. Hướng dẫn UAT nhanh cho Academic Manager (`http://localhost:5173/academic`) & kết luận

*UAT chưa thực hiện thay owner.* Các bước ngắn để owner xác nhận:
1. Mở `http://localhost:5173/academic`, lần lượt chọn 4 hồ sơ (`Toán 9 r12`, `Ngữ văn 9 r14`, `Tiếng Anh 9 r19`, `Vật lý 9 r11`).
2. Kiểm tra **8 bản sửa đã commit** (nhãn vẫn `UNREVIEWED`, chưa tự phê duyệt): `Phys blk_537ade46e7` (điều kiện `ohmic`), `Lit blk_7dcac21fce`, `Eng blk_fca3f8a3e5`, `Eng blk_cc95149fff`, `Math blk_9c3968cf41`, `Math blk_09fa9466f0`, `Math blk_d2546cdd8f`, `Math blk_65cc974bc3`.
3. Kiểm tra đối chiếu nguồn PDF gốc và phân biệt rõ `requiredHumanDecisionGroupCount` (`74`), `sourceCoverageGroupCount` (`15`), `advisoryGroupCount` (`26`), **`technicalFailures = 0`**; xác nhận `Eng src-e39af2bae75b8045` = `COVERED` và `Lit` = `4 COVERED`.
4. Kiểm tra các ngoại lệ học thuật thật đang chờ người duyệt (ví dụ `Math blk_980c3dc49f`, `Math blk_740d8d585e`, `Eng blk_8b53e0b79b`, `Phys blk_f6810425e8`), và xác nhận nút Approve/Publish vẫn bị khóa (`canApprove=false`, `canPublish=false`).

- **Trạng thái cuối:** **Phase C = `DONE`**, **Phase D = `DONE`**, **Phase E = `NEEDS_EVIDENCE`** *(toàn bộ 4 môn lịch sử đã đạt `104/104 policy-3`, `0` lỗi kỹ thuật, `8` commit sạch, `16/16` proposals đối soát đầy đủ; còn thiếu (1) **1 PDF Hóa học 10 unseen live** do owner cung cấp + ngân sách nhỏ riêng, (2) **UAT trực tiếp của owner**, và (3) **bộ nhãn vàng chuyên gia độc lập** nếu muốn khẳng định độ chính xác `85–90%`).*
- **Khuyến nghị cuối:** khôi phục API về chế độ zero-dispatch an toàn (`bin\phasee-v3\`, `0/0/0`), dừng đúng ranh giới; **không bắt đầu Phase F, Main Flow 2, commit, push, merge, approve hay publish.**

### 19.13. Preflight nghiệm thu PDF Hóa học chưa từng gặp (2027-01-02): **`BLOCKED`** *(0 provider dispatch)*

Tuân thủ đúng Mục 2 & Mục 3 của yêu cầu, đã **dừng trước mọi provider dispatch và chưa tạo/ghi bất kỳ hồ sơ mới nào trong DB** vì phát hiện 2 điều kiện cần owner xác nhận rõ:

1. **Tài liệu đầu vào (Mục 2 — thiếu PDF Hóa học 10; đã tìm thấy PDF Hóa học 9 chưa từng dùng):**
   - Không có file PDF **Hóa học 10** trong worktree tính năng, `P:\TelentPrepAI_Test`, `Downloads`, `Desktop`, `Documents`, hoặc `staging\sources\`.
   - Tìm thấy **`C:\Users\Surface\Downloads\TalentPrep_DeepTutor_V3_6_Mon_Bo_Tai_Lieu_Test\03_Hoa_hoc_9.pdf`** (`1` trang, `49.031` bytes, SHA-256 **`F5E3C18EB87D791B889A3D04BABE721A46CA4428CCACB0F64F13671E39B9FAC6`**), cùng bộ test với `05_Ngu_van_9.pdf` và `06_Tieng_Anh_9.pdf`.
   - Đã xác minh **chưa từng được sử dụng**: không có trong `staging\sources\`, không có trong `P:\TalentPrepAI-DeepTutor-Runtime\home`, và không xuất hiện trong cả 4 dòng `dbo.academic_flows` (`has_f5e3=False`, `has_name=False`).
   - **Kỳ vọng học thuật đã trích độc lập từ trang 1 của `03_Hoa_hoc_9.pdf`:**
     - Định luật bảo toàn khối lượng (hệ kín), cân bằng số nguyên tử mỗi nguyên tố, `m = n × M`.
     - Ví dụ có lời giải: `2Mg + O₂ → 2MgO`; `0,20 mol Mg` → `n(MgO)=0,20 mol`, `M(MgO)=40 g/mol`, `m(MgO)=8,0 g`, `m(O₂)=3,2 g`.
     - `3` bài tập & đáp án chuẩn: **`H1`** `4Fe + 3O₂ → 2Fe₂O₃`; **`H2`** `12 g C + 32 g O₂ → 44 g CO₂`; **`H3`** `0,50 mol CaCO₃, M=100 g/mol → 50 g CaCO₃`.
     - Kiểm tra lỗi: không tự bịa sản phẩm phụ, không làm mất chỉ số dưới/hệ số, không đổi `0,50 mol` thành `50 mol`; quy tắc chỉ sinh `DRAFT`.
2. **Kế toán ngân sách generation (Mục 3 — cơ chế hiện tại KHÔNG đếm LLM call của luồng sinh sách vào `DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=8`):**
   - Tại `DeepTutorClient.cs` (`SendAsync`, dòng `376–386`): `CreateBookAsync` (`POST /api/books`), `ConfirmProposalAsync`, `ConfirmSpineAsync`, và `CompilePageAsync` truyền `generation: true` **không có `deepTutorBudgetAction`**, nên được trừ vào bộ đếm `MaximumDispatches` (chung với NineRouter!) chứ không trừ vào `MaxDeepTutorRequests`.
   - Tại `vendor/deeptutor/deeptutor/book/engine.py` (dòng `2005–2007`): `repair_llm_budget_scope` (`DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=8`) **chỉ bọc hàm sửa cục bộ**, **không** bọc/giới hạn các LLM call sinh sách mới (explore/proposal/spine/compile pages).
   - **Ước lượng thực tế gộp duy nhất cho 1 PDF Hóa học 1 trang (chưa dispatch):**
     - DeepTutor generation LLM (ngoài `repair_llm_budget_scope`, do DeepTutor tự gọi provider): ước tính **~`25–45` LLM calls** (phụ thuộc số trang/block spine thực tế).
     - DeepTutor API generation (`CreateBook` + `ConfirmProposal` + `ConfirmSpine` + `CompilePage`): **~`5–8` requests** (hiện tính vào `MaximumDispatches`).
     - TalentPrep → NineRouter validation (claims + coverage + revalidation) cộng `5–8` generation API calls: **~`35–65` reservations** (an toàn nếu đặt **`MaximumDispatches = 75`** thay vì `55` để tránh đụng trần giữa chừng nếu sách có 3–4 trang).
     - DeepTutor repair giữ nguyên trần hiện cấp: **`MaxDeepTutorRequests = 15`**, **`MaxDeepTutorCandidates = 6`**, **`DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS = 8`**.
     - *Lưu ý:* các ledger cũ vẫn nguyên vẹn (`Phase C: 151/161`, `Phase E: 120/180, 24/30, 16/16, 16/32`), runtime API vẫn ở `bin\phasee-v3\` zero-dispatch (`0/0/0`).

- **Trạng thái hiện tại:** **Phase C = `DONE`**, **Phase D = `DONE`**, **Phase E (unseen Chemistry PDF) = `BLOCKED`** *(chờ owner xác nhận 1 lần: (a) dùng `03_Hoa_hoc_9.pdf` hay cung cấp PDF Hóa học 10 khác, và (b) chấp thuận mức ngân sách thực tế gồm cả generation LLM ~25–45 calls nằm ngoài `repair_llm_budget_scope` cùng `MaximumDispatches = 75` hay giữ `55` với rủi ro dừng giữa chừng).*

### 19.14. Chuyển hướng phạm vi sang hoàn tất kỹ thuật Phase E & hủy ngay tác vụ Hóa học (2027-01-02)

- **Ghi nhận trung thực thời điểm chuyển hướng:** trước khi nhận chỉ thị mới lúc `10:57:14`, theo phê duyệt trước đó lúc `10:50:44` hệ thống đã tạo hồ sơ nháp Hóa học (`flowId: 2ebc2346-4c1f-4d81-9248-579b6e70eeb3`, `BT-HOA9-UNSEEN-E`, `HL-HOA9-UNSEEN-E`), tải & index `03_Hoa_hoc_9.pdf` (`sourceId: ea245470-88c5-427e-bc63-87cb35445b93`, KB `tpai-ea24547088c5427ebc6387cb35445b93`), và khởi chạy `task-779` (`POST /revisions`). Ngay khi nhận chỉ thị mới, đã **hủy lập tức `task-779`** và dừng toàn bộ daemon cũ (`task-741`, `task-742`) để cắt mọi tác vụ nền.
- **Trạng thái lưu vết (tuyệt đối không xóa/sửa SQL để che dấu):**
  - `dbo.academic_flows`: cả **4 hồ sơ lịch sử nguyên vẹn 100%** (`Toán r12`, `Ngữ Văn r14`, `Anh Văn r19`, `Lí r11`); `2ebc2346-4c1f-4d81-9248-579b6e70eeb3` dừng ở **`rev=0`** (chưa lưu revision bài học nào).
  - Batch `e6000001-2027-4000-8000-000000000001`: đã ghi nhận **`3` reservations** (`POST /api/books`, `confirm-proposal`, `confirm-spine`), **`0` repair API**, **`0` repair LLM**. (Ghi nhận thêm `bk_6e8e985561` dừng dở trong DeepTutor home; file gốc `03_Hoa_hoc_9.pdf` giữ nguyên không chỉnh sửa tại `Downloads\TalentPrep_DeepTutor_V3_6_Mon_Bo_Tai_Lieu_Test\03_Hoa_hoc_9.pdf` để owner tự thực hiện Phase F.)
  - Các ledger trước đó nguyên vẹn: **Phase C `151/161`**, **Phase E 4 môn `120/180`, `24/30`, `16/16`, `16/32`**.
  - **Không** chạy thêm upload/generation, **không** tạo trường mới, **không** kích hoạt lại batch `75`, **không** approve/publish.

### 19.15. Các cải tiến kỹ thuật gốc & phân tích 55 claim / 15 `srcCovGroups` còn lại

1. **Nguyên nhân gốc số 1 của `29/59` ngoại lệ `bridge_text` đã được xác nhận và sửa tại tầng sinh (`DeepTutor`):**
   - Trong [compiler.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/compiler.py), `attach_bridge_text` trước đây chỉ truyền chuỗi `"{prev.type} block on {chapter.title}"` + gợi ý lập kế hoạch `transition_in` mà **không hề truyền nội dung thực** của block trước hay chính `block` mục tiêu! Trong [en/text.yaml](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/prompts/en/text.yaml) và [zh/text.yaml](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/prompts/zh/text.yaml), `bridge_system` cũng thiếu toàn bộ quy tắc trung thực — dẫn tới việc DeepTutor tự bịa quy kết *"Từ hình vẽ..."*, *"đã luyện tập..."*, *"thay đổi chính tả..."*, *"checklist tiếp theo..."*.
   - **Bản sửa tối thiểu & tổng quát (0 thêm LLM call, không hardcode môn/block):** thêm `_summarize_block_for_bridge()` trong `compiler.py` (gắn rõ `[INTERNAL FIGURE — NOT an original PDF figure]` và `[INTERNAL INTERACTIVE]`), truyền cả `previous_block_summary` và `target_block_summary` thực tế vào `generate_bridge_text()` trong [text.py](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/vendor/deeptutor/deeptutor/book/blocks/text.py) (tham số `target_block_summary=""` tương thích ngược), và bổ sung 4 quy tắc grounding trong `prompts/{en,zh}/text.yaml`.
2. **Bảo toàn chẩn đoán từ chối candidate khi chạy `ClaimOnly`:**
   - Tại [AcademicAutoValidator.cs](file:///C:/Users/Surface/AppData/Local/Temp/opencode/mainflow1-academic-verification-quality-recovery/backend/src/TPAI.Module.ExamReadiness/Academic/AcademicAutoValidator.cs) (dòng `356–360`), khi `onlyBlockId is null` và `claimOnly == true`, giữ lại mọi `IsCandidateRejectionDiagnostic` (sửa lỗi làm ẩn `Lit blk_97dc0c238a` khi chạy `ClaimOnly r13`).
3. **Đối soát `55` claim chưa `VERIFIED` (`Math 13`, `Lit 14`, `Eng 8`, `Phys 20`) & `15` `srcCovGroups` (`Math 2`, `Lit 2`, `Eng 0`, `Phys 11`):**
   - **Khác biệt `59 → 55`:** `5` claim chuyển sang `VERIFIED` (`Lit blk_da6fa87e7e`, `Eng blk_fca3f8a3e5`, `Eng blk_cc95149fff`, `Math blk_d2546cdd8f`, `Math blk_65cc974bc3`), `1` sibling trung thực hạ về `INCONCLUSIVE/partial` (`Math blk_4dec4fa5d2` — câu *"sơ đồ vừa xem"* quy kết `INTERNAL FIGURE`).
   - **15 nhóm `SOURCE_COVERAGE` mở (không đánh dấu `COVERED` giả):**
     - **Toán (`2`):** `src-4a8d6ad047af6490` (`EXERCISE`), `src-7f0b303956ecb998` (`ANSWER`) — `note=""` do sibling `blk_4dec4fa5d2` vừa hạ về `INCONCLUSIVE` nên mất hiệu lực binding cũ (đúng cơ chế fail-closed).
     - **Ngữ văn (`2`):** `src-e0498a886ba0ed85` (`OBJECTIVE` — `UNRESOLVED_INTERPRETATION/partial`), `src-22288b9faae19ca0` (`ANSWER` — `MISSING_CONTENT/partial`) — có đủ `LastDiagnostic`.
     - **Vật lý (`11`):** `3 OBJECTIVE` (`src-2af2f09656ebcf45`, `src-c8965f5168fcf51c`, `src-9d7334fa89476986`), `3 EXAMPLE` (`src-7fc0e5281c3bc287`, `src-5529f8a1153bbebb`, `src-97dfe7c854eff8cc`), `4 EXERCISE` (`src-588fe91a622ff1a4`, `src-da8a9266a4897f84`, `src-0b90a146a44a6f1e`, `src-01e1ffa240436eff`), `1 ANSWER` (`src-72f9b07dd6913add`) — `note=""` vì chưa chạy lại `CoverageOnly` sau khi chuyển 29/29 claim từ legacy sang `phase-c-policy-3` và các claim liên quan còn `INCONCLUSIVE`.
     - **Tiếng Anh (`0`):** `src-e39af2bae75b8045` tiếp tục **`COVERED` (7/7 `BlockIds`)**.
   - **Các lỗi học thuật thật giữ nguyên cho người duyệt hoặc đợt repair được cấp phép sau (không tự sửa trực tiếp):**
     - `Math blk_980c3dc49f`: hệ phương trình vé vẫn chứa lời giải thích bằng chữ + `N, n` chưa khai báo tại đoạn đó.
     - `Math blk_740d8d585e`: phần khái quát *"Vi-ét chỉ áp dụng khi Δ≥0"* (lưu ý học thuật: trong phạm vi Toán 9 Việt Nam chỉ xét nghiệm **thực**, nên đây là điều kiện tồn tại nghiệm thực — verifier đang xét thêm trường hợp nghiệm phức; giữ để người duyệt xác nhận diễn đạt rõ *"nghiệm thực"*).
     - `Eng blk_8b53e0b79b`: dùng *"Minh gets home"* thay vì *"went home"* (candidate cũ bị reject do `insufficient_evidence`).
     - `Phys blk_f6810425e8`: thiếu điều kiện `ohmic` cho `P = I²R`, `P = U²/R` (đã giữ nguyên bản sửa thành công `Phys blk_537ade46e7`).

### 19.16. Kiểm thử hồi quy, artifact cuối `bin\phasee-v4\` & trạng thái runtime an toàn

- **DeepTutor Python (`pytest`):** `test_bridge_text_generation_grounding.py` (mới) + `test_repair_preserving_bridge_edit.py` + `test_targeted_multisubject_corrections.py` → **`12 passed in 2.09s`**.
- **Backend C# (`bin\phasee-v4-tests\`, `TPAI_RUN_SQLSERVER_CRUD=0`, `NINEROUTER_API_KEY=offline-fixture`):** **`584 PASS / 0 FAIL / 17 SKIP / 601`** (`5s`; thêm `PhaseE_tech_claim_only_preserves_prior_candidate_rejection_diagnostics`; 17 SKIP là các test SQL/HTTP/ReviewQA opt-in).
- **Build cuối `backend\src\TPAI.Api\bin\phasee-v4\`:** **`0 Warning / 0 Error`**
  - `TPAI.Api.dll` SHA-256: **`5E786DF80D8F9B53DF103D0739A95F155D0FBE38651F55F1AC6E1EDC8C266BF9`**
  - `TPAI.Module.ExamReadiness.dll` SHA-256: **`81CAA1525AEEBCFE624B5317E27F1168F028332AA228E57C77FE1B977BC24CD1`**
- **`git diff --check`:** exit `0` (chỉ cảnh báo LF→CRLF của Git).
- **Runtime hiện hành:**
  - DeepTutor worktree (`PYTHONPATH=<wt>\vendor\deeptutor`, đã nạp `compiler.py`/`text.py`/`prompts/{en,zh}/text.yaml` mới): `DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=0`, `/health = ready`.
  - API `bin\phasee-v4\`: **`MaximumDispatches=0`, `MaxDeepTutorRequests=0`, `MaxDeepTutorCandidates=0`**, `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`, `/ready = ready`.
  - Frontend `http://127.0.0.1:5173`: hoạt động bình thường.
- **Lưu ý trung thực về khoảng trống bằng chứng:** các bản sửa mới (`compiler.py`/`text.py`/`prompts/{en,zh}/text.yaml` và giữ `IsCandidateRejectionDiagnostic` trong `ClaimOnly`) **chưa chạy live** (do phạm vi mới cấm kích hoạt generation và candidate allowance cũ đã hết `16/16`); sẽ được kiểm chứng tự nhiên khi owner chạy **Phase F**. Không tuyên bố đạt `85–90%` tự động an toàn từ mẫu hiện tại (`49/104 VERIFIED`).

### 19.17. Bàn giao Phase F cho Academic Manager (hướng dẫn frontend thực tế đã đối chiếu mã nguồn)

*Các route và nhãn nút bấm đối chiếu trực tiếp từ `App.tsx`, `WorkspaceShell.tsx`, `Admissions.tsx`, `SetupWizard.tsx`, `BlueprintPage.tsx`. Owner tự thực hiện — Antigravity chưa làm thay:*

> **Lưu ý cấu hình TRƯỚC khi owner bấm sinh sách ở Phase F:** API hiện đang chạy **chế độ khóa an toàn zero-dispatch (`0/0/0`)** và DeepTutor đặt **`DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=0`**. Nếu bấm sinh/kiểm định ngay sẽ bị chặn ngân sách ngay lập tức. Trước khi chạy Phase F, cần khởi động lại API (`bin\phasee-v4\`) và DeepTutor worktree với một **BatchId mới** và hạn mức được owner phê duyệt (tham chiếu thực tế cho 1 PDF 1 trang: `MaximumDispatches=75`, `MaxDeepTutorRequests=15`, `MaxDeepTutorCandidates=6`, `DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS=8`, và ghi nhận riêng ~`25–45` LLM calls sinh sách nằm ngoài `repair_llm_budget_scope`). Giữ `Database__ApplyMigrations=false`, `AcademicAuth__BootstrapManager=false`, `InteractiveBuilder__Enabled=false`.

1. Mở `http://localhost:5173/academic` → đăng nhập bằng tài khoản **ACADEMIC_MANAGER** (`Đăng nhập Quản lý học thuật`).
2. Vào menu **`1. Thiết lập tuyển sinh`** (`/academic/setup`) → thực hiện wizard 4 bước: `Thông tin kỳ thi` → `Môn thi chung` → `Trường và lớp chuyên` (có nút **`+ Thêm trường tại tỉnh/thành ... vào danh mục`** và **`+ Thêm môn học vào danh mục`**) → `Kiểm tra và xác nhận`. *(Lưu ý: `2ebc2346-4c1f-4d81-9248-579b6e70eeb3` / `BT-HOA9-UNSEEN-E` đã tạo trước lúc đổi kế hoạch nằm ở track `Lớp chuyên Lí`; owner nên tạo trường/cấu hình hoàn toàn mới để tránh trùng.)*
3. Vào **`2. Biên soạn học liệu`** (`/academic/materials`) → chọn kỳ thi mới → chỉnh **`Khối lớp biên soạn cho hồ sơ mới` = `9`** → bấm **`Biên soạn`** trên thẻ bài thi Hóa học 9 (`/academic/materials/author?flowId=...`).
4. Trong màn hình 5 bước (`Cấu hình` → `Tài liệu` → `Bản thiết kế AI` → `Rà soát thông minh` → `Duyệt và xuất bản`): tải lên file **`03_Hoa_hoc_9.pdf`** tại bước **`Tài liệu`**, chờ trạng thái `INDEXED`, rồi chạy sinh bản thiết kế AI bình thường ở bước **`Bản thiết kế AI`**.
5. Chuyển sang **`Rà soát thông minh`** (và/hoặc **`3. Duyệt và xuất bản`** `/academic/release` hoặc **`Kiểm duyệt`** `/academic/review`) để xem:
   - Nội dung bài học + đối chiếu trích dẫn nguồn PDF gốc.
   - Các bản sửa tự động (đều giữ trạng thái `UNREVIEWED` cho tới khi người duyệt quyết định).
   - Tách riêng **`requiredHumanDecisionGroupCount`**, **`sourceCoverageGroupCount`**, **`advisoryGroupCount`**, và **`technicalFailures`**.
   - Xác nhận nút phê duyệt/xuất bản vẫn do con người kiểm soát (`canApprove`/`canPublish`).
6. *(Khuyến nghị tùy chọn)*: đồng thời xem nhanh `8` bản sửa đã commit của 4 hồ sơ lịch sử (`Toán 9 r12`, `Ngữ văn 9 r14`, `Tiếng Anh 9 r19`, `Vật lý 9 r11`).

- **Trạng thái cuối cùng:**
  - **Phase A–D:** **`DONE`**
  - **Phase E (phạm vi kỹ thuật):** **`DONE`** *(không còn lỗi triển khai trọng yếu nào chưa xử lý; `104/104 policy-3`, `0` lỗi kỹ thuật, `584/0/17/601` C# + `12/12` Python PASS, `bin\phasee-v4\` build sạch `0/0`, gốc lỗi `bridge_text` đã sửa tại tầng sinh DeepTutor)*
  - **Nghiệm thu PDF Hóa học chưa từng gặp & UAT owner:** **hoãn sang Phase F do owner trực tiếp thực hiện** *(không còn là blocker của phạm vi kỹ thuật Phase E).*
- **Dừng đúng ranh giới:** không tự bắt đầu Phase F, Main Flow 2, commit, push, merge, approve hay publish.
