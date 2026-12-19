# Bàn giao đánh giá độc lập · READY_FOR_INDEPENDENT_REVIEW

Mã được xác nhận tại e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8. Checkout chính đã fast-forward từ 19b9a6bb6e47d0b6604d8fc706c4a60f785434c6 tới bc4018dd81283fb5abaa26419e0f694125179b62 trên nhánh codex/deeptutor-page-recovery. Commit bc4018dd81283fb5abaa26419e0f694125179b62 chỉ thêm bốn báo cáo. Base GitHub main 676b5153ee2827b25b4e94f6c4c4b18dcbb7a864. PR [#5](https://github.com/Chau165/TelentPrepAI_Test/pull/5) đang mở ở chế độ draft.

Đề nghị kiểm chứng độc lập và cố gắng bác bỏ từng kết luận. Chưa có đánh giá của người hoặc AI thứ hai. Không tự merge. Cổng dịch vụ thật vẫn BLOCKED.

## Ưu tiên

1. P0 · thử trực tiếp token A/B với danh sách, chi tiết, preview, sửa và retry. Kiểm tra AccessibleAsync, VisibleUnitsAsync và FindOrCreateAsync, bao gồm ID dùng chung, chủ khác nhau, nguồn không thuộc người gọi và bảng flow vắng. Thử cả quản trị viên. Kiểm tra riêng đường đi khi chạy nhiều API.
2. P1 · tạo hai sách cùng tiêu đề, đổi thứ tự trang, phá SnapshotIndex, đổi hash, sửa provenance và xem phiên cũ sau xuất bản mới. Xem BlueprintHistory.Read, SelectBlueprintLessons, MatchesClassic, Merge và SynchronizeLessonCitations. Thử race giữa lưu đánh giá, sửa bài và xuất bản. Xác minh trường hợp neo có vẻ khớp nhưng không đủ chứng cứ.
3. So sánh ChartContract và LessonFigure với đầu vào vượt giới hạn, liên kết, kiểu hỗn hợp và trục không đều. Kiểm tra trực tiếp hành vi bàn phím, tải lại khi lỗi chunk và hiển thị ACCEPTED_UNRESOLVED.
4. Xem lại diff `git diff --stat 676b5153ee2827b25b4e94f6c4c4b18dcbb7a864..e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8` gồm 26 tệp mã/test/CI. Danh mục đường dẫn nằm ở báo cáo triển khai. Xác nhận không đổi cấu hình máy, migration, dữ liệu nguồn hay vendor.

| Mục | Trạng thái | Bằng chứng cần chạy lại |
|---|---|---|
| P0 | FIXED | `ManagerRoutesIsolateJobsDraftsAndReplay`, `ReplayIsScopedToActorAndTarget` |
| P1-A | FIXED | `ChartContract`, `LessonPreview.test.tsx` |
| P1-B | FIXED | `CompactHistoryRestoresOrderedBlocksAndOriginalRevision`, `ExplicitHistoryFailure` |
| P1-C | FIXED | `NeverSubstituteAnotherBookOrPage`, `PartialAndFailedJobsRespectPersistedRevision`, `RequireExactClassicIdentityAndPreserveProvenance`, `SnapshotIsNeverProofOfApproval`, `ManagerRoutesIsolateJobsDraftsAndReplay` |
| P1-D | FIXED | `SqlHttpMockBookFromStageToPublishedAndOriginalJob`, `AiStudioPage.test.tsx`, `LessonPreview.test.tsx` |
| P1-E | FIXED | `AmbiguousEditRequiresFreshReview`, `BlockEditAndReview`, `EditedRevisionRequiresFreshCitationsAndLocksAfterApproval` |
| P1-F | BLOCKED | `SqlHttpMockBookFromStageToPublishedAndOriginalJob`, `SqlServer_Publish_SynchronizesMultiSubjectCitations_IsIdempotent_AndPersistsToSql`, `SqlServer_Publish_RejectsAndRollsBackOnMissingInvalidOrMismatchedLessonIdentity` |
| P2 | FIXED | `App.test.tsx`, `BlueprintPage.test.tsx` |

## Tái lập

Dùng checkout sạch ở head mã. Chạy dotnet restore/build/test Release như ma trận. Nếu thiếu LocalDB, giữ cờ SQL tắt và báo rõ các test bỏ qua. Trong frontend chạy npm ci, npm test ba lần rồi npm run build. Chạy hai tệp pytest như báo cáo validation với môi trường tách biệt. Các bước này không cần tài khoản dịch vụ. Bài SQL cần catalog QA được phê duyệt. Không trỏ test ghi vào kho dùng chung. Mở báo cáo validation để phân biệt mock, browser, tích hợp SQL và nghiệm thu thật.

## Tồn đọng

- LIVE_E2E chưa thực hiện. Kiểm tra danh mục mô hình không chứng minh sinh bài hay embedding thành công.
- Khóa tạo manifest trong một tiến trình. Chưa có bằng chứng loại trừ mọi cuộc đua giữa nhiều tiến trình hay hai worker cùng gọi nhà cung cấp.
- Manifest cũ không có khóa job trong bài Blueprint chỉ đối chiếu được theo hồ sơ, sách, tập trang và lần đầu xuất hiện. Trường hợp thiếu định danh bắt buộc trả rỗng.
- Bản lịch sử luôn chỉ đọc và mang trạng thái DRAFT. Trạng thái lưu thật được xem ở chương trình. Không sửa hồi tố lịch sử hoặc quyết định cũ.
- Bộ dựng biểu đồ từ chối tùy chọn và định dạng ngoài danh sách cho phép. Chưa đánh giá mọi biến thể từ nhà cung cấp.
- Thời gian Vitest phụ thuộc tải máy. Ba lần chạy không bảo đảm hết mọi lỗi thời gian.

GitHub Actions run 50487394933 trên SHA bc4018dd81283fb5abaa26419e0f694125179b62 và run 50492192425 trên SHA 6780c995949e87d8c98e9f85ce73dc56830d2379 đều kết thúc thành công, với cả hai job frontend và backend xanh. Run mới nhất kiểm tra mã nguồn không đổi cùng bộ báo cáo trước lần ghi nhận CI này. Sau lần cập nhật báo cáo, CI sẽ chạy lại trên head mới.

## Tích hợp và kiểm chứng tại checkout chính

- Repo P:/TelentPrepAI_Test, nhánh codex/deeptutor-page-recovery. Trạng thái ban đầu 19b9a6bb6e47d0b6604d8fc706c4a60f785434c6. Sau fast-forward bc4018dd81283fb5abaa26419e0f694125179b62. Nhánh sao lưu codex/backup-pre-deeptutor-stabilization-integration giữ SHA ban đầu.
- Nhánh nguồn codex/deeptutor-stabilization-p0-p2 tại bc4018dd81283fb5abaa26419e0f694125179b62 và nhánh checkout chính cùng nội dung trước khi cập nhật báo cáo. Test backend, frontend và browser được chạy lại từ checkout chính.
- Kết quả mới trên checkout chính là restore PASS, build backend 0 cảnh báo/0 lỗi, backend 139/139, Vitest 54/54, Vite build PASS và browser 4/4. LocalDB CRUD và ReadOnly là hai database QA riêng, mọi ghi DeepTutor đều dùng mock.
- GitHub main chưa bị thay đổi hoặc merge. Dùng PR #5 hiện có, không tạo PR trùng. Sau khi đẩy báo cáo cập nhật, kiểm tra lại head SHA và Actions trên chính SHA đó.
- Các thay đổi có sẵn backend/src/TPAI.Api/appsettings.json, backend/src/.codegraph/ và docs/reports/ được giữ nguyên. Worktree Quality cũng được bảo toàn. Không dọn hay xóa LocalDB QA.
- E2E chấp nhận hệ thống thật vẫn BLOCKED. Chưa xác minh Knowledge, Books và embedding thật. Bản browser sử dụng API tổng hợp, còn test SQL giả lập nhà cung cấp DeepTutor.
