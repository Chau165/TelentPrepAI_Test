# Hợp đồng dữ liệu bất biến `CanonicalLessonSnapshot`

## 1. Nguyên tắc nguồn chân lý (Authoritative Input)

AI Interactive Builder **tuyệt đối không đọc trực tiếp sách DeepTutor thô có thể biến đổi** hoặc ghép chuỗi theo tên hiển thị. Đầu vào duy nhất được phép là **dữ liệu SQL đã được Quản lý học thuật phê duyệt** sau khi `BlueprintApply.Commit(..., publish: false)` commit thành công:

- `dbo.academic_flows` (`Id`, `Revision`, `OwnerId`, `SchoolId`, `TrackId`, `Subject`, `Grade`, `AcademicYear`, `ApprovedAt`)
- `dbo.curriculum_versions` (`Id`, `Code`, `Name`, `VersionNo`, `Status`)
- `dbo.curriculum_units` (`Id`, `CurriculumVersionId`, `SkillId`, `UnitType`, `Title`)
- `dbo.lesson_contents` (`Id`, `CurriculumUnitId`, `SourceMaterialId`, `Title`, `ContentJson`, `VersionNo`, `ApprovalStatus`)
- `dbo.subjects`, `dbo.knowledge_domains`, `dbo.knowledge_topics`, `dbo.skills`

## 2. Cấu trúc `CanonicalLessonSnapshot`

Mỗi bài học đã duyệt sinh ra một bản chụp bất biến lưu trong `dbo.canonical_lesson_snapshots` với khóa duy nhất `(flow_id, lesson_content_id, lesson_content_hash)`:

| Trường | Kiểu | Ý nghĩa & ràng buộc |
|---|---|---|
| `snapshotId` | `Guid` | Định danh bản chụp bất biến |
| `flowId`, `flowRevision` | `Guid`, `int` | Phiên bản hồ sơ Main Flow 1 đã phê duyệt (`>= 1`) |
| `academicOwnerId`, `schoolId`, `examTrackId` | `Guid` | Phạm vi chủ sở hữu, trường học và lộ trình kỳ thi |
| `curriculumVersionId`, `curriculumUnitId`, `lessonContentId`, `lessonVersion` | `Guid`, `int` | Khóa ngoại chuẩn SQL tới bài học |
| `subjectId`, `subjectCode`, `subjectName`, `grade`, `locale` | `Guid`, `string`, `byte` | Môn chuẩn hóa (`MATH`, `ENGLISH`, `LITERATURE`, `PHYSICS`, `CHEMISTRY`, `BIOLOGY`, `HISTORY`, `GEOGRAPHY`) |
| `domainId`, `domainName`, `topicId`, `topicName` | `Guid?`, `string` | Tuyến tính mạch kiến thức – chủ đề |
| `skills[]` | `CanonicalSkillRef[]` | Mảng bắt buộc `>= 1` kỹ năng SQL (`skillId`, `code`, `name`, `learningObjective`) |
| `learningObjectives[]` | `string[]` | Mục tiêu học tập trích từ `ContentJson` và `skills` |
| `citations[]` | `CanonicalCitationRef[]` | Trích dẫn kèm trạng thái (`VERIFIED`, `ACCEPTED_UNRESOLVED`, `UNVERIFIED`) và bằng chứng |
| `provenance` | `CanonicalProvenance` | `deepTutorBookId`, `pageId`, `generationJobId`, `sourceMaterialId`, `sourceFileHash` (SHA-256), `knowledgeBase` |
| `lessonContentHash` | `char(64)` | SHA-256 của payload chuẩn hóa (tiêu đề, nội dung, kỹ năng, trích dẫn, provenance) |
| `taxonomyConfidence` | `enum` | `EXPLICIT_VERIFIED` hoặc `OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION` |
| `requiresSkillConfirmation` | `bool` | `true` khi DeepTutor gốc rơi vào fallback lấy nguyên văn mục tiêu làm tên Skill |

## 3. Quy tắc chống biến mục tiêu tự do thành Canonical Skill âm thầm

Trong `BlueprintBook.PageTaxonomy`: khi DeepTutor native không trả mảng `skills` tách biệt mà chỉ trả `learning_objectives`, hệ thống giữ nguyên câu chữ mục tiêu. `CanonicalLessonAdapter.CreateSnapshot` phát hiện điều này (khi `originalTaxonomy.skills` vắng mặt hoặc tên kỹ năng trùng nguyên văn `learningObjective`):

1. Đặt `taxonomyConfidence = "OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION"` và `requiresSkillConfirmation = true`.
2. `ActivitySpecValidator` gắn cảnh báo `SKILL_CONFIRMATION_REQUIRED` và ép `validationState = "REQUIRES_MANUAL_REVIEW"`.
3. Endpoint duyệt `POST /api/academic/interactive/activities/{id}/approve` **từ chối phê duyệt (HTTP 422)** trừ khi Quản lý học thuật xác nhận tường minh `confirmSkillMapping = true` kèm ghi chú kiểm duyệt.

## 4. Quy tắc từ chối đầu vào & phát hiện nguồn cũ (Stale)

- Từ chối ngay (`InteractiveDomainException`) nếu `FlowApprovedAt == null`, thiếu `Skill` SQL, `ContentJson` rỗng/lỗi JSON, hoặc thiếu `provenance.sha256`.
- Khi `BlueprintFlow.ReviewCitations` hoặc `PATCH /api/academic/lessons/{lessonId}` sửa bài học/trích dẫn sau khi duyệt, post-commit hook gọi `InteractiveOutboxService.MarkActivitiesStaleForLessonAsync` chuyển tất cả hoạt động tương tác phái sinh sang `status = "STALE"`, `isStale = true`, tự động chặn hiển thị ở cổng Học sinh và chặn tái xuất bản cho tới khi được cập nhật/duyệt lại.
