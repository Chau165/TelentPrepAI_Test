# TalentPrep AI — Nghiệm thu Main Flow 1, Toán 9

## 1. Phạm vi và môi trường

BUG FIX P1 và nghiệm thu. Nhánh `fix/mainflow1-deeptutor-v3-integration-20261225`, HEAD và commit vendor `43c03c86ffd14df00e3ed0150ca00b2efd49cda1`. Kết quả dùng mã cục bộ chưa commit. Khi bắt đầu đã có thay đổi tại BlueprintBook, BlueprintPublicationPolicy, BlueprintPublicationPolicyTests, coverage_plan, source_manifest và test_source_first_remediation, cùng artifacts, backend/src/.codegraph, báo cáo kiểm tra cũ và tatus chưa theo dõi. Giữ nguyên dữ liệu lịch sử. Báo cáo theo đặc tả đính kèm vì mẫu và skill Web V3 không có trong checkout.

- DeepTutor 1.7.7 từ `P:\TelentPrepAI_Test\vendor\deeptutor\deeptutor`, venv `P:\TalentPrepAI-DeepTutor-Runtime\venv`. Bản thử dùng home riêng `P:\TalentPrepAI-DeepTutor-Runtime\mf1-c28-test\home`, API 8016. Backend .NET 8 cổng 8186, Vite kiểm thử cổng 5186. Không thay đổi dịch vụ 8001/8080 của người dùng.
- LocalDB `TalentPrepAI_MF1_c28_20261226_Test` dùng lược đồ SQL Server hiện có và vai trò ACADEMIC_MANAGER. Tạo tài khoản thử bằng bootstrap LocalDB của ứng dụng. Không sao chép hồ sơ học sinh. Kiểm thử SQL dùng database riêng `TalentPrepAI_MF1_c28_SQL_Test`.
- Chương trình thử `772a66c2-6113-445d-8856-106090fe693f`, Toán lớp 9 năm 2027, không khai báo quy chế. Tài liệu tải mới `9f2e29ec-030a-4d50-9b0d-725889d8348b`, SHA-256 `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2`. So hàm băm tệp gốc, bản raw trong KB, job và manifest.

## 2. Chẩn đoán và thay đổi

### Số học

Đọc bản xuất `artifacts/deeptutor-export-bk_c28faacd0d-20261226-134307/book-export` ở chế độ chỉ đọc. Job `47975652-597b-4644-b7ca-f4ae372bee85`, sách `bk_c28faacd0d`, revision sách 6, bản thiết kế 1. Dữ liệu block lưu trong academic-flow-history còn nguyên phép chia và hai số 210, 240.

- Trong `backend/src/TPAI.Module.ExamReadiness/Academic/GradeNineMath.cs`, Errors xóa dấu gạch chéo ngược, ngoặc nhọn và khoảng trắng trước khi tìm biểu thức. Với `\frac{5-1}{2}`, biểu thức khớp thành `5-12=2`. Gặp tại blk_0bdf5d0e2a, blk_b3e7262c70, blk_523c7f5470, blk_3ad06659b7 và blk_5377a945eb. Trong quiz blk_f41756970c, sau khi xóa khoảng trắng, dấu phẩy giữa hai phương trình đứng sát chữ số tiếp theo. Điều kiện cuối regex cho phép lùi một chữ số và dừng ở 21.
- GradeNineMath.Arithmetic và TryNumber kiểm tra chuỗi đẳng thức số trước khi xóa ký hiệu, giới hạn độ dài, dùng phép toán số có kiểm soát. LessonQuality.Check giữ sai số học ở BLOCKER và đưa biểu thức không tính được vào REVIEW. Không dùng trình thực thi biểu thức tùy ý. Chạy lại LessonQuality.Review trên 3 bài cũ cho 0 ARITHMETIC thay vì 6. Bốn block có biểu thức chưa hỗ trợ vẫn cần xem xét. Không coi đây là bằng chứng đúng cho toàn bộ bài.

