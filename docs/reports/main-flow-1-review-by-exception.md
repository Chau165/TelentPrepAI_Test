# Báo cáo triển khai Main Flow 1 — Human-in-the-Loop: Review by Exception

## 1. Thông tin nhiệm vụ

- **Loại nhiệm vụ:** FEATURE IMPROVEMENT (quick-win redesign theo brief đã duyệt `TalentPrep_MainFlow1_ReviewByException_OpenCode.md`).
- **Phạm vi:** luồng chính 5 bước của Academic Manager trong `frontend/src/features/blueprint/BlueprintPage.tsx`, endpoint `flow` trong `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs`, cổng phê duyệt/xuất bản trong `BlueprintApply.cs`, và bộ phân loại rà soát mới `BlueprintReview.cs`. Không thay đổi DeepTutor generation, prerequisite resolution, taxonomy, upload, authorization hay Interactive Builder.
- **Nhánh:** `fix/mainflow1-deeptutor-v3-integration-20261225` (baseline `11279cc`).
- **Trạng thái:** **DONE** (code + kiểm chứng tự động đạt; một số kiểm chứng trực tiếp cần môi trường SQL/API được ghi rõ NOT RUN ở mục 6).
- **Không push / không deploy** theo yêu cầu.

## 2. Nguyên nhân gốc của hai triệu chứng đã quan sát

1. **`pg_3f35a435b0` hiện như “trang”:** `BlueprintLesson.Page` là mã trang do DeepTutor sinh (định danh trang sách AI), không phải số trang PDF gốc. Trước đây UI in “Trang DeepTutor {page}” và bộ thu thập trích dẫn (`BookContentExtractor.CollectCitations`, gồm cả các khóa `ref`/`snippet`/`text`) có thể gom chính mã này vào danh sách trích dẫn cần người xác minh.
2. **`y = ax²` hiện như trích dẫn:** cùng bộ thu thập trên thu mọi chuỗi dưới khóa liên quan trích dẫn trong payload trang DeepTutor, kể cả chuỗi công thức là nội dung học liệu (snippet). Chuỗi công thức sau đó bị đối xử như tham chiếu nguồn phải được Quản lý học thuật gắn nhãn VERIFIED kèm bằng chứng/ghi chú cho từng mục.

Cả hai đều được xử lý bằng phân loại phía máy chủ (mục 4), không sửa payload DeepTutor và không làm mất nội dung học liệu.

## 3. Luồng nghiệp vụ đã triển khai

1. **Cấu hình** — giữ nguyên (Setup).
2. **Tài liệu** — giữ nguyên upload/index. Thêm endpoint xem tài liệu gốc có kiểm soát quyền theo chủ hồ sơ.
3. **Bản thiết kế AI** — giữ nguyên DeepTutor generation; bằng chứng nguồn (matches theo trang PDF thật, coverage, evidence pointers) đã có sẵn từ vòng sinh được tái sử dụng để phân loại tự động, không chạy lại.
4. **Rà soát thông minh (thay cho các biểu mẫu từng trích dẫn/claim):**
   - Header: tên kỳ thi/chương trình, môn, lớp, năm, phiên bản, trạng thái thật; tổng đếm từ dữ liệu thật (bài học, kỹ năng duy nhất theo domain/topic/skill, tham chiếu duy nhất sau khi loại chuỗi không phải nguồn).
   - Tab **Tổng quan**: cấu trúc, độ phủ, trạng thái bằng chứng, trạng thái quy chế; liên kết tới ngoại lệ và xem học liệu.
   - Tab **Cần rà soát (n)**: chỉ các ngoại lệ chưa giải quyết, lỗi chặn xếp trước. Chọn một mục mở chế độ đối chiếu song song: tài liệu nguồn thật (trang PDF gốc khi suy ra được + đoạn trích, nút mở tài liệu gốc tại trang) bên trái; nội dung đã sinh (block/claim render thật) bên phải. Các nút `Chấp nhận kèm căn cứ`, `Xác nhận đã đối chiếu`, `Chấp nhận chưa xác minh`, `Trả lại để sửa`, `Sửa nội dung`, `Yêu cầu tạo lại`. Mục đã xử lý thu gọn trong “Đã xử lý (n)”.
   - Tab **Học liệu**: toàn bộ trình xem/sửa bài cũ (taxonomy, tiên quyết, coverage, phiên bản) được giữ nguyên.
