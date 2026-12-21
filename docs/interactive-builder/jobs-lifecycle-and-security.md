# Vòng đời Outbox/Job, Phân quyền RBAC, Cổng Xuất Bản & Bảo mật

## 1. Ranh giới dịch vụ tách biệt DeepTutor

- **DeepTutor** giữ nguyên vai trò nhà cung cấp tri thức & sách DRAFT trong Main Flow 1; không bao giờ chạy mã tương tác hay kết nối SQL Server của TalentPrep.
- **AI Interactive Builder** là ranh giới dịch vụ/worker độc lập trong `TPAI.Module.ExamReadiness.Interactive`:
  - Có options riêng (`InteractiveBuilderOptions`), hàng đợi bền vững riêng (`dbo.interactive_generation_jobs`), hợp đồng đầu ra riêng (`ActivitySpec v1.0`), trần token/chi phí riêng (`MaxPromptTokens`, `MaxCompletionTokens`, `MaxCostUsdPerJob`), bộ kiểm định riêng (`ActivitySpecValidator`) và cơ chế fallback minh bạch.

## 2. Kích hoạt sau phê duyệt không-rollback (Post-Commit Durable Outbox)

```text
Academic Approve (BlueprintApply.Commit publish=false)
  └─ SQL Transaction COMMIT (LessonContent DRAFT + Skills + CurriculumVersion DRAFT + academic_flows.ApprovedAt)
       └─ Post-commit hook (try/catch cô lập, KHÔNG BAO GIỜ rollback phê duyệt)
            └─ CanonicalLessonAdapter.CreateSnapshot(SQL record)
                 └─ dbo.canonical_lesson_snapshots (immutable)
                 └─ dbo.interactive_generation_jobs (status=QUEUED, UNIQUE deduplication_key)
                      └─ InteractiveBuilderBackgroundService (bounded SemaphoreSlim + lease recovery)
                           ├─ ActivityPlanner -> UNSUPPORTED => job BLOCKED
                           ├─ IInteractiveSpecProvider (retry backoff + cost ceiling)
                           │    ├─ Thành công => ActivitySpecValidator => DRAFT
                           │    └─ Không khả dụng:
                           │         ├─ FallbackToDeterministicTemplate=false => job BLOCKED (trung thực)
                           │         └─ FallbackToDeterministicTemplate=true  => mẫu sư phạm DRAFT + REQUIRES_MANUAL_REVIEW
                           └─ TUYỆT ĐỐI KHÔNG TỰ ĐỘNG PUBLISHED
```

### Khóa chống trùng lặp (Deduplication Key)
```text
SHA256(flowId | lessonContentId | lessonContentHash | schemaVersion | generatorVersion | "AUTO" | manualNonce)
```
- Gửi lặp lại trên cùng bản chụp đã duyệt trả lại đúng job hiện có (`QUEUED`/`RUNNING`/`COMPLETED`), ngăn vòng lặp gọi LLM ngoài kiểm soát.
- Tái sinh thủ công (`MANUAL_REGENERATE`) cấp `manualNonce` mới, tạo `versionNo + 1` ở trạng thái `DRAFT`, luôn xóa dấu `ApprovedAt`/`PublishedAt` cũ để bắt buộc kiểm duyệt lại.

### Phục hồi sau restart & Hủy tác vụ
- `ClaimDueJobsAsync` gán `lease_owner` và `lease_expires_at` trong giao dịch `Serializable`. Nếu tiến trình dừng đột ngột khi đang `RUNNING`, sau khi hết `lease_expires_at` worker mới tự động nhận lại và chạy tiếp theo `AttemptCount <= MaxAttempts`.
- Quản lý học thuật có thể gọi `POST /api/academic/interactive/jobs/{id}/cancel` hoặc `/retry`.

## 3. Năm cổng kiểm soát trước khi Học sinh nhìn thấy hoạt động

Một học sinh chỉ nhìn thấy và làm được một hoạt động tương tác khi **CẢ 5 CỔNG** đều đạt:
1. **Quyền vai trò**: Token hợp lệ + tài khoản `ACTIVE` + có vai trò `STUDENT` (kiểm tra thật qua `users`/`user_roles`/`roles`, không tự tạo role).
2. **Trạng thái hoạt động**: `status == "PUBLISHED"`, `is_stale == false`, `validation_state == "ACADEMICALLY_VERIFIED"`.
3. **Cổng chương trình & bài học nguồn**: `dbo.curriculum_versions.status == "PUBLISHED"` và `dbo.lesson_contents.approval_status == "APPROVED"`.
4. **Cổng trích dẫn**: Mọi trích dẫn trong bài học đã được Quản lý học thuật rà soát (`VERIFIED` hoặc `ACCEPTED_UNRESOLVED`, không có `UNVERIFIED`).
5. **Phạm vi trường/lộ trình**: Kiểm tra chéo `LearnerAdmissionTarget` hiện hành của học sinh với `exam_track_id` / `curriculum_version_id` của hoạt động (`403 FORBIDDEN_SCOPE` nếu khác lộ trình).

## 4. Bảo mật đáp án ẩn, chống gian lận & quyền riêng tư học sinh

- **Tước đáp án ẩn (`ActivitySpecValidator.StripHiddenAnswers`)**: Mọi khóa `answerKey`, `acceptedSentences`, `expectedAnnotations`, `orderedTokenIds`, `orderedEventIds`, `mapping`, `largestAmplitudeRegionId`, `highestRainfallRegionId`, `solutionSteps` bị xóa khỏi `public_spec_json` trước khi trả cho `/api/student/activities/{id}`.
- **Chấm điểm phía máy chủ (`InteractiveGradingEngine`)**: Giới hạn kích thước payload `32 KB`, chặn XSS/script, chấm xác định (và `RUBRIC_GUIDED` cho Ngữ văn).
- **Idempotency & Anti-replay**: Bắt buộc `idempotencyKey` kèm `UNIQUE (student_id, activity_id, idempotency_key)` — gửi trùng trả kết quả cũ (`idempotentReplay: true`), không nhân đôi `EvidenceRecord` hay `MasteryRecord`.
- **Rate limit**: `InteractiveRateLimiter` giới hạn số lượt nộp mỗi phút theo `(studentId, activityId)` (`HTTP 429`).
- **Tách bạch Academic Dry-Run Preview**: `POST /api/academic/interactive/activities/{id}/preview-grade` chỉ chấm trên bộ nhớ và trả `dryRun: true`, **không bao giờ** ghi `interactive_activity_attempts`, `learning_sessions`, `evidence_records`, hay `mastery_records`.
- **Giảm thiểu dữ liệu cho học sinh vị thành niên (Data Minimization)**: `/api/student/me` chỉ trả `id`, `fullName`, `roles` (không trả email/SĐT/dữ liệu bí mật); không lộ `audit_logs`, không lộ phản hồi học sinh khác (`404` trên `/api/student/attempts/{attemptId}` khác chủ sở hữu). Dữ liệu trong `interactive_activity_attempts` tách riêng theo `student_id` để hỗ trợ xóa/opt-out theo yêu cầu phụ huynh (`guardian_consents`) mà không ảnh hưởng dòng lịch sử học liệu công khai.
