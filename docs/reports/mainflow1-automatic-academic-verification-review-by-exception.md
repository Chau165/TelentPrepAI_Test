# Main Flow 1 — Xác minh học thuật tự động và rà soát ngoại lệ

**Trạng thái: NEEDS_FIX.** Đã sửa các lỗi có bằng chứng và kiểm thử một claim thật, nhưng chưa hoàn thành vòng sửa cục bộ, xác minh lại toàn sách và chứng minh giảm đáng kể số quyết định. Không phê duyệt hay xuất bản chương trình.

## Checkout và dữ liệu

- Nhánh `fix/mainflow1-deeptutor-v3-integration-20261225`; HEAD `61c1f1fa235b1389b8fd02f565b0a72a9b5077f4`. `git ls-remote` xác nhận nhánh trên origin cùng SHA khi bắt đầu và khi tiếp tục công việc.
- Ban đầu có các mục chưa theo dõi `backend/src/.codegraph/`, `docs/reports/deeptutor-audit-toan9-f9e42398-2026-12-19.md`, `docs/reports/main-flow-1-automatic-academic-validation.md`, `tatus`; được giữ nguyên. Khi tiếp tục đã có thay đổi ở `GradeNineMath.cs` và `LessonQualityTests.cs` từ lượt trước và được giữ lại.
- Đọc **chỉ đọc** flow `MF1 SPINE P1 RETEST 20261226-2127`, revision 1, 5 bài, chưa duyệt. Một bản sao history được lưu trong `.local/artifacts/spine-p1-retest/current-history-readonly.json`; sau kiểm tra, hash history trong database vẫn khớp bản sao và flow vẫn chưa duyệt, chưa xuất bản. Không tìm thấy `IMPLEMENTATION_REPORT_TEMPLATE.md` qua tìm kiếm tên file trong repository.

## Phát hiện và sửa đổi

1. **Mất ràng buộc sau khi lưu JSON.** `AcademicAutoValidator.PayloadHash` trước đây hash `JsonElement.GetRawText()`, nên thay đổi khoảng trắng hoặc escape do serialization làm thay hash dù payload học thuật không đổi. Trong bản lưu có 3 claim `MachineResult=VERIFIED`, `ValidRecord=true`, nhưng cả 3 `BoundTo=false` vì payload hash không khớp; `ClaimsForReview` không thể giữ bằng chứng đó. Hash mới chuẩn hóa JSON bằng serializer; kiểm tra tương thích hash cũ khi còn khớp chính xác. `MachineCoverageVerification` cũng hỗ trợ binding cũ còn hợp lệ. Không phục hồi ba record cũ bằng suy đoán: chúng cần được verifier kiểm tra lại.
2. **Hai hệ ID nguồn khác nhau và truy xuất thiếu ngữ cảnh.** Anchor của DeepTutor dùng ID như `exercise-dba11f92f4d1`; manifest TalentPrep dùng `src-...`. Với claim `blk_201bbb299a`, anchor chỉ tới bài tập trang 6 nhưng xếp hạng từ khóa cũ không đưa mục bài tập tương ứng vào 8 mục đầu. `Retrieve` nay ưu tiên tối đa bốn mục có đoạn văn thực khớp anchor trên cùng trang, sau đó bổ sung theo xếp hạng cũ; bỏ qua mục vượt ngân sách mà vẫn xét các mục sau. Anchor chỉ chọn ngữ cảnh; verifier vẫn phải cung cấp ID, trang và đoạn khớp manifest, không tự được coi là bằng chứng đúng.
3. **Số học.** `GradeNineMath` nay phân tích phép nhân đặt sát ngoặc, gồm `2(-2)²`, với toán hạng số được hỗ trợ; phép tính sai và cú pháp không phân tích được vẫn bị chặn hoặc đưa vào rà soát.
4. **Dấu phân cách công thức.** Block `blk_9294b608d4` thực sự chứa `$x` theo sau bởi backtick thay vì dấu `$` đóng. Validator sửa duy nhất trường hợp hẹp có một backtick, số `$` lẻ và một ký hiệu đơn sau dấu mở, rồi chạy lại kiểm tra LaTeX. Giữ văn bản gốc trong block, dùng `EditedText` cho bản sửa, ghi action, và gửi payload hiệu lực cho verifier. Không suy đoán công thức dài hoặc cú pháp mơ hồ; sửa định dạng không đồng nghĩa xác minh học thuật.
5. **Chẩn đoán.** Lỗi verifier mới phân biệt thông báo kiểm tra nguồn không hợp lệ, JSON không hợp lệ, HTTP và timeout, không ghi nội dung phản hồi hay thông tin xác thực. Chẩn đoán cũ chỉ ghi loại ngoại lệ nên không thể xác định chính xác nguyên nhân của 17 lỗi lịch sử. Trường hợp không tìm thấy mục nguồn vẫn chưa có chẩn đoán đủ chi tiết.