5. **Duyệt và xuất bản**: tóm tắt sẵn sàng gọn; biểu mẫu rà soát quy chế chỉ hiện khi quy chế áp dụng; nút phê duyệt cấp chương trình và xuất bản bị khóa kèm lý do khi còn ngoại lệ yêu cầu/lỗi chặn. Phê duyệt vẫn tạo bản nháp đã duyệt (DRAFT) tách biệt xuất bản như trước.

## 4. Phân loại tự động và cổng máy chủ

`BlueprintReviewPolicy` (mới) phân loại từng mục thành: `AUTO_CHECKED` (đối chiếu văn bản xác định: nguồn gốc SOURCE_EXACT, hoặc snippet nguồn nguyên văn nằm trong claim kèm pointer PDF/anchor, hoặc trích dẫn khớp snippet nguồn đã lưu — không phát hiện mâu thuẫn trong phạm vi kiểm tra đó), `NEEDS_REVIEW` (thiếu/chưa đủ căn cứ), `BLOCKING` (máy đánh dấu INCORRECT, người duyệt ghi CONTRADICTED, nội dung trống, thiếu cấu trúc bắt buộc, lỗi chặn chất lượng), `RESOLVED`/`ACCEPTED` (quyết định người thật có actor/thời điểm/ghi chú; ACCEPTED không bao giờ bị gắn nhãn VERIFIED), `NON_SOURCE` (mã trang AI `pg_…` và chuỗi công thức).

- Nguồn gốc `UNVERIFIED` không thể được chấp nhận bằng ghi chú (cả ở chính sách lẫn endpoint) — đúng tinh thần “ghi chú không tự tạo bằng chứng”.
- Quy chế chỉ áp dụng khi có `sourceReference` đã khai báo hoặc nội dung sinh thực sự chứa căn cứ tuyển sinh (điểm chuẩn, chỉ tiêu/phương thức tuyển sinh…); chưa đủ căn cứ xác định (chưa có bài) thì mặc định áp dụng (fail-closed). Chương trình học liệu thông thường không còn bị bắt rà soát quy chế vô liên quan.
- `RequireReady` là cổng máy chủ duy nhất cho phê duyệt/xuất bản: lỗi chặn và ngoại lệ cần xử lý (trừ taxonomy/tiên quyết/coverage được quyết định bao hàm bởi hành động phê duyệt cấp chương trình, và coverage manifest vẫn bị cổng riêng `RequireCoverage` chặn như cũ) đều chặn phê duyệt; trích dẫn ACCEPTED_UNRESOLVED vẫn chặn xuất bản như quy định cũ.
- Quyết định ngoại lệ (`POST /flow/{id}/exceptions/review`) ghi vào đúng revision của history, kiểm tra xung đột phiên bản (409 khi stale), audit `BLUEPRINT_EXCEPTION_REVIEWED` (actor, loại, quyết định, lesson/block/citation, ghi chú), và báo cho hook Interactive Builder khi hồ sơ đã duyệt — giống cơ chế của endpoint cũ.
- Endpoint cũ `citations/review` giữ lại tương thích ngược; chỉ khác là `claims` được phép vắng mặt (giữ nguyên quyết định claim đã có) thay vì bắt buộc gửi đủ.
- Sửa/tạo lại dùng lại đường `revisions` hiện có: `BlueprintBook.Merge` vốn đã vô hiệu quyết định trích dẫn/claim của nội dung thay đổi và giữ phần không đổi theo cùng source revision; tạo lại theo đúng bài (`target`) khi được gọi từ hàng đợi.

