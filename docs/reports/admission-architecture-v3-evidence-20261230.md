# Admission Architecture V3 — Báo cáo bằng chứng nghiệm thu

**Trạng thái:** READY_FOR_UAT · PRIMARY RUNTIME ĐANG CHẠY
**Ngày:** 30/12/2026
**Branch:** `feat/admission-architecture-v3`
**HEAD đã push:** `24f906c` · `fix(admission): reject empty published curriculum resolution`

> Không tìm thấy `IMPLEMENTATION_REPORT_TEMPLATE.md` trong repository tại các đường dẫn đã kiểm tra; báo cáo dùng cấu trúc theo yêu cầu của nhiệm vụ và không tạo báo cáo trùng lặp.

## 1. Xuất bản đa-component với curriculum riêng (P1) — ĐÃ SỬA

**Nguyên nhân gốc đã xác nhận:** `BlueprintApply.Commit` (nhánh `publish`) vẫn giữ guard một curriculum dùng chung (`Cac mon chua cung tro toi chuong trinh hoc duoc chia se`), truy vấn unit chỉ theo curriculum của flow hiện tại và chỉ xuất bản curriculum đó. Guard này mâu thuẫn V3 vì các component khác nhau trong cùng track được dùng curriculum khác nhau.

**Thay đổi tối thiểu:**

- `backend/src/TPAI.Module.ExamReadiness/Academic/BlueprintApply.cs` — `Commit`:
  - Mỗi flow được kiểm tra theo đúng liên kết `ExamTrackComponent` + `ExamComponentCurriculum` của chính nó.
  - Bổ sung kiểm tra component bắt buộc/tùy chọn theo `ExamTrackComponent.IsRequired`: thiếu hồ sơ cho component bắt buộc thì chặn xuất bản; flow tùy chọn chưa duyệt/không phải flow hiện tại thì loại khỏi đợt xuất bản thay vì chặn toàn bộ.
  - Nhóm các bài học theo curriculum của từng flow; unit phải thuộc đúng curriculum của component tương ứng; đồng bộ trích dẫn theo đúng lesson/curriculum.
  - Xuất bản mọi curriculum DRAFT thuộc đợt gồm các flow được đưa vào xuất bản; RuleSet chỉ chuyển PUBLISHED khi đang DRAFT.
- Giữ nguyên toàn bộ kiểm tra claim, trích dẫn, độ phủ nguồn, xử lý ngoại lệ và rollback của transaction.

**Bằng chứng:** Test SQL `SqlServer_Publish_SynchronizesMultiSubjectCitations_IsIdempotent_AndPersistsToSql` trên clone LocalDB PASS; test khẳng định hai flow dùng component và curriculum khác nhau nhưng cùng xuất bản thành công, cả hai curriculum đều PUBLISHED. Test rollback `SqlServer_Publish_RejectsAndRollsBackOnMissingInvalidOrMismatchedLessonIdentity` PASS.

## 2. Tái sử dụng curriculum qua nhiều trường/track (P1) — ĐÃ SỬA, CHỜ UAT

**Hành vi đã xác minh:** Liên kết component–curriculum và offering dùng chung đã đúng. Rủi ro còn lại nằm ở approval: `BlueprintApply.Commit` (nhánh duyệt) luôn tạo mới unit/lesson/material, nên duyệt lại cùng nội dung vào cùng curriculum dùng chung có thể tạo bản sao hoặc xung đột khóa chính.

**Thay đổi tối thiểu:** Trong nhánh duyệt, nạp unit/lesson đã tồn tại theo ID bài học; nếu unit đã thuộc curriculum khác, không phải LESSON, không active, hoặc tiêu đề khác thì từ chối. Nếu lesson đã tồn tại đúng trong cùng curriculum thì tái sử dụng unit/lesson/material liên quan thay vì tạo trùng. Kỹ năng của component và cạnh tiên quyết đã có cơ chế chống trùng từ trước và được giữ nguyên.

**Ranh giới tái sử dụng:** Tạo hồ sơ biên soạn mới vẫn yêu cầu curriculum DRAFT. Curriculum đã PUBLISHED được tái sử dụng qua liên kết component–curriculum/offering hiện có và qua quyền truy cập học sinh; không sửa nội dung đã xuất bản tại Main Flow 1B. Muốn biên soạn tiếp phải dùng phiên bản curriculum DRAFT mới.