## Luồng giữ nguyên và giới hạn còn lại

- `BlueprintBook.Generate` vẫn gọi validator trước khi lưu revision; không thay cấu trúc sinh bài, taxonomy, manifest hoặc số bài. `BlueprintReviewPolicy` và `BlueprintApply` đã có đường cho claim máy hợp lệ và citation đối chiếu tự động; không tạo xác nhận của người giả. Kiểm tra coverage hiện đòi hỏi nội dung giảng dạy và bằng chứng, không chỉ citation. Giữ nguyên các đường này.
- `BlueprintFlow` vẫn yêu cầu Academic Manager và revision hiện tại cho hành động phê duyệt/xuất bản; không có phê duyệt hay xuất bản tự động. Bằng chứng máy sai, mâu thuẫn hoặc không chắc chắn không được nâng thành đạt. Không thay chính sách kiểm soát hình vẽ hay cố hợp thức hóa SVG.
- **Chưa hoàn tất:** sửa nội dung thủ công qua `BlueprintBook.Merge` chưa chạy lại validator cục bộ cho block bị ảnh hưởng; coverage bị mở lại theo nguồn rộng hơn phụ thuộc trực tiếp. Chưa có đường an toàn trong luồng hiện tại để chạy lại toàn pipeline trên revision đã lưu mà không sinh lại sách hoặc ghi đè dữ liệu. Chưa tự động tạo/sửa nội dung thiếu cho từng nghĩa vụ coverage. Grouping theo block và quan hệ claim/citation/coverage chưa được chứng minh đầy đủ để giải quyết các quyết định trùng. Các vấn đề này giữ trạng thái NEEDS_FIX.
- Các rationale `partial` trong dữ liệu thật có cả trường hợp thiếu nguồn phù hợp và trường hợp có điều kiện toán học cần xem xét, chẳng hạn thiếu điều kiện `a ≠ 0`; không coi mọi `partial` là false positive. Các lỗi hình/SVG và năm lỗi `ARITHMETIC_UNVERIFIED` còn lại chưa được kết luận có thể sửa an toàn. Không khẳng định đã xử lý toàn bộ 17 lỗi verifier lịch sử.

## Kiểm thử và bằng chứng thực tế