### Độ phủ và quyền sở hữu

Ở sách cũ, 14/14 mục xuất hiện và 16/17 nghĩa vụ đạt vẫn thiếu dạy hệ phương trình. `assign_canonical_owners` đã dùng điểm từ vựng dương dù chương không dạy chủ đề. Ví dụ 4 (worked_example-fb4ba1dced0d, trang 5, blk_3ad06659b7/blk_5377a945eb/blk_e9355e78a8) rơi vào Vi-ét, Bài C (exercise-12a659626545, trang 6, blk_f41756970c) rơi vào hàm số.

Trong `vendor/deeptutor/deeptutor/book/`, source_manifest.py nhận diện chủ đề từ công thức, ví dụ, bài tập và đáp án đi kèm. agents/spine_synthesizer.py chuyển yêu cầu sang cả bản nháp và bước sửa, kiểm tra mục tiêu cùng kỹ năng trước khi xác nhận. coverage_plan.py đối chiếu chương chứa bài và câu hỏi. integrity.py chặn thiếu chủ đề, sai chủ sở hữu, thiếu ví dụ hệ phương trình hoặc quiz bắt buộc. Không cố định số chương. Đây là kiểm tra tất định cho các dạng nhận diện được, vẫn cần đọc nội dung thực tế.

### Rà soát và duyệt

BlueprintApply.Commit đã gọi RequireCoverage và BlueprintReviewPolicy.RequireReady. Các mã CLAIM_EVIDENCE, CLAIM_PROVENANCE, CLAIM_VERIFICATION, COVERAGE_ASSESSMENT và trạng thái taxonomy có đường kiểm tra riêng. Điểm lệch ở BlueprintBook.Merge khi lưu ghi chú chất lượng lại chặn theo toàn bộ trạng thái cũ. BlueprintReviewPolicy.HasQualityBlocker dùng cùng phân loại claim, giữ chặn lỗi thực và claim chưa giải quyết. Ghi chú không thay thế duyệt chương trình, không tạo quyết định người dùng hoặc ID chuẩn. Phần chẩn đoán BlueprintPublicationPolicy từ lượt trước vẫn giữ mã blocker hợp lệ.

## 3. Chạy thật và kiểm thử

- Lượt đầu `18b5419e-e1f8-4834-8f6a-718fb19a88fa` tạo `bk_288968e141`. Đã có hệ phương trình nhưng thiếu phương trình bậc hai và Vi-ét. Ví dụ 3, Bài B nằm dưới hệ phương trình. Dừng bằng API pause khi chưa có trang học thuật hoàn tất. HTTP 500 của compile-page và 503 phía ứng dụng phát sinh khi hủy. Bổ sung kiểm tra đủ các chủ đề, chạy lại trên hai bộ dữ liệu. Xem old-vs-first.json.
- Lượt thứ hai dùng REGENERATE_NEW_VERSION, giữ KB, job `cc6cf3ef-01e5-406c-b295-30e7145f15de`, sách `bk_990b379f74`. Lần xác nhận đề xuất đầu trả 422 vì vòng ch_cc2d732e9a → ch_d2dea1c64a → ch_cc2d732e9a. Sửa thông báo để nêu tên chương và chiều cạnh, tăng giới hạn văn bản nháp đưa vào bước sửa, kiểm định cả bản sửa thứ ba thay vì bỏ qua kết quả cuối. Không tăng số lần gọi sửa tối đa. Tiếp tục cùng job từ BOOK_CREATED.
- Kiểm thử SQL BlueprintCitationSyncTests chạy trên LocalDB riêng. Cả 6 thất bại giống nhau trên bản sửa và khi biên dịch lại module từ HEAD. Ba ca bị chặn bởi nguồn quy chế, hai ca mong 200 nhận 422, một ca thiết lập nhận 409. Không dùng các ca này làm bằng chứng duyệt thành công. Không sửa fixture để bỏ kiểm soát.

## 4. Kết quả cuối trên sách mới