**Bằng chứng:** Test tuần tự `SqlServer_SequentialPublication_ReusesPublishedCommonCurriculaAcrossTracksAndSchools` và test required/optional đều PASS trong lần chạy acceptance gần nhất trước khi LocalDB bị mất file vật lý. Nhóm test publication/rollback hiện có cũng PASS trong lần chạy đó. Không gọi DeepTutor để sinh nội dung và không sinh sách mới.

## 3. Vòng đời RuleSet/curriculum (P1) — ĐÃ SỬA CHẶN CHẶN LƯU LƯỢNG

**Nguyên nhân gốc đã xác nhận:** `BlueprintFlow.Create` và `BlueprintApply.Commit` bắt buộc RuleSet ở trạng thái DRAFT, nên không thể mở hồ sơ biên soạn từ cấu hình tuyển sinh đã xuất bản dù thao tác này chỉ *dùng* cấu hình chứ không sửa nó.

**Thay đổi tối thiểu:**

- `BlueprintFlow.Create`: chấp nhận RuleSet `DRAFT` hoặc `PUBLISHED` để mở hồ sơ; vẫn yêu cầu curriculum biên soạn ở trạng thái DRAFT và báo lỗi rõ ràng khi dùng curriculum đã xuất bản để biên soạn thêm.
- `BlueprintApply.Commit`: cho phép duyệt/xuất bản khi RuleSet đã PUBLISHED; khi xuất bản, RuleSet chỉ được chuyển trạng thái nếu đang DRAFT. Mọi đường sửa cấu hình đã xuất bản (thêm track, gắn component vào track đã xuất bản, gắn thêm curriculum cho component thuộc RuleSet đã xuất bản, gắn kỹ năng dùng chung) vẫn bị chặn như trước.

**Bằng chứng API trên clone:** Sau khi xuất bản hai RuleSet, ba thao tác sửa cấu hình đều trả `409`; gắn Toán chung vào track nháp mới thành công với trọng số riêng; tạo Main Flow 1B từ track đã xuất bản thành công.

## 4. Hoàn thiện Academic Manager UI (P1) — ĐÃ BỔ SUNG

**Khoảng trống đã xác nhận:** Form tạo component chưa gửi/loại kỳ thi, phạm vi và cơ quan ra đề, phiên bản kỳ thi, thứ tự và thuộc tính bắt buộc trong track.

**Thay đổi:**

- `frontend/src/features/exams/ExamsPage.tsx`: thêm các trường canonical trên; payload gửi đầy đủ `examType`, `authorityScope`, `authorityName`, `examVersion`, `displayOrder`, `isRequired`; hàng component hiển thị môn học, loại kỳ thi, cơ quan/phạm vi, phiên bản, trọng số/thứ tự/bắt buộc.
- `frontend/src/features/blueprint/Setup.tsx`: nhãn track kèm năm/trạng thái RuleSet; nhãn component kèm loại, hệ số và bắt buộc/tùy chọn; curriculum đã xuất bản bị vô hiệu hóa ở bộ chọn biên soạn kèm ghi chú tái sử dụng.
- Giữ nguyên các màn hình hiện có; không thêm màn hình mới.

**Bằng chứng trình duyệt:** Đã mở form tạo component và tạo thành công `UI-COMP-1` (Toán UI, COMMON, SỞ GDĐT UI, v1) trong track nháp trên clone.

## 5. Đề thi cũ theo component (P1) — BACKEND GIỮ NGUYÊN, UI BỔ SUNG TỐI THIỂU

**Đã có từ trước:** API `GET/POST /api/academic/components/{id}/historical-papers` dùng `ComponentId`, không có `OfferingId`, kiểm tra trùng theo năm/mã đợt/mã đề.

**Thay đổi:** Thêm type/API/hook (`PastExamPaper`) và mục “Đề thi cũ của component” ngay trong chi tiết component hiện có: liệt kê đề, đăng ký đề mới với năm, mã đề/đợt, học liệu nguồn đã liên kết (nếu có) và trích dẫn.

**Bằng chứng:** Qua API, đăng ký một đề rồi đăng lại cùng danh tính bị `409`, danh sách theo component có đúng một bản ghi. Trên trình duyệt, đăng ký thêm đề `UITEST1` (2024) thành công và hiển thị cùng danh sách với đề 2025 trước đó. Một bản ghi theo component được dùng chung qua mọi track/offering hợp lệ chứa component đó.

## 6. Phân quyền Interactive theo track (P1) — GIỮ NGUYÊN, ĐÃ KIỂM CHỨNG

**Kết quả truy vết:** `SqlSourcePublicationGate.IsStudentAuthorizedForTrackAsync` join đúng `ExamTrackComponents` → `ExamComponentCurricula` theo curriculum được yêu cầu, có kiểm tra active ở track/link/curriculum. Không phát hiện hồi quy cần sửa production code.

