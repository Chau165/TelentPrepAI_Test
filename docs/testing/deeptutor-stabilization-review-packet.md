# Bàn giao đánh giá độc lập · READY_FOR_INDEPENDENT_REVIEW

Nhánh `codex/deeptutor-stabilization-p0-p2` · base `676b5153ee2827b25b4e94f6c4c4b18dcbb7a864` · head mã chạy kiểm thử `e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8`.

Commit chứa bốn báo cáo nằm sau head mã. Kiểm tra bằng `git diff --name-only e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8..HEAD`. Chỉ bốn đường dẫn báo cáo được phép khác.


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

Chưa có liên kết artifact CI tại thời điểm đóng gói. Mọi kết quả là cục bộ. Kiểm tra trạng thái GitHub Actions của PR riêng.