Tóm tắt rà soát được máy chủ tính từ dữ liệu đã lưu và trả trong `GET /flow/{id}` (`review`); frontend dùng dữ liệu này khi có, nếu không tự tính theo cùng quy tắc (dùng cho hồ sơ cũ/test).

## 5. Hành vi được bảo toàn

- DeepTutor generation, checkpoint, prerequisite resolution, taxonomy, coverage manifest, deterministic checks của `LessonQuality`,ownership câu hỏi: không đổi.
- `LessonQuality.RequireReview` và `BlueprintPublicationPolicy.Validate*` giữ nguyên chữ ký/hành vi cho các đường cũ và test cũ; cổng mới chỉ thay thế cách áp dụng trong `BlueprintApply.Commit`/`ValidateCohortCitations`/`SynchronizeLessonCitations` theo phân loại trên. Các claim đã duyệt thủ công theo luật cũ vẫn qua `ValidateClaimForPublication` đầy đủ.
- Vòng đời duyệt → nháp đã duyệt → xuất bản, hiển thị học sinh, và hook Interactive Builder (`OnFlowApprovedAsync` với đúng revision/bản ghi content đã duyệt): không đổi. Không migration nào được thêm; `ContentJson` chỉ bổ sung trường `classification` (additive).

## 6. Kiểm chứng (thực tế đã chạy)

| Kịch bản | Kỳ vọng | Thực tế | Kết quả | Bằng chứng |
|---|---|---|---|---|
| Chương trình đủ căn cứ tự động | Phê duyệt cấp chương trình, không điền form từng mục | Claim SOURCE_EXACT + pointer PDF tự động đạt; phê duyệt thành công không POST rà soát nào | PASS | `BlueprintReviewPolicyTests.ExactSourceText...`; FE test “công thức và mã trang AI…” |
| Hỗn hợp đạt/chưa đủ căn cứ | Chỉ ngoại lệ hiện mặc định; duyệt bị chặn khi chưa xử lý | Hàng đợi hiển thị trích dẫn/claim chưa đối chiếu; xử lý xong mới phê duyệt/xuất bản được | PASS | FE test rà soát quy chế + hàng đợi ngoại lệ |
| Công thức như trích dẫn + mã trang AI | Phân loại đúng, không fabricate số trang PDF | Cả hai bị xếp NON_SOURCE; mã trang AI hiện kèm chú thích “không phải trang PDF” | PASS | Unit `FormulaAndGeneratedPageId...`; FE test |
| Thiếu/mâu thuẫn bằng chứng, khối trống | Không PASS giả/VERIFIED giả; lỗi chặn không bypass | INCORRECT/CONTRADICTED → BLOCKING; nguồn UNVERIFIED không chấp nhận được bằng ghi chú (cả UI lẫn API) | PASS | Unit tests; FE test “claim bị chặn…” |
| Nguồn dùng chung nhiều claim/bài | Tái dùng nguồn, không phình số đếm, vẫn kiểm riêng từng claim | 2 bài dùng chung 1 tham chiếu: unique=1, tổng trích dẫn=2, cả hai tự động đạt riêng | PASS | Unit `SharedSourceAcrossLessons...` |
| Quy chế không áp dụng vs áp dụng | Bỏ qua khi không liên quan; giữ cổng khi áp dụng | Không có sourceReference + không có căn cứ tuyển sinh → không áp dụng; có sourceReference/chưa rà soát → chặn | PASS | Unit `RegulationGateAppliesOnly...`; FE tests |
| Sửa/tạo lại có chọn lọc | Vô hiệu phần đổi, giữ phần không đổi, job lỗi không thành đã xử lý | Dùng lại Merge/revisions hiện có (đã có test cũ bao phủ invalidation); nút tạo lại gọi đúng `target` | PASS (theo test cũ + đường dùng lại) | Toàn bộ suite backend đạt |
| Làm mới / hồ sơ cũ | Trạng thái rà soát bền vững, không cần tải lại/sinh lại | Tóm tắt tính từ history đã lưu ở mỗi GET; không migration | PASS (mức unit/FE) | FE tests mở lại hồ sơ |
| Phê duyệt trái phép/stale | Máy chủ từ chối, không tạo bản ghi duyệt giả | Endpoint ngoại lệ kiểm tra revision (409) và quyền chủ hồ sơ qua filter sẵn có; approve/publish kiểm tra revision trong transaction như cũ | PASS (code + test cũ) | Code review + suite |
| Nháp đã duyệt vs xuất bản | Đúng actor/revision; hiển thị theo luật xuất bản cũ | `Commit` giữ nguyên; ACCEPTED citation vẫn chặn xuất bản | PASS (mức unit/sync tests) | `BlueprintCitationSyncTests` đạt |
| Bàn giao Interactive Builder | Tiêu thụ đúng revision đã duyệt; validation/release giữ nguyên | Hook không đổi; quyết định ngoại lệ sau duyệt có báo hook như citations cũ | PASS (code) | Không đổi code hook |
| Chuỗi kiểm thử tự động liên quan | Regression DeepTutor/prerequisite | Backend (Release, loại trừ SqlServerCrud): **302 passed, 1 skipped**; Frontend: **138 passed (13 files)**; `npm run build` đạt | PASS | `dotnet test -c Release --filter Category!=SqlServerCrud`; `npm test`; `npm run build` |
| SQL CRUD + luồng HTTP thật trên DB | Approve/publish đồng bộ SQL | **NOT RUN** — biến môi trường `TPAI_RUN_SQLSERVER_CRUD` chưa đặt (LocalDB disposable chưa cấu hình trong phiên này); 6 test SQL được skip | NOT RUN | Ảnh hưởng: đường transaction SQL chưa được chứng thực trực tiếp; logic cổng đã có unit/sync test bao phủ |
| Chạy thật với API đang mở của người dùng | Smoke qua trình duyệt | **NOT RUN** — tiến trình `TPAI.Api` đang chạy khóa bản Debug hiện tại; không khởi động lại khi chưa được phép. Ảnh chụp màn hình do đó không có (không bịa bằng chứng) | NOT RUN | Build Release đã biên dịch thành công cho lần khởi động lại kế tiếp |

