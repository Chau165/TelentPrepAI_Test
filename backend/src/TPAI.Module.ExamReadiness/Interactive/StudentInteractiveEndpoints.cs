using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;

namespace TPAI.Module.ExamReadiness.Interactive;

public static class StudentInteractiveEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapStudentInteractiveEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/student").WithTags("Student Interactive Runtime");

        group.MapPost("/auth/login", async (
            StudentLoginRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            CancellationToken ct) =>
        {
            var authOptions = http.RequestServices.GetService(typeof(AcademicAuthOptions)) as AcademicAuthOptions ?? new AcademicAuthOptions();
            if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Password))
                return Validation("Email và mật khẩu là bắt buộc.");
            var principal = await principals.AuthenticateStudentAsync(body.Email, body.Password, ct);
            if (principal is null)
                return Error(401, "Thông tin đăng nhập không đúng hoặc tài khoản bị khóa.", "UNAUTHORIZED");
            if (!principal.IsStudent)
                return Error(403, "Tài khoản không có vai trò Học sinh (STUDENT).", "FORBIDDEN");

            var (token, expires) = tokens.Issue(principal.UserId, principal.Email, principal.Roles, TimeSpan.FromHours(Math.Max(1, authOptions.TokenHours)));
            await principals.AuditQuietlyAsync(principal.UserId, "STUDENT_LOGIN", "users", principal.UserId, new { }, ct);
            return Results.Ok(new
            {
                accessToken = token,
                expiresAt = expires,
                user = new { id = principal.UserId, fullName = principal.FullName, roles = principal.Roles }
            });
        });

        group.MapGet("/me", async (HttpContext http, IInteractivePrincipalResolver principals, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;
            // Data minimization: không trả thừa dữ liệu nhạy cảm của học sinh vị thành niên
            return Results.Ok(new { id = principal!.UserId, fullName = principal.FullName, roles = principal.Roles });
        });

        group.MapGet("/programs", async (HttpContext http, IInteractivePrincipalResolver principals,
            SignedTokenService tokens, [Microsoft.AspNetCore.Mvc.FromServices] ExamReadinessDbContext db,
            ISourcePublicationGate gate, Guid? offeringId, Guid? curriculumId, CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            return error ?? await AcademicEndpoints.StudentPrograms(db, gate, principal!.UserId, offeringId, curriculumId, ct);
        });

        group.MapPost("/programs/{offeringId:guid}/select", async (HttpContext http, IInteractivePrincipalResolver principals,
            SignedTokenService tokens, [Microsoft.AspNetCore.Mvc.FromServices] ExamReadinessDbContext db, Guid offeringId, CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error != null) return error;
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var program = (await AcademicEndpoints.PublishedPrograms(db, offeringId, ct)).Find(p => p.Id == offeringId);
            if (program == null) return NotFound("Chương trình");
            await AcademicEndpoints.SelectProgram(db, principal!.UserId, program, ct);
            await tx.CommitAsync(ct);
            return Results.Ok(new { offeringId });
        });

        group.MapGet("/activities", async (
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            string? subjectCode,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;
            if (repo is SqlInteractiveActivityRepository sql && !await sql.IsSchemaAvailableAsync(ct))
                return Error(503, "Cổng hoạt động tương tác chưa sẵn sàng (chưa áp dụng migration 006).", "MIGRATION_REQUIRED");

            var published = await repo.ListActivitiesAsync(new InteractiveActivityFilter(
                SubjectCode: subjectCode,
                PublishedOnly: true), ct);

            var studentAttempts = await repo.ListAttemptsAsync(principal!.UserId, null, ct);
            var attemptsByActivity = studentAttempts.GroupBy(a => a.ActivityId).ToDictionary(g => g.Key, g => g.ToArray());

            var visible = new List<object>();
            foreach (var act in published)
            {
                if (act.ValidationState != ActivityValidationStates.AcademicallyVerified) continue;
                var sourceCheck = await sourceGate.CheckSourcePublishedAsync(act.CurriculumVersionId, act.LessonContentId, ct);
                if (!sourceCheck.AllPassed) continue;
                if (sourceGate is SqlSourcePublicationGate sqlGate &&
                    !await sqlGate.ReleasedForStudents(act.ExamTrackId, act.CurriculumVersionId, ct)) continue;
                if (!await sourceGate.IsStudentAuthorizedForTrackAsync(principal.UserId, act.ExamTrackId, act.CurriculumVersionId, ct))
                    continue;

                var myAttempts = attemptsByActivity.GetValueOrDefault(act.Id, []);
                visible.Add(new
                {
                    act.Id,
                    act.Title,
                    act.SubjectCode,
                    act.SubjectName,
                    act.Grade,
                    act.ActivityType,
                    act.SchemaVersion,
                    act.CurriculumVersionId,
                    act.LessonContentId,
                    act.CurrentVersionNo,
                    act.PublishedAt,
                    attemptCount = myAttempts.Length,
                    bestScore = myAttempts.Length > 0 ? myAttempts.Max(x => x.Score) : (decimal?)null,
                    passed = myAttempts.Any(x => x.IsPassed),
                    lastAttemptAt = myAttempts.FirstOrDefault()?.SubmittedAt
                });
            }
            return Results.Ok(visible);
        });

        group.MapGet("/activities/{id:guid}", async (
            Guid id,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var (activity, version, gateError) = await LoadAuthorizedPublishedActivityAsync(id, principal!.UserId, repo, sourceGate, ct);
            if (gateError is not null) return gateError;

            var myAttempts = await repo.ListAttemptsAsync(principal.UserId, id, ct);
            // PublicSpecJson đã tước sạch toàn bộ đáp án ẩn (answerKey / acceptedSentences / expectedAnnotations...)
            var publicSpec = JsonDocument.Parse(version!.PublicSpecJson).RootElement.Clone();

            return Results.Ok(new
            {
                activity = new
                {
                    activity!.Id,
                    activity.Title,
                    activity.SubjectCode,
                    activity.SubjectName,
                    activity.Grade,
                    activity.ActivityType,
                    activity.SchemaVersion,
                    activity.CurrentVersionNo,
                    activity.PublishedAt
                },
                publicSpec,
                myAttempts = myAttempts.Select(a => new
                {
                    a.Id,
                    a.AttemptNo,
                    a.Score,
                    a.MaxScore,
                    a.IsPassed,
                    a.SubmittedAt,
                    gradingResult = JsonDocument.Parse(a.GradingResultJson).RootElement.Clone()
                })
            });
        });

        group.MapPost("/activities/{id:guid}/sessions", async (
            Guid id,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            ILearningEvidenceRecorder evidenceRecorder,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var (_, _, gateError) = await LoadAuthorizedPublishedActivityAsync(id, principal!.UserId, repo, sourceGate, ct);
            if (gateError is not null) return gateError;

            var sessionId = await evidenceRecorder.StartSessionAsync(principal.UserId, ct);
            return Results.Created($"/api/student/activities/{id}/sessions/{sessionId}", new { sessionId, activityId = id, startedAt = DateTime.UtcNow });
        });

        group.MapPost("/activities/{id:guid}/attempts", async (
            Guid id,
            SubmitAttemptRequest body,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            ILearningEvidenceRecorder evidenceRecorder,
            InteractiveRateLimiter rateLimiter,
            InteractiveBuilderOptions builderOptions,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            if (string.IsNullOrWhiteSpace(body.IdempotencyKey) || body.IdempotencyKey.Trim().Length > 128)
                return Validation("IdempotencyKey là bắt buộc (tối đa 128 ký tự) để chống gửi lặp.");
            var idemKey = body.IdempotencyKey.Trim();

            var (activity, version, gateError) = await LoadAuthorizedPublishedActivityAsync(id, principal!.UserId, repo, sourceGate, ct);
            if (gateError is not null) return gateError;

            // Idempotency / anti-replay check trước khi trừ rate-limit
            var existing = await repo.FindAttemptByIdempotencyAsync(principal.UserId, id, idemKey, ct);
            if (existing is not null)
            {
                return Results.Ok(new
                {
                    attemptId = existing.Id,
                    idempotentReplay = true,
                    existing.AttemptNo,
                    existing.Score,
                    existing.MaxScore,
                    existing.IsPassed,
                    existing.LearningSessionId,
                    existing.SubmittedAt,
                    gradingResult = JsonDocument.Parse(existing.GradingResultJson).RootElement.Clone()
                });
            }

            if (!rateLimiter.TryAcquire(principal.UserId, id, builderOptions.RateLimitAttemptsPerMinute))
                return Error(429, "Bạn nộp bài quá nhanh. Vui lòng xem lại gợi ý và thử lại sau ít giây.", "RATE_LIMITED");

            var fullSpec = JsonSerializer.Deserialize<InteractiveActivitySpec>(version!.SpecJson, JsonOpts)!;
            InteractiveGradingResult graded;
            try
            {
                graded = InteractiveGradingEngine.Grade(fullSpec, body.Payload);
            }
            catch (InteractiveDomainException ex)
            {
                return Validation(ex.Message);
            }

            var skillIds = JsonSerializer.Deserialize<Guid[]>(activity!.SkillIdsJson, JsonOpts) ?? [];
            var recordedEvidence = await evidenceRecorder.RecordAttemptEvidenceAsync(
                principal.UserId,
                body.LearningSessionId,
                skillIds,
                graded.Score,
                graded.MaxScore,
                graded.IsPassed,
                ct);

            var attemptNo = await repo.CountAttemptsAsync(principal.UserId, id, ct) + 1;
            var attempt = await repo.AddAttemptAsync(new InteractiveActivityAttemptEntity
            {
                Id = Guid.NewGuid(),
                IdempotencyKey = idemKey,
                ActivityId = id,
                ActivityVersionNo = version.VersionNo,
                StudentId = principal.UserId,
                LearningSessionId = recordedEvidence.SessionId,
                SkillIdsJson = activity.SkillIdsJson,
                SubmittedPayloadJson = body.Payload.GetRawText(),
                GradingResultJson = JsonSerializer.Serialize(graded, JsonOpts),
                Score = graded.Score,
                MaxScore = graded.MaxScore,
                IsPassed = graded.IsPassed,
                AttemptNo = attemptNo,
                EvidenceRecordIdsJson = JsonSerializer.Serialize(recordedEvidence.EvidenceIds, JsonOpts),
                SubmittedAt = DateTime.UtcNow
            }, ct);

            await principals.AuditQuietlyAsync(principal.UserId, "STUDENT_INTERACTIVE_ATTEMPT", "interactive_activity_attempts", attempt.Id,
                new { activityId = id, attempt.AttemptNo, attempt.IsPassed, attempt.Score }, ct);

            return Results.Ok(new
            {
                attemptId = attempt.Id,
                idempotentReplay = false,
                attempt.AttemptNo,
                attempt.Score,
                attempt.MaxScore,
                attempt.IsPassed,
                attempt.LearningSessionId,
                attempt.SubmittedAt,
                gradingResult = graded
            });
        });

        group.MapGet("/attempts/{attemptId:guid}", async (
            Guid attemptId,
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var myAttempts = await repo.ListAttemptsAsync(principal!.UserId, null, ct);
            var found = myAttempts.FirstOrDefault(a => a.Id == attemptId);
            if (found is null) return NotFound("Lượt làm bài");

            return Results.Ok(new
            {
                found.Id,
                found.ActivityId,
                found.ActivityVersionNo,
                found.AttemptNo,
                found.Score,
                found.MaxScore,
                found.IsPassed,
                found.LearningSessionId,
                found.SubmittedAt,
                gradingResult = JsonDocument.Parse(found.GradingResultJson).RootElement.Clone()
            });
        });

        group.MapGet("/progress", async (
            HttpContext http,
            IInteractivePrincipalResolver principals,
            SignedTokenService tokens,
            IInteractiveActivityRepository repo,
            ILearningEvidenceRecorder evidenceRecorder,
            CancellationToken ct) =>
        {
            var (principal, error) = await RequireStudentAsync(http, principals, tokens, ct);
            if (error is not null) return error;

            var attempts = await repo.ListAttemptsAsync(principal!.UserId, null, ct);
            var masteries = await evidenceRecorder.ListMasteryAsync(principal.UserId, ct);
            var evidences = await evidenceRecorder.ListEvidenceAsync(principal.UserId, ct);

            return Results.Ok(new
            {
                totalAttempts = attempts.Count,
                passedActivities = attempts.Where(a => a.IsPassed).Select(a => a.ActivityId).Distinct().Count(),
                averageScore = attempts.Count > 0 ? Math.Round(attempts.Average(a => a.Score), 2) : 0m,
                masteryRecords = masteries.Select(m => new { m.Id, m.SkillId, m.MasteryScore, m.VerificationStatus, m.ConsecutiveFailures, m.UpdatedAt }),
                recentEvidence = evidences.Take(20).Select(e => new { e.Id, e.SkillId, e.LearningSessionId, e.EvidenceKind, e.ScoreDelta, e.ConfidencePercent, e.RecordedAt }),
                recentAttempts = attempts.Take(20).Select(a => new { a.Id, a.ActivityId, a.AttemptNo, a.Score, a.MaxScore, a.IsPassed, a.SubmittedAt })
            });
        });

        return endpoints;
    }

    private static async Task<(InteractiveActivityEntity? Activity, InteractiveActivityVersionEntity? Version, IResult? Error)>
        LoadAuthorizedPublishedActivityAsync(
            Guid activityId,
            Guid studentId,
            IInteractiveActivityRepository repo,
            ISourcePublicationGate sourceGate,
            CancellationToken ct)
    {
        var activity = await repo.GetActivityAsync(activityId, ct);
        // Tuyệt đối không lộ hoạt động chưa xuất bản, bị gỡ, hoặc nguồn cũ (STALE)
        if (activity is null || activity.Status != "PUBLISHED" || activity.IsStale || activity.ValidationState != ActivityValidationStates.AcademicallyVerified)
            return (null, null, NotFound("Hoạt động tương tác"));

        var sourceCheck = await sourceGate.CheckSourcePublishedAsync(activity.CurriculumVersionId, activity.LessonContentId, ct);
        if (!sourceCheck.AllPassed)
            return (null, null, NotFound("Hoạt động tương tác"));

        if (sourceGate is SqlSourcePublicationGate sqlGate &&
            !await sqlGate.ReleasedForStudents(activity.ExamTrackId, activity.CurriculumVersionId, ct))
            return (null, null, NotFound("Hoạt động tương tác"));
        var trackAllowed = await sourceGate.IsStudentAuthorizedForTrackAsync(studentId, activity.ExamTrackId, activity.CurriculumVersionId, ct);
        if (!trackAllowed)
            return (null, null, Error(403, "Hoạt động này không nằm trong phạm vi trường/lộ trình học của bạn.", "FORBIDDEN_SCOPE"));

        var version = await repo.GetVersionAsync(activityId, activity.CurrentVersionNo, ct);
        if (version is null) return (null, null, NotFound("Phiên bản hoạt động"));

        return (activity, version, null);
    }

    private static async Task<(AcademicPrincipal? Principal, IResult? Error)> RequireStudentAsync(
        HttpContext http, IInteractivePrincipalResolver principals, SignedTokenService tokens, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
        var claims = tokens.Validate(token);
        if (claims is null) return (null, Error(401, "Chưa đăng nhập hoặc token học sinh không hợp lệ/hết hạn.", "UNAUTHORIZED"));
        var principal = await principals.GetPrincipalAsync(claims.UserId, ct);
        if (principal is null) return (null, Error(401, "Tài khoản không còn hiệu lực.", "UNAUTHORIZED"));
        if (!principal.IsStudent) return (null, Error(403, "Chỉ tài khoản có vai trò Học sinh (STUDENT) mới được truy cập.", "FORBIDDEN"));
        return (principal, null);
    }

    public sealed record StudentLoginRequest(string Email, string Password);
    public sealed record SubmitAttemptRequest(string IdempotencyKey, Guid? LearningSessionId, JsonElement Payload);
}