Ngày kiểm tra 26/12/2026. Sách mới `bk_990b379f74`, revision 10, job `cc6cf3ef-01e5-406c-b295-30e7145f15de`, bản thiết kế revision 1. Job đã COMPLETED / CONTENT_RETRIEVED sau khi nhập lại chính job qua API bình thường. DeepTutor có 6 trang gồm 1 giới thiệu và 5 học thuật, 46 block ready, 5 quiz với 16 câu. Không sinh lại toàn sách lần thứ ba.

- Giai đoạn đầu hiển thị COMPILING_PAGES ở bản cũ chỉ phản ánh checkpoint TalentPrep. Bản mới đã hoàn thành thật trước khi nhập.
- DeepTutor hiện TECHNICALLY_COMPILED / NEEDS_REVIEW, academic_blockers rỗng, source_coverage 14/14 và academic_obligations 17/17. Không sửa trực tiếp trạng thái hoặc xóa blocker. Bộ máy tính lại sau khi tạo lại block.
- Nhập 5 bài có domain/topic và objective, 9 skill đề xuất tường minh cùng 11 lần ánh xạ dependency node qua SPINE_COVERS, tổng hiển thị 20. Những node dùng lặp lại ở bài tổng hợp vẫn được giữ theo cơ chế hiện có. Chưa coi 20 là số kỹ năng chuẩn đã phê duyệt.
- Đối chiếu trực tiếp PDF và tính lại các nghiệm, bảng số, tổng/tích, hệ giá vở/bút, giá vé. Đã đọc đáp án, lời giải của cả 16 câu sau sửa. Bài A, B, C gốc giữ đủ dữ kiện và kết quả. Các câu AI_ADDED vẫn UNVERIFIED theo hợp đồng. Chi tiết nằm trong independent.json và questions.json.
- Manifest nguồn DeepTutor có 18/18 trích đoạn khớp khoảng ký tự PDF. Trong 26 tham chiếu chương có 13 khớp vị trí và 13 chỉ có tham chiếu KB, chưa xác minh đủ. Không đổi các tham chiếu đó thành bằng chứng đã xác minh.
- Hình SVG blk_8c57b12450 ban đầu sai tọa độ. Trục x tại y=365, đỉnh đường cong tại y=270, điểm ghi (0;0) tại y=347. FigureGenerator bổ sung dựng hình từ công thức y=ax² và bảng số nguyên đối xứng có thể nhận diện. Tạo lại riêng block qua API, revision 8. Kiểm thử xác nhận đường Bezier đi qua cả năm điểm, đỉnh và gốc trục trùng nhau. Bảy block khác của trang giữ nguyên. Không mở rộng thành hệ dựng đồ thị tổng quát.
- Quiz luyện tập blk_9f8a723307 có câu điền khuyết tự tiết lộ 9. Bổ sung ANSWER_IN_STEM trong quiz_grounding.py và tạo lại riêng quiz, revision 9. Quiz tổng hợp blk_04c12b6843 có lời giải chia cho nghiệm chưa loại trường hợp nghiệm bằng 0. Dùng cơ chế recovery hint có sẵn để tạo lại riêng quiz, revision 10. Đáp án cuối dùng tổng Vi-ét 7-x₁, đọc lại đủ tám câu. Giữ snapshot trước sửa và dấu vết API.
- Kiểm định phát hiện thêm phân số LaTeX chưa quy đổi, dấu phân cách toán và đoạn bảng quy trình bị tách dở thành một phần của Ví dụ 4. source_manifest.norm_match xử lý phân số có tử nguyên tử, giữ dấu và nhóm mẫu số. coverage_plan không coi dấu LaTeX là ngoặc toán học và dừng đúng ở đầu bảng quy trình đã biết. Kiểm thử sai dấu/phép tính vẫn bị chặn.
- GradeNineMath cũng sửa đọc dấu đầu dòng Markdown thành dấu âm. Sau khởi động Backend từ build cuối, summary API không còn ARITHMETIC BLOCKER. Trường Quality đã lưu trong lesson từ lần import trước vẫn có một cảnh báo cũ. math-review.json phân biệt dữ liệu đã lưu và kết quả summary tính lại.