## 7. File thay đổi

- `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintReview.cs` (mới): phân loại, tóm tắt, cổng `RequireReady`, quy tắc quy chế.
- `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintFlow.cs`: thêm `review` vào chi tiết hồ sơ; endpoint `POST /{id}/exceptions/review`; endpoint xem tài liệu gốc `GET /{id}/sources/{sourceId}/content` (đúng chủ hồ sơ, có range processing cho PDF); `citations/review` cho phép vắng `claims`.
- `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs`: dùng cổng mới cho approve/publish/cohort/sync; ghi `classification` vào ContentJson; serialization an toàn null cho mục tự động đạt.
- `frontend/src/features/blueprint/BlueprintPage.tsx`: workspace 3 tab, đối chiếu song song, quyết định ngoại lệ, bước duyệt gọn; bộ phân loại phía client đồng bộ backend (chỉ là lớp hiển thị, máy chủ là thẩm quyền).
- `frontend/src/features/blueprint/blueprint.css`: tabs, lưới đối chiếu, preview tài liệu.
- Tests: `backend/src/TPAI.Tests/BlueprintReviewPolicyTests.cs` (mới, 8 test), cập nhật `BlueprintPage.test.tsx` (mở tab Học liệu; viết lại test luồng cũ theo hàng đợi ngoại lệ; thêm 2 test nghiệm thu). Không nới lỏng assertion test nào; các fixture thiếu `objective` được bổ sung vì dữ liệu thật bắt buộc có trường này.

## 8. Giới hạn và giả định đã ghi nhận