**Bằng chứng SQL (`AdmissionArchitectureV3Tests.SqlServer_RepresentativeDataset_...`):** học sinh thuộc track Vật lí chuyên được truy cập trực tiếp track của mình; được truy cập curriculum Toán chung/Ngữ văn chung dùng chung; bị từ chối curriculum Toán chuyên không liên quan; bị từ chối khi liên kết Tiếng Anh bị đặt inactive và được phép lại khi kích hoạt lại.

## 7. Dataset nghiệm thu đại diện trên dữ liệu thật

Clone LocalDB riêng `TalentPrepAI_V3Acceptance_Test` được tạo từ backup trước V3 và áp migration 007 chỉ trên clone. Dataset API dùng hậu tố `0e0ae478` gồm Trường A/B, track Chuyên Toán/Chuyên Vật lí, đúng 5 component canonical (Toán/Ngữ văn/Tiếng Anh chung, Toán chuyên, Vật lí chuyên), mỗi component một curriculum riêng, hệ số riêng theo track (ví dụ Toán chung: 1 ở track Toán, 1.5 ở track Vật lí, 3 ở track nháp dùng lại), offering cho cả hai trường.

Đã chứng minh: dùng chung component giữa nhiều track/offering; hệ số độc lập; mỗi component dùng curriculum riêng; approval/publication đa-curriculum thành công (test SQL); nội dung dùng chung không nhân đôi khi xuất bản lặp lại; đề cũ dùng chung không trùng bản ghi; liên kết trùng bị DB từ chối; cấu hình đã xuất bản không sửa được qua các đường trái phép; quyền học sinh đúng phạm vi.

## 8. An toàn dữ liệu và migration

- Không sửa migration 007 đã áp dụng; không cần migration mới vì các correction không đổi schema.
- Không seed dữ liệu nghiệm thu vào owner DB `TalentPrepAI_Review_3NF`.
- Kiểm tra lại owner DB: journal vẫn có `007_admission_architecture_v3.sql` (2026-12-30 10:31:06), `school_directory_profiles` và cột legacy không tồn tại, các bảng V3 và danh mục tuyển sinh vẫn 0 dòng. Backend đã sửa khởi động được với owner DB (`/health` ok, `/ready` connected) rồi được dừng.

## 9. Nghiệm thu trình duyệt bằng Chrome DevTools MCP — bằng chứng lịch sử

Đã build lại backend/frontend PASS. Backend/frontend tạm đã được khởi động lại trên 5102/5174, nhưng không đạt readiness vì acceptance clone còn metadata database trong LocalDB nhưng mất các file vật lý `TalentPrepAI_V3Acceptance_Test.mdf/.ldf` dưới thư mục tạm được dùng cho clone. DeepTutor launcher đã được yêu cầu chạy nền, không gọi capability generation.

Trên trình duyệt đã xác minh: cấu hình RuleSet/track đã xuất bản; tạo component canonical mới; hiển thị component dùng lại với hệ số riêng; đăng ký đề cũ; chọn Trường B + track Vật lí đã xuất bản + Toán chung + curriculum DRAFT và tạo thành công hồ sơ Main Flow 1B (POST `/api/academic/flow/` trả 200, mở ở bước Tài liệu). Console chỉ có lỗi websocket HMR của Vite tạm do lệch host localhost/127.0.0.1, không có lỗi ứng dụng. Việc duyệt/xuất bản thực tế được chứng minh bằng test SQL trên clone, không phát sinh nội dung owner thật.

## 10. Kiểm thử và CI — bằng chứng lịch sử

- Backend build (API): PASS; runtime readiness hiện BLOCKED bởi acceptance clone mất file vật lý.
- V3 + Blueprint SQL trên clone: `AdmissionArchitectureV3Tests` 4/4 PASS; xuất bản đa môn PASS; rollback PASS; Setup thiếu quy chế PASS; mock book từ stage đến publish PASS.
- Toàn bộ backend Debug: 534 passed, 17 skipped (opt-in SQL), 0 failed.
- Backend Release tương đương CI: 534 passed, 17 skipped, 0 failed.
- Frontend: build PASS; toàn bộ test 15 files/152 tests PASS.
- Lượt correction hiện tại: regression `Published_curriculum_resolution_returns_null_without_exactly_one_eligible_candidate` PASS; backend API build PASS; frontend production build PASS.
- GitHub Actions: workflow chỉ kích hoạt khi push `main` hoặc mở PR vào `main`; API cho thấy 0 run trên branch này. Commit correction đã push lên branch hiện tại nhưng chưa có CI run; không kết luận PASS từ test local.

