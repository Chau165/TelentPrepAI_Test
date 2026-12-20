using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;

namespace TPAI.Module.ExamReadiness.Interactive;

public static class AcademicInteractiveEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapAcademicInteractiveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/academic/interactive").WithTags("Academic Interactive Builder");

        group.MapGet("/catalog/subjects", async (HttpContext http, IInteractivePrincipalResolver principals, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var subjects = new[]
            {
                new { subjectCode = "MATH", subjectName = "Toán học", defaultActivityType = ActivityTypeCatalog.QuadraticExplorer, description = "Khảo sát đồ thị hàm số bậc hai và kiểm chứng dự đoán" },
                new { subjectCode = "ENGLISH", subjectName = "Tiếng Anh", defaultActivityType = ActivityTypeCatalog.SentenceBuilder, description = "Ghép câu & ngữ pháp có phản hồi xác định" },
                new { subjectCode = "LITERATURE", subjectName = "Ngữ văn", defaultActivityType = ActivityTypeCatalog.TextAnnotation, description = "Chú giải văn bản, biện pháp tu từ và hướng dẫn theo rubric" },
                new { subjectCode = "PHYSICS", subjectName = "Vật lý", defaultActivityType = ActivityTypeCatalog.MotionExplorer, description = "Thí nghiệm lực, khối lượng, vận tốc theo đơn vị SI" },
                new { subjectCode = "CHEMISTRY", subjectName = "Hóa học", defaultActivityType = ActivityTypeCatalog.EquationBalancer, description = "Cân bằng phương trình bảo toàn nguyên tử tối giản" },
                new { subjectCode = "BIOLOGY", subjectName = "Sinh học", defaultActivityType = ActivityTypeCatalog.AnatomyLabeler, description = "Gán nhãn cấu trúc bào quan & chu trình sinh học" },
                new { subjectCode = "HISTORY", subjectName = "Lịch sử", defaultActivityType = ActivityTypeCatalog.TimelineReconstruction, description = "Tái dựng dòng thời gian có nguồn dẫn chứng & nhân quả" },
                new { subjectCode = "GEOGRAPHY", subjectName = "Địa lý", defaultActivityType = ActivityTypeCatalog.MapRegionExplorer, description = "Khám phá bản đồ vùng khí hậu và so sánh số liệu" }
            };
            return Results.Ok(subjects);
        });

        group.MapGet("/activities", async (
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            Guid? curriculumVersionId,
            Guid? lessonContentId,
            string? subjectCode,
            string? status,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;
            if (await IsSchemaMissingAsync(repo, ct))
                return Error(503, "Chưa áp dụng migration 006 cho bảng Interactive Builder.", "MIGRATION_REQUIRED");

            var list = await repo.ListActivitiesAsync(new InteractiveActivityFilter(
                AcademicOwnerId: principal!.UserId,
                CurriculumVersionId: curriculumVersionId,
                LessonContentId: lessonContentId,
                SubjectCode: subjectCode,
                Status: status), ct);

            return Results.Ok(list.Select(PublicAcademicSummary));
        });

        group.MapGet("/activities/{id:guid}", async (
            Guid id,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;
            if (await IsSchemaMissingAsync(repo, ct))
                return Error(503, "Chưa áp dụng migration 006 cho bảng Interactive Builder.", "MIGRATION_REQUIRED");

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");

            var versions = await repo.ListVersionsAsync(id, ct);
            var reviews = await repo.ListReviewsAsync(id, ct);
            var snapshot = await repo.GetSnapshotAsync(activity.SnapshotId, ct);
            var currentVersion = versions.FirstOrDefault(v => v.VersionNo == activity.CurrentVersionNo);
            var previousVersion = versions.FirstOrDefault(v => v.VersionNo == activity.CurrentVersionNo - 1);

            return Results.Ok(new
            {
                activity = PublicAcademicSummary(activity),
                snapshot,
                currentSpec = currentVersion is null ? (JsonElement?)null : JsonDocument.Parse(currentVersion.SpecJson).RootElement.Clone(),
                previousSpec = previousVersion is null ? (JsonElement?)null : JsonDocument.Parse(previousVersion.SpecJson).RootElement.Clone(),
                validationReport = currentVersion is null ? (JsonElement?)null : JsonDocument.Parse(currentVersion.ValidationReportJson).RootElement.Clone(),
                versions = versions.Select(v => new { v.Id, v.VersionNo, v.JobId, v.ChangeSummary, v.CreatedBy, v.CreatedAt }),
                reviews = reviews.Select(r => new { r.Id, r.VersionNo, r.ReviewerId, r.Decision, r.Note, r.CreatedAt })
            });
        });

        // Academic dry-run preview: NEVER writes attempts, learning sessions, mastery or evidence!
        group.MapPost("/activities/{id:guid}/preview-grade", async (
            Guid id,
            PreviewGradeRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            var version = await repo.GetVersionAsync(id, activity.CurrentVersionNo, ct);
            if (version is null) return NotFound("Phiên bản hoạt động");

            var spec = JsonSerializer.Deserialize<InteractiveActivitySpec>(version.SpecJson, JsonOpts)!;
            try
            {
                var result = InteractiveGradingEngine.Grade(spec, body.Payload);
                return Results.Ok(new
                {
                    dryRun = true,
                    activityId = id,
                    versionNo = version.VersionNo,
                    result.Score,
                    result.MaxScore,
                    result.IsPassed,
                    result.GradingMode,
                    result.Summary,
                    result.FeedbackItems,
                    result.RubricGuidance
                });
            }
            catch (InteractiveDomainException ex)
            {
                return Validation(ex.Message);
            }
        });

        group.MapPut("/activities/{id:guid}/draft", async (
            Guid id,
            EditDraftRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (activity.Status == "PUBLISHED")
                return Conflict("Hoạt động đang PUBLISHED là bất biến. Hãy gỡ xuất bản hoặc tạo phiên bản mới trước khi sửa.");
            if (string.IsNullOrWhiteSpace(body.ChangeSummary) || body.ChangeSummary.Trim().Length > 500)
                return Validation("Vui lòng nhập tóm tắt thay đổi (tối đa 500 ký tự).");

            var snapshot = await repo.GetSnapshotAsync(activity.SnapshotId, ct);
            var editedSpec = body.Spec with
            {
                State = "DRAFT",
                SourceSnapshotId = activity.SnapshotId,
                CurriculumVersionId = activity.CurriculumVersionId,
                LessonContentId = activity.LessonContentId,
                LessonVersion = activity.LessonVersion,
                LessonHash = activity.LessonHash
            };
            var validation = ActivitySpecValidator.Validate(editedSpec, snapshot);
            if (!validation.IsMechanicallyAcceptable)
                return Results.Json(new
                {
                    error = "Bản chỉnh sửa không đạt kiểm định an toàn/học thuật.",
                    code = "SPEC_VALIDATION_BLOCKED",
                    validation
                }, statusCode: 422);

            var nextVersion = activity.CurrentVersionNo + 1;
            var now = DateTime.UtcNow;
            await repo.SaveVersionAsync(new InteractiveActivityVersionEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = activity.Id,
                VersionNo = nextVersion,
                SnapshotId = activity.SnapshotId,
                JobId = null,
                SpecJson = JsonSerializer.Serialize(editedSpec, JsonOpts),
                PublicSpecJson = ActivitySpecValidator.StripHiddenAnswers(editedSpec),
                ValidationReportJson = JsonSerializer.Serialize(validation, JsonOpts),
                ChangeSummary = body.ChangeSummary.Trim(),
                CreatedBy = principal!.UserId,
                CreatedAt = now
            }, ct);

            activity.Title = editedSpec.Instructions.Title;
            activity.CurrentVersionNo = nextVersion;
            activity.Status = "DRAFT";
            activity.ValidationState = validation.State;
            activity.IsStale = false;
            activity.StaleReason = null;
            activity.ApprovedBy = null;
            activity.ApprovedAt = null;
            await repo.SaveActivityAsync(activity, ct);
            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_DRAFT_EDITED", "interactive_activities", id, new { nextVersion }, ct);
            return Results.Ok(new { activity = PublicAcademicSummary(activity), validation });
        });

        group.MapPost("/activities/{id:guid}/submit-review", async (
            Guid id,
            ReviewNoteRequest? body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (activity.Status is not ("DRAFT" or "REJECTED" or "UNPUBLISHED" or "STALE"))
                return Conflict($"Không thể gửi duyệt từ trạng thái {activity.Status}.");
            if (activity.IsStale)
                return Conflict("Hoạt động đang bị đánh dấu nguồn cũ (STALE). Hãy tái sinh hoặc cập nhật bản nháp trước khi gửi duyệt.");

            activity.Status = "IN_REVIEW";
            await repo.SaveActivityAsync(activity, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = id,
                VersionNo = activity.CurrentVersionNo,
                ReviewerId = principal!.UserId,
                Decision = "REQUEST_CHANGES",
                Note = string.IsNullOrWhiteSpace(body?.Note) ? "Gửi vào hàng đợi kiểm duyệt học thuật." : body!.Note!.Trim(),
                CreatedAt = DateTime.UtcNow
            }, ct);
            return Results.Ok(PublicAcademicSummary(activity));
        });

        group.MapPost("/activities/{id:guid}/approve", async (
            Guid id,
            ApproveActivityRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (activity.Status is not ("DRAFT" or "IN_REVIEW"))
                return Conflict($"Không thể phê duyệt hoạt động đang ở trạng thái {activity.Status}.");
            if (activity.IsStale)
                return Conflict("Hoạt động đang ở trạng thái nguồn cũ (STALE); không thể phê duyệt trước khi cập nhật.");
            if (!NonEmpty(body.Note, 2000))
                return Validation("Bắt buộc ghi chú kiểm duyệt học thuật khi phê duyệt.");

            var snapshot = await repo.GetSnapshotAsync(activity.SnapshotId, ct);
            if (snapshot?.RequiresSkillConfirmation == true && !body.ConfirmSkillMapping)
                return Validation("Kỹ năng của bài học xuất phát từ mục tiêu DeepTutor (fallback); Quản lý học thuật bắt buộc xác nhận confirmSkillMapping=true trước khi duyệt.");

            var version = await repo.GetVersionAsync(id, activity.CurrentVersionNo, ct);
            if (version is null) return NotFound("Phiên bản hoạt động");
            var spec = JsonSerializer.Deserialize<InteractiveActivitySpec>(version.SpecJson, JsonOpts)!;
            var check = ActivitySpecValidator.Validate(spec, snapshot);
            if (!check.IsMechanicallyAcceptable)
                return Validation("Hoạt động còn lỗi chặn kiểm định, không thể phê duyệt.");

            var now = DateTime.UtcNow;
            activity.Status = "APPROVED";
            activity.ValidationState = ActivityValidationStates.AcademicallyVerified;
            activity.ApprovedBy = principal!.UserId;
            activity.ApprovedAt = now;
            await repo.SaveActivityAsync(activity, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = id,
                VersionNo = activity.CurrentVersionNo,
                ReviewerId = principal.UserId,
                Decision = "APPROVE",
                Note = body.Note.Trim(),
                EvidenceJson = JsonSerializer.Serialize(new { body.ConfirmSkillMapping, validationState = activity.ValidationState }),
                CreatedAt = now
            }, ct);
            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_APPROVED", "interactive_activities", id, new { activity.CurrentVersionNo, body.ConfirmSkillMapping }, ct);
            return Results.Ok(PublicAcademicSummary(activity));
        });

        group.MapPost("/activities/{id:guid}/reject", async (
            Guid id,
            ReviewNoteRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (!NonEmpty(body.Note, 2000)) return Validation("Cần lý do từ chối rõ ràng.");

            activity.Status = "REJECTED";
            activity.ApprovedBy = null;
            activity.ApprovedAt = null;
            await repo.SaveActivityAsync(activity, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = id,
                VersionNo = activity.CurrentVersionNo,
                ReviewerId = principal!.UserId,
                Decision = "REJECT",
                Note = body.Note!.Trim(),
                CreatedAt = DateTime.UtcNow
            }, ct);
            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_REJECTED", "interactive_activities", id, new { activity.CurrentVersionNo }, ct);
            return Results.Ok(PublicAcademicSummary(activity));
        });

        group.MapPost("/activities/{id:guid}/publish", async (
            Guid id,
            ReviewNoteRequest? body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (activity.Status is not ("APPROVED" or "UNPUBLISHED"))
                return Conflict("Hoạt động phải được Quản lý học thuật phê duyệt (APPROVED) độc lập trước khi xuất bản cho học sinh.");
            if (activity.IsStale)
                return Conflict("Hoạt động bị đánh dấu cũ (STALE) do bài học/trích dẫn nguồn thay đổi. Không thể xuất bản.");
            if (activity.ValidationState != ActivityValidationStates.AcademicallyVerified)
                return Conflict("Hoạt động chưa đạt trạng thái ACADEMICALLY_VERIFIED.");

            var sourceCheck = await sourceGate.CheckSourcePublishedAsync(activity.CurriculumVersionId, activity.LessonContentId, ct);
            if (!sourceCheck.AllPassed)
                return Conflict(sourceCheck.BlockedReason ?? "Cổng xuất bản nguồn (chương trình/bài học/trích dẫn) chưa đạt.");

            var now = DateTime.UtcNow;
            activity.Status = "PUBLISHED";
            activity.PublishedBy = principal!.UserId;
            activity.PublishedAt = now;
            await repo.SaveActivityAsync(activity, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = id,
                VersionNo = activity.CurrentVersionNo,
                ReviewerId = principal.UserId,
                Decision = "PUBLISH",
                Note = string.IsNullOrWhiteSpace(body?.Note) ? "Xuất bản hoạt động tương tác cho học sinh." : body!.Note!.Trim(),
                CreatedAt = now
            }, ct);
            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_PUBLISHED", "interactive_activities", id, new { activity.CurrentVersionNo }, ct);
            return Results.Ok(PublicAcademicSummary(activity));
        });

        group.MapPost("/activities/{id:guid}/unpublish", async (
            Guid id,
            ReviewNoteRequest? body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var activity = await repo.GetActivityAsync(id, ct);
            if (activity is null || activity.AcademicOwnerId != principal!.UserId) return NotFound("Hoạt động tương tác");
            if (activity.Status != "PUBLISHED")
                return Conflict("Chỉ có thể gỡ xuất bản hoạt động đang ở trạng thái PUBLISHED.");

            activity.Status = "UNPUBLISHED";
            await repo.SaveActivityAsync(activity, ct);
            await repo.AddReviewAsync(new InteractiveActivityReviewEntity
            {
                Id = Guid.NewGuid(),
                ActivityId = id,
                VersionNo = activity.CurrentVersionNo,
                ReviewerId = principal!.UserId,
                Decision = "UNPUBLISH",
                Note = string.IsNullOrWhiteSpace(body?.Note) ? "Gỡ xuất bản khỏi cổng học sinh." : body!.Note!.Trim(),
                CreatedAt = DateTime.UtcNow
            }, ct);
            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_UNPUBLISHED", "interactive_activities", id, new { activity.CurrentVersionNo }, ct);
            return Results.Ok(PublicAcademicSummary(activity));
        });

        // ---- Interactive Builder Jobs (outbox visibility, manual regenerate, retry, cancel) ----
        group.MapGet("/jobs", async (
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;
            if (await IsSchemaMissingAsync(repo, ct))
                return Error(503, "Chưa áp dụng migration 006 cho bảng Interactive Builder.", "MIGRATION_REQUIRED");

            var jobs = await repo.ListJobsAsync(principal!.UserId, ct);
            return Results.Ok(jobs.Select(PublicJob));
        });

        group.MapPost("/jobs/regenerate", async (
            RegenerateJobRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            InteractiveOutboxService outbox,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var snapshot = await repo.GetSnapshotAsync(body.SnapshotId, ct);
            if (snapshot is null || snapshot.AcademicOwnerId != principal!.UserId)
                return NotFound("Bản chụp CanonicalLesson");

            var job = await outbox.EnqueueManualRegenerateAsync(snapshot, principal.UserId, ct);
            if (body.RunImmediately == true)
                job = await outbox.ProcessJobAsync(job.Id, ct);

            await principals.AuditQuietlyAsync(principal.UserId, "INTERACTIVE_JOB_REGENERATE", "interactive_generation_jobs", job.Id, new { snapshot.SnapshotId }, ct);
            return Results.Accepted($"/api/academic/interactive/jobs/{job.Id}", PublicJob(job));
        });

        group.MapPost("/jobs/{id:guid}/retry", async (
            Guid id,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            InteractiveOutboxService outbox,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var job = await repo.GetJobAsync(id, ct);
            if (job is null || job.RequestedBy != principal!.UserId) return NotFound("Tác vụ Interactive Builder");
            if (job.Status is "COMPLETED") return Results.Ok(PublicJob(job));

            job.Status = "QUEUED";
            job.AttemptCount = 0;
            job.ErrorCode = null;
            job.ErrorMessage = null;
            job.CompletedAt = null;
            await repo.SaveJobAsync(job, ct);

            var processed = await outbox.ProcessJobAsync(job.Id, ct);
            return Results.Ok(PublicJob(processed));
        });

        group.MapPost("/jobs/{id:guid}/cancel", async (
            Guid id,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            InteractiveOutboxService outbox,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            try
            {
                var job = await outbox.CancelJobAsync(id, principal!.UserId, ct);
                return Results.Ok(PublicJob(job));
            }
            catch (InteractiveDomainException ex) when (ex.Code == "NOT_FOUND") { return NotFound("Tác vụ Interactive Builder"); }
            catch (InteractiveDomainException ex) when (ex.Code == "FORBIDDEN") { return Error(403, ex.Message, "FORBIDDEN"); }
        });

        return endpoints;
    }

    private static async Task<bool> IsSchemaMissingAsync(IInteractiveActivityRepository repo, CancellationToken ct) =>
        repo is SqlInteractiveActivityRepository sql && !await sql.IsSchemaAvailableAsync(ct);

    private static async Task<(AcademicPrincipal? Principal, IResult? Error)> RequireManagerAsync(
        HttpContext http, IInteractivePrincipalResolver principals, SignedTokenService tokens, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
        var claims = tokens.Validate(token);
        if (claims is null) return (null, Error(401, "Chưa đăng nhập hoặc token không hợp lệ/hết hạn.", "UNAUTHORIZED"));
        var principal = await principals.GetPrincipalAsync(claims.UserId, ct);
        if (principal is null) return (null, Error(401, "Tài khoản không còn hiệu lực.", "UNAUTHORIZED"));
        if (!principal.IsAcademicManager) return (null, Error(403, "Vai trò hiện tại không có quyền quản lý học thuật.", "FORBIDDEN"));
        return (principal, null);
    }

    private static object PublicAcademicSummary(InteractiveActivityEntity a) => new
    {
        a.Id,
        a.SnapshotId,
        a.FlowId,
        a.CurriculumVersionId,
        a.LessonContentId,
        a.LessonVersion,
        a.LessonHash,
        a.SubjectId,
        a.SubjectCode,
        a.SubjectName,
        a.Grade,
        a.ActivityType,
        a.SchemaVersion,
        a.Title,
        a.Status,
        a.ValidationState,
        a.CurrentVersionNo,
        a.IsStale,
        a.StaleReason,
        skillIds = JsonSerializer.Deserialize<Guid[]>(a.SkillIdsJson, JsonOpts) ?? [],
        a.ApprovedBy,
        a.ApprovedAt,
        a.PublishedBy,
        a.PublishedAt,
        a.CreatedAt,
        a.UpdatedAt
    };

    private static object PublicJob(InteractiveGenerationJobEntity j) => new
    {
        j.Id,
        j.DeduplicationKey,
        j.SnapshotId,
        j.FlowId,
        j.LessonContentId,
        j.SchemaVersion,
        j.GeneratorVersion,
        j.TriggerKind,
        j.Status,
        j.AttemptCount,
        j.MaxAttempts,
        j.ProviderName,
        j.UsedFallbackTemplate,
        j.PromptTokens,
        j.CompletionTokens,
        j.EstimatedCostUsd,
        j.ErrorCode,
        j.ErrorMessage,
        j.ResultActivityId,
        j.CreatedAt,
        j.StartedAt,
        j.CompletedAt,
        j.UpdatedAt
    };

    public sealed record PreviewGradeRequest(JsonElement Payload);
    public sealed record EditDraftRequest(InteractiveActivitySpec Spec, string ChangeSummary);
    public sealed record ApproveActivityRequest(string Note, bool ConfirmSkillMapping = false);
    public sealed record ReviewNoteRequest(string? Note);
    public sealed record RegenerateJobRequest(Guid SnapshotId, bool? RunImmediately = false);
}