- `dotnet test` với bộ lọc `AutomaticAcademicValidationTests`, `LessonQualityTests`, `BlueprintReviewPolicyTests`, `BlueprintPublicationPolicyTests`, `AcademicIntegrity`, `BlueprintApply`: **158 đạt, 1 bỏ qua, 0 lỗi**. Bài bỏ qua là kiểm thử cạnh tranh SQL yêu cầu `TPAI_RUN_SQLSERVER_CRUD=1` và LocalDB dùng một lần. Kiểm thử gồm payload JSON sau lưu/đọc, thay đổi payload làm vô hiệu bằng chứng, anchor khác ID và sai trang, verifier giả trả thiếu dữ liệu, LaTeX rõ ràng/mơ hồ, số học đúng và sai, chính sách và các regression hiện có.
- `InteractiveBuilderPhase1Tests`: **16 đạt, 0 bỏ qua**. Fixture kiểm tra snapshot giữ revision, hash, provenance và từ chối flow chưa duyệt. Source cho thấy `BlueprintApply.Commit` gửi snapshot sau commit qua `OnFlowApprovedAsync`; chưa kiểm tra bàn giao end-to-end trên chương trình thật vì chương trình chưa đủ điều kiện duyệt. Không thực hiện thao tác duyệt để thử.
- Một lần gọi verifier thật, không ghi DB, dùng riêng claim `blk_201bbb299a` từ snapshot và manifest nguồn: trước đó `INCONCLUSIVE/partial`; sau truy xuất mới verifier trả `VERIFIED`, `supported`, `SOURCE_DERIVED`, evidence trang 6 và 2; `ValidRecord=true`, `BoundTo=true` trong bộ nhớ. Lý do cho biết phép thế và kiểm tra điểm đúng, giải thích là diễn giải toán học chứ không phải nguyên văn. Đây là bằng chứng cho **một claim**, không phải xác nhận toàn bộ sách hay bằng chứng đã lưu. Kiểm thử fixture riêng xác nhận lưu/đọc JSON không làm mất binding mới.
- Cảnh báo `NU1900`: môi trường không lấy được dữ liệu advisory từ NuGet; các kiểm thử trên vẫn chạy. Không chạy sinh sách mới, toàn bộ bộ test hay nghiệm thu E2E.

## So sánh workload cùng phiên bản

Dùng cùng snapshot revision 1, cùng `BlueprintReviewPolicy.Build` và cùng tham số, so sánh binary backend đang phục vụ lần test cũ với source hiện tại; cột sau áp dụng sửa dấu phân cách **trong bộ nhớ** và chưa gọi lại verifier hay ghi dữ liệu. Số liệu sau không phải trạng thái database. Một blocker có thể tạo nhiều diagnostic, vì vậy các hàng không cộng thành tổng độc lập.

| Chỉ số | Trước | Sau thử ngoại tuyến |
|---|---:|---:|
| Claim + citation được đếm | 31 + 56 = 87 | 87 |
| Claim/citation tự kiểm tra | 0 + 8 = 8 | 8 |
| Nhóm quyết định bắt buộc | 61 | 61 |
| Số quyết định thô theo API | 119 | 115 |
| Diagnostic ngoại lệ hiển thị/thô | 137 | 133 |
| Finding blocker thô | 2 | 0 |
| Lỗi kỹ thuật đã lưu | 17 | 17 |
| Nghĩa vụ source coverage chưa hoàn tất | 9 | 9 |
| Claim cần rà soát / claim chặn | 13 / 1 | 14 / 0 |
| Citation cần rà soát | 48 | 48 |
| Finding `ARITHMETIC_UNVERIFIED` | 10 | 5 |
| Finding `LATEX` | 1 | 0 |
| Có thể duyệt / xuất bản | Không / Không | Không / Không |

Hai blocker thô ban đầu liên quan cùng block có LaTeX hỏng; sau sửa, claim vẫn cần xác minh. 61 nhóm chưa giảm nên chưa có bằng chứng đạt mục tiêu giảm đáng kể quyết định; 48 citation là số theo bài trước khi gộp, không phải 48 quyết định độc lập. Không đối chiếu 13 claim và 48 citation với 17 lỗi kỹ thuật như các tập độc lập. Lượt live một claim không được cộng vào cột sau vì không được lưu.

## Kết luận nghiệm thu

**NEEDS_FIX**: những sửa đã có chưa đáp ứng AC-06, AC-07 và AC-09; AC-02/03 đã có bằng chứng thực tế hạn chế cho một claim và kiểm thử giả lập, chưa được xác nhận trên toàn revision đã lưu; AC-04 còn hình và các trường hợp số học chưa xử lý; AC-05 còn 9 nghĩa vụ; AC-10 chỉ có kiểm thử adapter, chưa có bàn giao thật. Cần hoàn thiện revalidation cục bộ và xử lý coverage/grouping theo bằng chứng, sau đó chạy lại trên cùng phiên bản một cách an toàn và đo cùng định nghĩa trước khi tuyên bố DONE.