## 11. Sử dụng AI bên ngoài — bằng chứng lịch sử và lượt correction hiện tại

Không gọi DeepTutor hoặc LLM mới trong lượt này; không sinh lại sách; mọi kiểm chứng dùng fixture tất định, SQL thật trên clone và API/browser cục bộ.

## 12. Xác minh primary runtime hiện tại và bàn giao UAT

### Runtime identity

- TalentPrep backend thật đang chạy tại `http://127.0.0.1:8080`; `/health` và `/ready` đều HTTP 200.
- Frontend thật đang chạy tại `http://127.0.0.1:5173`; proxy `/api` trỏ vào backend thật.
- `DB_NAME()` qua connection hiệu lực trả `TalentPrepAI_Review_3NF`.
- `dbo.TPAI_SqlServerSchemaVersions` có migration 003, 004, 005, 006 và `007_admission_architecture_v3.sql` (áp dụng 2026-12-30 10:31:06). Không cần migration mới cho correction này.
- DeepTutor thật đang chạy tại `http://127.0.0.1:8001` bằng runtime home hiện hữu; `/health/ready`, `/api/knowledge-bases/health` và `/api/books/health` đều HTTP 200. Knowledge Base hiện hữu được giữ nguyên.
- 9Router thật tại `http://127.0.0.1:20128/v1` trả 168 model; alias `gpt-6.0-luna_9Router` hiện diện.
- Ollama thật tại `http://127.0.0.1:11434/api/embed` trả embedding `768` chiều với model `nomic-embed-text:tpai-512`.
- Primary DB có `0` academic flow và không có generation job đang chờ; không seed dữ liệu, không gọi generation/verifier mới, không tạo sách.

### Authenticated browser checks

- Chrome DevTools MCP mở `http://127.0.0.1:5173/academic`; tài khoản Academic Manager hiện hữu đăng nhập thành công, `POST /api/academic/auth/login` HTTP 200.
- Sau đăng nhập, các GET `/api/academic/tracks`, `/rulesets`, `/subjects`, `/flow/` đều HTTP 200 và trả `[]`, phù hợp với dữ liệu primary hiện tại.
- UI hiển thị đúng track/component/curriculum không khả dụng và nút tiếp tục bị vô hiệu hóa; không quảng cáo readiness khi thiếu cấu hình.
- Reload trang giữ phiên đăng nhập và cùng trạng thái dữ liệu rỗng.
- Không thể thực hiện selection/Main Flow 1B/review/publication trên owner data vì không có RuleSet, track, component, curriculum hoặc flow đại diện. Đây là giới hạn dữ liệu, không phải lỗi runtime; owner có thể dùng scenario lịch sử ở mục 7 sau khi có dữ liệu đã phê duyệt.
- Console chỉ ghi nhận `favicon.ico` HTTP 404; không có lỗi ứng dụng trong các flow đã kiểm tra.

### Handoff and safety

- Runtime được để chạy cho owner UAT trên các URL ở trên.
- Không lặp lại destructive SQL harness trên primary DB; bằng chứng SQL lịch sử trên acceptance clone được giữ ở các mục trước và được đánh dấu lịch sử.
- Không áp dụng migration, không tạo backup mới vì không có schema change cần thiết; migration journal/schema đã được kiểm tra read-only.
- Authentication đã thành công; không bootstrap user, reset mật khẩu hoặc in credential.
- GitHub Actions không có run cho branch này vì workflow chỉ trigger `main`/PR vào `main`; commit đã push nhưng CI chưa được trigger.

## 13. Giới hạn còn lại

- Chưa chạy live generation qua DeepTutor trong lượt này (không cần cho các khẳng định ở trên và không được tự ý phát sinh sách mới).
- Remote CI chỉ chạy khi owner cho phép push/PR theo trigger hiện tại của workflow.
- Không có dataset admission đại diện trên primary DB để hoàn tất các bước selection/Main Flow 1B/review/publication; không tự tạo clone hoặc seed dữ liệu để thay thế bằng chứng này.

## Kết luận

Các P1 đã xác nhận đã được sửa hoặc kiểm chứng giữ nguyên như trên. Correction đã build PASS, regression an toàn PASS, primary runtime đã được xác minh và manager đã đăng nhập thành công. Trạng thái **READY_FOR_UAT**; các kiểm tra nghiệp vụ sâu hơn cần dataset admission đại diện trong owner DB và không được tự ý seed trong lượt này.