## 5. Kiểm thử và dữ liệu được bảo toàn

| Kiểm tra | Kết quả thực tế |
|---|---|
| Python source first, integrity, spine synthesis, hình, quiz | PASS 111, không skip |
| .NET cuối gồm LessonQuality, BlueprintReviewPolicy, BlueprintPublicationPolicy, NativeDeepTutor, BlueprintTaxonomyResolver, PageRecovery và BlueprintTests | PASS 144, không skip |
| .NET lượt trước gồm SQL tests chưa bật | PASS 147, SKIP 6 |
| 6 SQL BlueprintCitationSyncTests bật LocalDB riêng | FAIL 6 |
| 6 SQL tương ứng với module biên dịch từ HEAD | FAIL 6 giống vị trí và thông báo |
| git diff --check | PASS |
| Tải lại flow qua hai yêu cầu API độc lập | PASS, 5 bài và revision 1 vẫn gắn bk_990b379f74 |
| SQL đọc academic_flows | revision 1, Book bk_990b379f74, ApprovedAt/PublishedAt NULL |
| Không có token, gửi duyệt | 401 |
| Manager duyệt revision 1 | 422, còn mục bắt buộc chưa đối chiếu PDF |
| Manager xuất bản revision 1 | 422, phải duyệt trước |
| Interactive jobs/activities và canonical snapshot | rỗng / 0 |
| UI thật qua Vite 5186 và Chromium đã cài | xem được bước 3, bước 4 và bước 5, ảnh trong ZIP |
| ZIP | kiểm CRC và SHA-256 từng mục trong index khi đóng gói |

Bản xuất cũ chỉ đọc có SHA-256 `56ADE248F1A0F72741B586CC3ECFCD6F74B7BCBC1E00E94788CD542E80037458`, giữ nguyên sau công việc. Hash History của baseline `2F504525-F689-41F9-B93A-77D11CFD1DF1` còn `5C8370D3FEAA4C971D1A8A16C82496B85866C3CC8AFDB844C7208E73D9644583`, trùng quan sát ban đầu. Không commit, push hay triển khai.

## 6. Lỗi còn lại ảnh hưởng nghiệm thu

**Trạng thái NEEDS_FIX.** Sửa số học và kiểm định upstream đã có kết quả, nhưng P1 về duyệt và manifest phía consumer chưa hoàn tất.

1. `BlueprintPublicationPolicy.RequireCoverage` chặn manifest TalentPrep, độc lập với manifest DeepTutor. Trong 14 mục bắt buộc mà consumer nhận diện, có 5 COVERED, 5 MISSING, 3 PARTIAL và 1 TRANSFORMED. `SourceCoverageManifest.BuildFromLines/ClassifyLine/Evaluate` cần xử lý đúng tiêu đề/ghi chú và biểu thức tương đương. Ví dụ `src-6ef40f97eef65ef4` nhận “Bài tập (tự biên soạn)” là EXERCISE, `src-3f6d594ceae4e9a7` nhận “Đáp án kèm lập luận” là ANSWER, `src-d980b521b742a82c` nhận “Kết quả mong đợi khi kiểm thử DeepTutor” là ANSWER. `src-f98fafce210bf79e` chỉ gồm tiêu đề Ví dụ 3. Đáp án A/B/C bị phân loại EXERCISE. Danh sách đầy đủ trong consumer-coverage.json. Chưa sửa hay loại bỏ trực tiếp các item này.
2. `BlueprintFlow.ReviewException` kiểm tra Origin UNVERIFIED và trả 422 trước khi xét SourceReference/SourcePage/SourceExcerpt. Lần thử thật gửi đoạn nguyên văn trang 3 cho blk_4d5795e3f3 vẫn bị từ chối. `BlueprintBook.ClassifyProvenanceOrigin` hiện chỉ cho SOURCE_EXACT khi toàn bộ block khớp nguyên văn, còn diễn giải thành UNVERIFIED. `ClaimsForReview` tính lại origin theo manifest. Cần sửa hợp đồng tiếp nhận và giữ bằng chứng người duyệt có ràng buộc nguồn/nội dung/phiên bản, không biến diễn giải thành machine VERIFIED.
3. Màn rà soát cuối có 33 claim cần đối chiếu, 5 trích dẫn cần quyết định, 13 coverage cần rà soát, 81 cảnh báo chất lượng và 5 taxonomy advisory. Tổng 137 ngoại lệ, 119 quyết định còn yêu cầu. Chưa xác minh toàn bộ các ngoại lệ này. Không thể coi việc nhập thành công hoặc unit tests đạt là đủ để phê duyệt.
4. Đã gọi duyệt/xuất bản thật và lưu phản hồi. Không có phê duyệt hay publication thành công. Interactive Builder không có snapshot đã duyệt nên chưa có bàn giao để nghiệm thu.