- “Tự động đạt” ở mức claim là kiểm tra đối chiếu văn bản có phạm vi giới hạn (nguyên văn/snippet), không phải chứng thực ngữ nghĩa toàn cục; paraphrase không có snippet nguyên văn vẫn vào hàng đợi như brief yêu cầu.
- Taxonomy/tiên quyết chưa xác nhận riêng và đánh giá coverage cũ được xử lý bằng hành động phê duyệt cấp chương trình (có audit) thay vì form riêng từng bài; cổng coverage manifest cho PDF vẫn chặn độc lập.
- Không có tổng trang PDF suy đoán: khi không suy ra được trang thật, UI ghi “chưa xác định” và hiển thị mã trang AI kèm chú thích.
- Kiểm chứng trực tiếp còn thiếu: SQL CRUD opt-in và smoke trình duyệt với API mới (xem mục 6).

## 9. Hướng dẫn đi bộ thủ công cho chủ sở hữu

1. Khởi động lại API bằng bản build mới (Release đã biên dịch sẵn trong quá trình kiểm chứng), mở frontend, đăng nhập Academic Manager.
2. Mở một hồ sơ chương trình đã có bản thiết kế (không cần tải lại tài liệu hay sinh lại). Bạn vào thẳng bước **Bản thiết kế AI** hoặc bước **Rà soát thông minh** tùy trạng thái hồ sơ.
3. Ở header workspace, đọc tổng số thật: bài học, kỹ năng, tham chiếu duy nhất, tự động đạt/cần rà soát/lỗi chặn/đã xử lý và thanh tiến độ.
4. Mở tab **Cần rà soát**: chọn một ngoại lệ. Bên trái là tài liệu nguồn thật (tên tệp, trang PDF gốc nếu suy ra được, đoạn trích; bấm “Mở tài liệu gốc” để xem PDF tại trang đó khi là PDF). Bên phải là nội dung đã sinh và lý do xếp ngoại lệ. Điền ghi chú/lý do rồi chọn **Xác nhận đã đối chiếu** (trích dẫn), **Chấp nhận kèm căn cứ** (claim, cần nguồn/trang/đoạn trích), **Chấp nhận chưa xác minh** (ngoại lệ trích dẫn có lý do), hoặc **Trả lại để sửa / Yêu cầu tạo lại**. Mục lỗi chặn không thể chấp nhận bằng ghi chú — hãy sửa nội dung ở tab **Học liệu** hoặc tạo lại bài.
5. Khi hàng đợi không còn mục bắt buộc xử lý, mở bước **Duyệt và xuất bản**: nếu chương trình có căn cứ quy chế, hoàn tất mục rà soát quy chế tại đó; nếu không, mục này sẽ báo không áp dụng. Bấm **Phê duyệt và lưu bản nháp** (tạo bản nháp đã duyệt, chưa hiển thị học sinh).
6. Chỉ khi đã duyệt, nút **Xuất bản chương trình** mới mở (và vẫn bị chặn nếu còn trích dẫn chưa xác minh). Sau xuất bản, kiểm tra học liệu ở phía học sinh/Interactive Builder như quy trình cũ — revision được tiêu thụ là đúng revision đã duyệt.

## 10. Kết luận và hành động kế tiếp

DONE. Main Flow 1 nay vận hành theo mô hình Review by Exception: máy tự kiểm tra trong phạm vi xác định được, con người chỉ xử lý ngoại lệ có ý nghĩa, phê duyệt cấp chương trình là quyết định bao hàm, và mọi cổng đều nằm ở máy chủ.

Việc chủ sở hữu có thể làm tiếp trong cùng phiên: khởi động lại API bằng build mới để xem giao diện thật trên hồ sơ Toán 9 sẵn có; nếu muốn chứng thực SQL đầy đủ, đặt biến môi trường LocalDB dùng một lần rồi chạy `scripts/test-local.ps1 -RunSqlServerCrudSmoke` (nếu script tồn tại trong môi trường của bạn). Không cần sửa code thêm cho các mục này.