## 7. Checklist nghiệm thu khóa 8 mục

| # | Yêu cầu | Kết quả | Bằng chứng |
|---|---|---|---|
| 1 | Domain/topic/skill/objective và quyền sở hữu phù hợp | PASS ở mức bản nháp | taxonomy.json, talentprep/import.json, 5 bài, 9 skill explicit, 20 ánh xạ, mục nguồn đúng chương |
| 2 | Kiến thức đúng, đủ và bám PDF | PARTIAL | independent.json, book.md, 14/14 và 17/17 upstream, còn 33 claim chưa được nghiệm thu đầy đủ |
| 3 | Truy nguồn và không bịa bằng chứng | PARTIAL | source-comparison.json 18/18 span, chapter-anchors.json 13 exact/13 unlocated, giữ trạng thái chưa xác minh |
| 4 | Câu hỏi chấm điểm được kiểm tra phù hợp | PASS cho 16 câu đã đối chiếu | questions.json, independent.json, các ca đúng/sai số học, hai lần sửa quiz riêng block |
| 5 | Không còn blocker học thuật thực | PARTIAL | upstream không blocker, summary 0 BLOCKING nhưng RequireCoverage còn chặn 9 mục, controls.json |
| 6 | Quản lý chỉ xử lý ngoại lệ cần thiết, không mắc lỗi kỹ thuật | FAIL | manager-actions.json 422 dù có đoạn nguồn, review-after.json 119 quyết định, ảnh step-4 |
| 7 | Duyệt và xuất bản qua API + DB | FAIL | controls.json, sql-persistence.txt, ApprovedAt/PublishedAt NULL |
| 8 | Interactive Builder nhận đúng revision đã duyệt | NOT RUN | handoff.json, jobs/activities rỗng, 0 canonical snapshot do chưa qua gate duyệt |

## 8. Bàn giao và việc cần hoàn tất

- Báo cáo này là báo cáo hợp nhất duy nhất. Gói ZIP là **gói bằng chứng nghiệm thu chưa hoàn tất**, không chứng nhận đủ tám tiêu chí.
- Sách mới đầy đủ tại `P:\TalentPrepAI-DeepTutor-Runtime\mf1-c28-test\home\data\user\workspace\book\book_bk_990b379f74`.
- ZIP tại `P:\TelentPrepAI_Test\artifacts\mf1-acceptance-c28\deeptutor-bk_990b379f74-main-flow-1-acceptance.zip`.
- Tiếp tục từ đúng bản nháp hiện tại để sửa consumer manifest và hợp đồng evidence có kiểm thử, rồi chạy tiếp rà soát và duyệt. Chưa cần sinh toàn bộ sách thêm lần nữa. Không yêu cầu người dùng tự ép trạng thái, tự sửa DB hoặc tự duyệt các claim chưa rõ.
