using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;
using System.Globalization;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using TPAI.Module.Learning.Infrastructure;

namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintFlow
{
    public record Setup(string? SchoolId, string Name, string Address, string Province, string Ward, string Level,
        string Exam, short Year, string? Reference, string Subject, byte Grade,
        Guid? TrackId = null, Guid? ComponentId = null, Guid? CurriculumVersionId = null)
    {
        public bool ConfirmSchoolData { get; init; }
    }
    public record Decision(int Revision, decimal MaxScore);
    public record RuleSourceReviewRequest(int Revision, string SourceType, string? Evidence, string Decision, string? Note);
    public record CitationReviewDecision(Guid LessonId, string Text, string Decision, string? Evidence, string? Note);
    public record ClaimReviewDecision(Guid LessonId, string BlockId, string Decision, string? SourceReference,
        string? SourcePage, string? SourceExcerpt, string? Note, bool HumanException = false);
    public record CitationReviewRequest(int Revision, CitationReviewDecision[] Citations, ClaimReviewDecision[]? Claims = null);
    public record ExceptionReviewRequest(int Revision, Guid LessonId, string Kind, string? BlockId, string? CitationText,
        string Decision, string? SourceReference, string? SourcePage, string? SourceExcerpt, string? Evidence, string? Note);
    public record AcademicValidationResumeRequest(int Revision, string? IdempotencyKey = null)
    {
        public bool CoverageOnly { get; init; }
        public bool ClaimOnly { get; init; }
        public bool RepairOnly { get; init; }
        public string[]? BlockIds { get; init; }
    }

    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> AcademicValidationGates = new();

    public static IDisposable AcquireAcademicValidationGates(IEnumerable<Guid> flowIds, CancellationToken ct)
    {
        var acquired = new List<SemaphoreSlim>();
        try
        {
            foreach (var id in flowIds.Distinct().Order())
            {
                var gate = AcademicValidationGates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
                if (!gate.Wait(0, ct))
                    throw new AcademicValidationException("Kiểm định tự động đang chạy. Hãy tải lại sau khi hoàn tất.");
                acquired.Add(gate);
            }
            return new AcademicValidationGateLease(acquired);
        }
        catch
        {
            foreach (var gate in acquired) gate.Release();
            throw;
        }
    }

    private sealed class AcademicValidationGateLease(List<SemaphoreSlim> gates) : IDisposable
    {
        private List<SemaphoreSlim>? held = gates;
        public void Dispose()
        {
            var acquired = Interlocked.Exchange(ref held, null);
            if (acquired is null) return;
            foreach (var gate in acquired) gate.Release();
        }
    }

    public static string AcademicValidationResumeKey(Guid flowId, Guid ownerId, int baseRevision, string? idempotencyKey, string history) =>
        string.IsNullOrWhiteSpace(idempotencyKey)
            ? $"academic-validation:{AcademicAutoValidator.Hash(history)}"
            : $"academic-validation:{flowId:N}:{ownerId:N}:{baseRevision}:{idempotencyKey.Trim()}";

    public static bool AcademicValidationCheckpointMatches(BlueprintLesson[] current, BlueprintLesson[]? checkpoint)
    {
        if (checkpoint is null || checkpoint.Length != current.Length) return false;
        for (var i = 0; i < current.Length; i++)
        {
            var expected = current[i];
            var saved = checkpoint[i];
            if (saved.Id != expected.Id || saved.SourceId != expected.SourceId || saved.Hash != expected.Hash ||
                saved.Book != expected.Book || saved.Page != expected.Page || saved.Blocks.Length != expected.Blocks.Length)
                return false;
            for (var j = 0; j < expected.Blocks.Length; j++)
                if (saved.Blocks[j].Id != expected.Blocks[j].Id ||
                    AcademicAutoValidator.PayloadHash(saved.Blocks[j]) != AcademicAutoValidator.PayloadHash(expected.Blocks[j]))
                    return false;
        }
        return true;
    }

    public static bool TryRecognizePersistedAcademicValidationResume(
        GenerationJobManifest job, int baseRevision, int activeRevision, BlueprintLesson[] current,
        string? activeHistory = null) =>
        job.AcademicValidationBaseRevision == baseRevision && activeRevision == baseRevision + 1 &&
        activeHistory is not null && job.AcademicValidationResultHistoryHash == AcademicAutoValidator.Hash(activeHistory) &&
        AcademicValidationCheckpointMatches(current, job.AcademicValidationCheckpointLessons) &&
        JsonSerializer.Serialize(current) == JsonSerializer.Serialize(job.AcademicValidationCheckpointLessons);

    internal static bool IsReconcilableStaleGenerationValidationStatus(
        GenerationJobManifest job, Guid flowId, Guid ownerId, int activeRevision, BlueprintLesson[] currentLessons)
    {
        if (job.CurriculumVersionId != flowId || job.CreatedBy != ownerId ||
            job.Blueprint is false || job.Status != "COMPLETED" ||
            job.AcademicValidationStatus != "TECHNICAL_PENDING" ||
            job.AcademicValidationBaseRevision is not null || job.AcademicValidationResultRevision is not null ||
            job.BlueprintRevision != activeRevision || currentLessons.Length == 0)
            return false;
        var books = currentLessons.Select(lesson => lesson.Book).Distinct(StringComparer.Ordinal).ToArray();
        return books.Length == 1 && job.ExternalBookId == books[0] &&
            !currentLessons.SelectMany(lesson => lesson.AutomaticValidationDiagnostics).Distinct()
                .Any(BlueprintReviewPolicy.IsTechnicalDiagnostic);
    }

    public static BlueprintLesson[] IncludePendingValidationDiagnostics(
        BlueprintLesson[] current, IEnumerable<GenerationJobManifest> jobs, Guid flowId, Guid ownerId,
        int revision, string history)
    {
        var result = current.ToArray();
        var historyHash = AcademicAutoValidator.Hash(history);
        foreach (var job in jobs)
        {
            if (job.CurriculumVersionId != flowId || job.CreatedBy != ownerId || job.Blueprint != true ||
                job.Status == "COMPLETED" || job.AcademicValidationBaseRevision != revision ||
                job.AcademicValidationHistoryHash != historyHash)
                continue;
            var checkpointMatches = AcademicValidationCheckpointMatches(current, job.AcademicValidationCheckpointLessons);
            var systemPending = job.Status == "RUNNING" ||
                job.Status is "FAILED" or "BLOCKED" && job.AcademicValidationStatus == "INTERRUPTED";
            if (!checkpointMatches && !systemPending) continue;
            for (var i = 0; i < result.Length; i++)
            {
                var diagnostics = result[i].AutomaticValidationDiagnostics.ToHashSet(StringComparer.Ordinal);
                if (checkpointMatches)
                    diagnostics.UnionWith(job.AcademicValidationCheckpointLessons![i].AutomaticValidationDiagnostics);
                if (systemPending)
                {
                    if (i == 0) diagnostics.Add("system: Kiểm định tự động đang chờ hệ thống hoàn tất hoặc tiếp tục.");
                    foreach (var claim in BlueprintBook.ClaimsForReview(current[i]))
                        if (claim.MachineResult != "INCORRECT" && claim.ReviewerDecision != "CONTRADICTED" &&
                            !BlueprintReviewPolicy.IsAutoCheckedClaim(claim))
                            diagnostics.Add($"{claim.BlockId}: Kiểm định tự động đang chờ hệ thống xử lý.");
                }
                result[i] = result[i] with { AutomaticValidationDiagnostics = diagnostics.ToArray() };
            }
        }
        return result;
    }

    public static async Task<bool> Managed(ExamReadinessDbContext db, Guid id, CancellationToken ct)
    {
        // Older installations without 004 have no managed flows.
        if (!await db.Database.SqlQuery<int>($"SELECT ISNULL(OBJECT_ID(N'dbo.academic_flows',N'U'),0) AS Value").AnyAsync(x => x != 0, ct)) return false;
        return await db.Database.SqlQuery<Guid>($"SELECT f.Id AS Value FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id=f.TrackId WHERE f.TrackId={id} OR t.rule_set_id={id} OR f.CurriculumId={id}").AnyAsync(ct);
    }

    private static Guid Actor(HttpContext h) => (Guid)h.Items["academicActor"]!;
    internal static Task<FlowRow?> Load(ExamReadinessDbContext db, Guid actor, Guid id, CancellationToken ct) =>
        db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WHERE OwnerId={actor} AND Id={id}").SingleOrDefaultAsync(ct);

    public static void Map(RouteGroupBuilder group)
    {
        var routes = group.MapGroup("/flow");
        routes.AddEndpointFilter(async (ctx, next) =>
        {
            var h = ctx.HttpContext;
            var auth = h.RequestServices.GetRequiredService<AcademicAuthService>();
            var (principal, error) = await RequireManagerAsync(h, auth, h.RequestServices.GetRequiredService<SignedTokenService>(), h.RequestAborted);
            if (error != null) return error;
            h.Items["academicActor"] = principal!.UserId;
            try { return await next(ctx); }
            catch (AcademicValidationException ex) { return Validation(ex.Message); }
            catch (DeepTutorContractException ex)
            {
                h.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(nameof(BlueprintFlow))
                    .LogWarning("DeepTutor contract failure on {Path}: code={Code} message={Message} diagnostic={Diagnostic}",
                        h.Request.Path.Value, ex.Code, ex.Message, ex.Diagnostic is null ? null : DeepTutorClient.Redact(ex.Diagnostic));
                return Validation($"[{ex.Code}] {ex.Message}");
            }
            catch (Exception ex) when (ex is SqlException or DbUpdateException) { return Conflict("Không lưu được dữ liệu. Kiểm tra migration 004, liên kết và dữ liệu trùng."); }
            catch (DeepTutorUpstreamException ex)
            {
                h.RequestServices.GetService<ILoggerFactory>()?.CreateLogger(nameof(BlueprintFlow))
                    .LogWarning("DeepTutor upstream failure on {Path}: operation={Operation} status={Status} code={Code} detail={Detail}",
                        h.Request.Path.Value, ex.Operation, ex.StatusCode is { } sc ? (int)sc : (int?)null, ex.UpstreamCode, ex.SafeDiagnostic);
                return Error(503, ex.StatusCode is { } statusCode
                    ? $"DeepTutor trả lỗi HTTP {(int)statusCode}{(string.IsNullOrWhiteSpace(ex.Operation) ? "" : $" tại {ex.Operation}")}."
                      + (statusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity
                         && !string.IsNullOrWhiteSpace(ex.SafeDiagnostic)
                          ? $" Chi tiết: {ex.SafeDiagnostic}"
                          : "")
                      + " Thử lại để tiếp tục."
                    : "Dịch vụ DeepTutor chưa sẵn sàng. Thử lại để tiếp tục.");
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or DeepTutorConfigurationException)
            { return Error(503, "Dịch vụ hoặc nguồn tài liệu chưa sẵn sàng. Thử lại để tiếp tục."); }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException or KeyNotFoundException or ArgumentException)
            { return Validation("Dữ liệu không duy nhất hoặc cấu trúc sách không hợp lệ. Kiểm tra nguồn và thử lại."); }
        });
        routes.MapGet("/wards", () => SchoolDirectory.Wards);
        routes.MapGet("/schools", SchoolDirectory.Search);
        routes.MapGet("/places", SchoolDirectory.Places);
        routes.MapPost("/", Create);
        routes.MapGet("/{id:guid}/sources", async (Guid id, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, IAcademicSourceIngestionPort ingestion, CancellationToken ct) =>
        {
            var flow = await Load(db, Actor(h), id, ct);
            if (flow == null) return NotFound("Hồ sơ");
            var sources = (await staging.ListManifestsAsync(ct)).Where(m => m.UploadedBy == Actor(h) && m.FlowId == id).ToList();
            foreach (var m in sources.Where(m => m.Status == "INDEXING" && m.UpstreamUploadConfirmed))
                await AcademicCurriculumEndpoints.RefreshIndexStateAsync(m, staging, ingestion, ct);
            if (flow.ApprovedAt != null)
            {
                foreach (var source in sources.Where(m => m.LearningMaterialId == null))
                {
                    var material = await db.LearningMaterials.SingleOrDefaultAsync(m => m.Id == source.Id, ct);
                    if (material == null) continue;
                    source.LearningMaterialId = material.Id;
                    source.CurriculumUnitId = material.CurriculumUnitId;
                    await staging.SaveAsync(source, ct);
                }
            }
            return Results.Ok(sources.Select(AcademicCurriculumEndpoints.PublicManifest));
        });
        routes.MapDelete("/{id:guid}/sources/{sourceId:guid}", DeleteSource);
        routes.MapGet("/", async (HttpContext h, ExamReadinessDbContext db, CancellationToken ct) =>
            await db.Database.SqlQuery<FlowSummary>($"SELECT TOP 100 f.Id,t.name Exam,s.name School,f.Revision,f.ApprovedAt,f.PublishedAt FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id=f.TrackId JOIN dbo.schools s ON s.id=f.SchoolId WHERE OwnerId={Actor(h)} ORDER BY f.CreatedAt DESC").ToListAsync(ct));
        routes.MapGet("/{id:guid}", async (Guid id, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, CancellationToken ct) =>
        {
            var flow = await Load(db, Actor(h), id, ct);
            if (flow == null) return NotFound("Hồ sơ");
            var track = await db.ExamTracks.SingleAsync(t => t.Id == flow.TrackId, ct);
            var paper = await db.ExamComponents.AsNoTracking().SingleOrDefaultAsync(c => c.Id == flow.ExamComponentId, ct);
            var rule = await db.AdmissionRuleSets.SingleAsync(t => t.Id == track.RuleSetId, ct);
            var school = await db.Schools.SingleAsync(s => s.Id == flow.SchoolId, ct);
            var history = BlueprintHistory.Read(flow.History, flow.Revision);
            var currentLessons = flow.Revision >= 1 && history.Length >= flow.Revision
                ? history[flow.Revision - 1]?.Lessons ?? [] : [];
            var ruleEvidence = new BlueprintRuleSourceEvidence(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear,
                rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence,
                rule.BlueprintSourceDecision, rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt,
                rule.BlueprintSourceReviewNote);
            var reviewLessons = IncludePendingValidationDiagnostics(currentLessons, await staging.ListJobsAsync(ct, requireComplete: true),
                id, Actor(h), flow.Revision, flow.History);
            var review = BlueprintReviewPolicy.Build(reviewLessons, ruleEvidence, school.Name, school.ProvinceCode,
                flow.AcademicYear, staging.ProvenanceV2);
            return Results.Ok(new
            {
                flow.Id, flow.Subject, flow.Grade, trackId = track.Id, ruleSetId = rule.Id,
                paperName = paper?.Name, maxScore = paper?.MaxScore, authority = paper?.AuthorityName,
                academicYear = flow.AcademicYear, flow.Revision, flow.ApprovedAt, flow.PublishedAt,
                school = school.Name, schoolProvince = school.ProvinceCode, exam = track.Name,
                rule.SourceReference, ruleAcademicYear = rule.AcademicYear, rule.ScopeType, rule.ProvinceCode, rule.TargetSchoolName,
                rule.BlueprintSourceType, rule.BlueprintSourceEvidence, rule.BlueprintSourceDecision,
                rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt, rule.BlueprintSourceReviewNote,
                history,
                review
            });
        });
        routes.MapGet("/{id:guid}/sources/{sourceId:guid}/content", async (Guid id, Guid sourceId, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, CancellationToken ct) =>
        {
            var actor = Actor(h);
            var flow = await Load(db, actor, id, ct);
            if (flow == null) return NotFound("Hồ sơ");
            var manifest = await staging.GetAsync(sourceId, ct);
            if (manifest == null || manifest.FlowId != id || manifest.UploadedBy != actor) return NotFound("Tài liệu");
            var path = staging.GetStoredFilePath(manifest);
            if (!File.Exists(path)) return NotFound("Tài liệu");
            var contentType = Path.GetExtension(manifest.OriginalFileName).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                ".txt" => "text/plain; charset=utf-8",
                ".md" => "text/markdown; charset=utf-8",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream"
            };
            return Results.File(path, contentType, manifest.OriginalFileName, enableRangeProcessing: true);
        });
        routes.MapPost("/{id:guid}/revisions", Revise);
        routes.MapPost("/{id:guid}/academic-validation/resume", ResumeValidation);
        routes.MapPost("/{id:guid}/rule-source/review", ReviewRuleSource);
        routes.MapPost("/{id:guid}/citations/review", ReviewCitations);
        routes.MapPost("/{id:guid}/exceptions/review", ReviewException);
        routes.MapPost("/{id:guid}/approve", async (Guid id, Decision body, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct) =>
            await Decide(id, body, false, h, db, staging, auth, ct));
        routes.MapPost("/{id:guid}/publish", async (Guid id, Decision body, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct) =>
            await Decide(id, body, true, h, db, staging, auth, ct));
    }

    public record FlowSummary(Guid Id, string Exam, string School, int Revision, DateTime? ApprovedAt, DateTime? PublishedAt);

    private static async Task<IResult> DeleteSource(Guid id, Guid sourceId, HttpContext h, ExamReadinessDbContext db,
        SourceStagingService staging, AcademicAuthService auth, CancellationToken ct)
    {
        var actor = Actor(h);
        var flow = await Load(db, actor, id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.ApprovedAt != null || flow.PublishedAt != null)
            return Conflict("Hồ sơ đã duyệt hoặc xuất bản, không thể xóa tài liệu.");

        var manifest = await staging.GetAsync(sourceId, ct);
        if (manifest == null || manifest.FlowId != flow.Id || manifest.UploadedBy != actor)
            return NotFound("Tài liệu");
        if (manifest.LearningMaterialId != null ||
            await db.LearningMaterials.AnyAsync(m => m.Id == manifest.Id || m.StorageUri == $"local-staging://{manifest.Id:N}/{manifest.StoredFileName}", ct))
            return Conflict("Tài liệu đã được liên kết vào kho học liệu, không thể xóa.");

        var history = BlueprintHistory.Read(flow.History, flow.Revision);
        if (history.Any(rev => rev?.Lessons?.Any(lesson => lesson.SourceId == sourceId) == true))
            return Conflict("Tài liệu đã được sử dụng trong bản thiết kế, không thể xóa.");

        await staging.DeleteAsync(sourceId, ct);
        await AuditQuietlyAsync(auth, actor, "FLOW_SOURCE_DELETED", "source_staging", sourceId,
            new { FlowId = id, manifest.OriginalFileName, manifest.Status }, ct);
        return Results.Ok(new { id = sourceId, deleted = true });
    }

    private static async Task<IResult> Decide(Guid id, Decision body, bool publish, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct)
    {
        var flow = await Load(db, Actor(h), id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        var interactiveHook = h.RequestServices.GetService<IInteractiveApprovalHook>();
        if (!await BlueprintApply.Commit(db, staging, flow, body.Revision, publish, body.MaxScore, ct, interactiveHook)) return Results.Ok(new { id });
        await AuditQuietlyAsync(auth, Actor(h), publish ? "BLUEPRINT_PUBLISHED" : "BLUEPRINT_APPROVED", "academic_flows", id, new { flow.Revision }, ct);
        return Results.Ok(new { id });
    }

    private static async Task<IResult> Revise(Guid id, BlueprintEdit body, HttpContext h, ExamReadinessDbContext db,
        SourceStagingService staging, IAcademicSourceIngestionPort ingestion, IAcademicContentGenerationPort ai, CancellationToken ct)
    {
        var flow = await Load(db, Actor(h), id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.ApprovedAt != null || flow.PublishedAt != null || flow.Revision != body.Revision) return Conflict("Đã duyệt hoặc có phiên bản mới. Hãy tải lại.");
        var history = BlueprintHistory.Read(flow.History, flow.Revision).ToList();
        var previous = history.LastOrDefault()?.Lessons ?? [];
        if (body.Lessons != null) BlueprintBook.Validate(body.Lessons);
        if (body.Feedback?.Length > 2000) return Validation("Yêu cầu chỉnh sửa tối đa 2.000 ký tự.");
        var lessons = body.Lessons == null ? await BlueprintBook.Generate(flow, previous, body, staging, ingestion, ai, ct,
            h.RequestServices.GetRequiredService<AcademicAutoValidator>()) : BlueprintBook.Merge(previous, body.Lessons, Actor(h), staging.ProvenanceV2, staging.DeterministicDeduplication);
        if (lessons.Sum(x => BlueprintBook.CitationsForReview(x).Length) > 500)
            return Validation("Vượt giới hạn 500 trích dẫn. Hãy chia nhỏ tài liệu.");
        history.Add(new BlueprintRevision(body.Lessons != null ? "Chỉnh sửa thủ công" : body.Target == null ? "Sinh từ tài liệu" : body.Feedback!, lessons));
        var json = BlueprintHistory.Write(history);
        var count = await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET History={json},Revision=Revision+1 WHERE Id={id} AND OwnerId={flow.OwnerId} AND Revision={body.Revision} AND ApprovedAt IS NULL AND PublishedAt IS NULL AND History={flow.History}", ct);
        return count == 1 ? Results.Ok(new { id }) : Conflict("Phiên bản đã thay đổi, hãy tải lại.");
    }

    private static IResult AcademicValidationOutcome(Guid id, GenerationJobManifest job, int revision, int technicalCount, bool replay) =>
        Results.Ok(new
        {
            id,
            revision,
            jobId = job.Id,
            academicValidationStatus = job.AcademicValidationStatus,
            technicalFailureCount = technicalCount,
            idempotentReplay = replay
        });

    private static async Task<IResult> ResumeValidation(Guid id, AcademicValidationResumeRequest body, HttpContext h,
        ExamReadinessDbContext db, SourceStagingService staging, IAcademicContentGenerationPort ai, AcademicAuthService auth,
        NineRouterOptions nineRouter, AcademicValidationPreflightOptions validationPreflight, CancellationToken ct)
    {
        var actor = Actor(h);
        var preflightFailure = AcademicValidationPreflight.ValidateVerifierEndpoint(nineRouter) ??
            AcademicValidationPreflight.ValidateDatabase(db.Database.GetDbConnection().Database, validationPreflight);
        if (preflightFailure is not null) return Conflict(preflightFailure);
        var flow = await Load(db, actor, id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (body.Revision < 1) return Validation("Phiên bản không hợp lệ.");
        if (flow.ApprovedAt != null || flow.PublishedAt != null) return Conflict("Hồ sơ đã duyệt hoặc xuất bản, không thể kiểm định lại.");
        var suppliedKey = body.IdempotencyKey?.Trim();
        if (suppliedKey is { Length: > 80 } || suppliedKey?.Any(char.IsControl) == true)
            return Validation("Mã idempotent không hợp lệ.");
        if ((body.CoverageOnly ? 1 : 0) + (body.ClaimOnly ? 1 : 0) + (body.RepairOnly ? 1 : 0) > 1)
            return Validation("Không thể kết hợp coverageOnly, claimOnly và repairOnly.");
        if (body.BlockIds is { Length: > 0 } && !body.RepairOnly)
            return Validation("blockIds chỉ được phép dùng cùng repairOnly.");
        if (body.BlockIds is { Length: > 20 } ||
            body.BlockIds?.Any(bid => string.IsNullOrWhiteSpace(bid) || bid.Length > 64 || bid.Any(char.IsControl)) == true)
            return Validation("Danh sách blockIds không hợp lệ.");

        var gate = AcademicValidationGates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0, ct))
            return Conflict("Kiểm định tự động đang chạy cho hồ sơ này. Hãy tải lại sau khi hoàn tất.");
        try
        {
            var active = await Load(db, actor, id, ct);
            if (active == null) return NotFound("Hồ sơ");
            if (active.ApprovedAt != null || active.PublishedAt != null)
                return Conflict("Hồ sơ đã duyệt hoặc xuất bản, không thể kiểm định lại.");

            var key = AcademicValidationResumeKey(id, actor, body.Revision, suppliedKey, active.History) +
                (body.CoverageOnly ? ":coverage-only" : body.ClaimOnly ? ":claim-only" : body.RepairOnly ? ":repair-only" : "");
            var existingJobs = await staging.ListJobsAsync(ct, requireComplete: true);
            var priorJob = existingJobs.FirstOrDefault(j =>
                j.CreatedBy == actor &&
                (j.Blueprint == null || j.Blueprint == true) &&
                j.IdempotencyKey == key &&
                j.CurriculumVersionId == id);
            if (priorJob is null)
            {
                if (active.Revision != body.Revision || active.Revision < 1)
                    return Conflict("Phiên bản đã thay đổi. Hãy tải lại.");
                var preHistory = BlueprintHistory.Read(active.History, active.Revision);
                if (preHistory.Length < active.Revision) return Validation("Lịch sử bản thiết kế không hợp lệ.");
                var preLessons = preHistory[^1].Lessons ?? [];
                var track = await db.ExamTracks.SingleAsync(t => t.Id == active.TrackId, ct);
                var rule = await db.AdmissionRuleSets.SingleAsync(t => t.Id == track.RuleSetId, ct);
                var school = await db.Schools.SingleAsync(s => s.Id == active.SchoolId, ct);
                var ruleEvidence = new BlueprintRuleSourceEvidence(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear,
                    rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence,
                    rule.BlueprintSourceDecision, rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt,
                    rule.BlueprintSourceReviewNote);
                var reviewLessons = IncludePendingValidationDiagnostics(preLessons, existingJobs, id, actor, active.Revision, active.History);
                var review = BlueprintReviewPolicy.Build(reviewLessons, ruleEvidence, school.Name, school.ProvinceCode,
                    active.AcademicYear, staging.ProvenanceV2);
                var hasStaleClaimContext = body.ClaimOnly &&
                    h.RequestServices.GetRequiredService<AcademicAutoValidator>().HasStaleClaimContext(preLessons);
                var hasEligibleRepair = body.RepairOnly &&
                    h.RequestServices.GetRequiredService<AcademicAutoValidator>().HasEligibleRepair(preLessons, body.BlockIds);
                if (!review.CanResumeValidation && !hasStaleClaimContext && !hasEligibleRepair)
                {
                    if (review.TechnicalFailures.Length == 0)
                    {
                        var staleGenerationJobs = existingJobs
                            .Where(j => IsReconcilableStaleGenerationValidationStatus(j, id, actor, active.Revision, preLessons))
                            .ToArray();
                        if (staleGenerationJobs.Length == 1)
                        {
                            staleGenerationJobs[0].AcademicValidationStatus = "ATTEMPTED";
                            await staging.SaveJobAsync(staleGenerationJobs[0], CancellationToken.None);
                            return AcademicValidationOutcome(id, staleGenerationJobs[0], active.Revision, 0, replay: true);
                        }
                    }
                    return Conflict(review.ResumeValidationReason ?? "Không còn tác vụ kiểm định tự động hữu ích; các mục còn lại cần Quản lý học thuật quyết định.");
                }
            }
            var job = priorJob ?? await staging.CreateJobAsync(id, actor, key, ct, blueprint: true);
            if (job.CurriculumVersionId != id || job.CreatedBy != actor || job.Blueprint != true)
                return Conflict("Tác vụ kiểm định không khớp hồ sơ.");
            var existing = job.AcademicValidationBaseRevision is not null;
            if (existing && job.AcademicValidationBaseRevision != body.Revision)
                return Conflict("Yêu cầu tiếp tục không khớp phiên bản cơ sở.");
            if (existing && job.Status == "COMPLETED" && job.AcademicValidationResultRevision is int completedRevision)
            {
                var replayTechnical = job.AcademicValidationCheckpointLessons?
                    .SelectMany(l => l.AutomaticValidationDiagnostics).Distinct()
                    .Count(BlueprintReviewPolicy.IsTechnicalDiagnostic) ?? 0;
                return AcademicValidationOutcome(id, job, completedRevision, replayTechnical, replay: true);
            }
            if (existing && active.Revision == body.Revision + 1 && active.Revision >= 1)
            {
                var activeHistory = BlueprintHistory.Read(active.History, active.Revision);
                var activeLessons = activeHistory.Length >= active.Revision ? activeHistory[^1].Lessons ?? [] : [];
                if (TryRecognizePersistedAcademicValidationResume(job, body.Revision, active.Revision, activeLessons, active.History))
                {
                    // The SQL revision was appended, but the process stopped before the
                    // job manifest could record completion. Repair that state idempotently.
                    job.Status = "COMPLETED";
                    job.Stage = "CONTENT_RETRIEVED";
                    job.AcademicValidationResultRevision = active.Revision;
                    job.BlueprintRevision = active.Revision;
                    job.AcademicRecoveryCheckpoint = null;
                    await staging.SaveJobAsync(job, CancellationToken.None);
                    var replayTechnical = job.AcademicValidationCheckpointLessons!
                        .SelectMany(l => l.AutomaticValidationDiagnostics).Distinct()
                        .Count(BlueprintReviewPolicy.IsTechnicalDiagnostic);
                    return AcademicValidationOutcome(id, job, active.Revision, replayTechnical, replay: true);
                }
            }
            if (active.Revision != body.Revision || active.Revision < 1)
                return Conflict("Phiên bản đã thay đổi. Hãy tải lại.");

            var history = BlueprintHistory.Read(active.History, active.Revision).ToList();
            if (history.Count < active.Revision) return Validation("Lịch sử bản thiết kế không hợp lệ.");
            var current = history[^1].Lessons ?? [];
            var historyHash = AcademicAutoValidator.Hash(active.History);
            var starting = existing &&
                job.AcademicValidationHistoryHash == historyHash &&
                AcademicValidationCheckpointMatches(current, job.AcademicValidationCheckpointLessons)
                ? job.AcademicValidationCheckpointLessons!
                : current;
            BlueprintBook.Validate(starting);

            job.Status = "RUNNING";
            job.Stage = "VALIDATING_ACADEMIC";
            job.AcademicValidationStatus = "RUNNING";
            job.AcademicValidationBaseRevision = body.Revision;
            job.AcademicValidationResultRevision = null;
            job.AcademicValidationHistoryHash = historyHash;
            job.AcademicValidationResultHistoryHash = null;
            job.BlueprintRevision = body.Revision + 1;
            job.SourceId = starting.Select(l => l.SourceId).Distinct().ToArray() is { Length: 1 } sourceIds ? sourceIds[0] : null;
            job.SourceHash = starting.Select(l => l.Hash).Distinct().ToArray() is { Length: 1 } sourceHashes ? sourceHashes[0] : null;
            job.ExternalBookId = starting.Select(l => l.Book).Distinct().ToArray() is { Length: 1 } books ? books[0] : null;
            job.KnowledgeBaseName = starting.Select(l => l.Kb).Distinct().ToArray() is { Length: 1 } knowledgeBases ? knowledgeBases[0] : null;
            job.LastError = null;
            job.LastErrorCode = null;
            job.LastOperation = null;
            job.LastHttpStatus = null;
            job.LastFailureKind = null;
            job.PageIds = starting.Select(l => l.Page).Distinct(StringComparer.Ordinal).ToList();
            await staging.SaveJobAsync(job, CancellationToken.None);

            var validator = h.RequestServices.GetRequiredService<AcademicAutoValidator>();
            BlueprintLesson[] validated;
            try
            {
                validated = await validator.ValidateAsync(starting, ct,
                    body.CoverageOnly || body.ClaimOnly ? null : ai, verifyCoverage: !body.ClaimOnly && !body.RepairOnly,
                    checkpoint: async (snapshot, _) =>
                    {
                        job.AcademicValidationCheckpointLessons = snapshot;
                        try { await staging.SaveJobAsync(job, CancellationToken.None); }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
                    },
                    recoveryCheckpoint: job.AcademicRecoveryCheckpoint,
                    mutationCheckpoint: async (intent, _) =>
                    {
                        var previous = job.AcademicRecoveryCheckpoint;
                        job.AcademicRecoveryCheckpoint = intent;
                        try { await staging.SaveJobAsync(job, CancellationToken.None); }
                        catch
                        {
                            job.AcademicRecoveryCheckpoint = previous;
                            throw;
                        }
                    },
                    coverageOnly: body.CoverageOnly, claimOnly: body.ClaimOnly,
                    repairOnly: body.RepairOnly, repairBlockIds: body.BlockIds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Kiểm định đã bị hủy; có thể tiếp tục mà không tải lại PDF.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                return Conflict("Kiểm định đã bị hủy; có thể tiếp tục mà không tải lại PDF.");
            }
            catch (Exception)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Kiểm định bị gián đoạn; có thể tiếp tục mà không tải lại PDF.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                throw;
            }

            if (validated.Sum(x => BlueprintBook.CitationsForReview(x).Length) > 500 ||
                validated.Any(x => BlueprintBook.CitationsForReview(x).Any(c => c.Text.Length > 2000)))
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Vượt giới hạn trích dẫn sau kiểm định.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                return Validation("Vượt giới hạn trích dẫn. Hãy chia nhỏ tài liệu.");
            }
            try { BlueprintBook.Validate(validated); }
            catch (AcademicValidationException)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Kết quả kiểm định không đạt cấu trúc bản thiết kế.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                throw;
            }

            int technicalCount;
            string json;
            try
            {
                technicalCount = validated.SelectMany(l => l.AutomaticValidationDiagnostics).Distinct()
                    .Count(BlueprintReviewPolicy.IsTechnicalDiagnostic);
                history.Add(new BlueprintRevision("Kiểm định học thuật tự động (tiếp tục)", validated));
                json = BlueprintHistory.Write(history);
            }
            catch (Exception ex)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = ex is AcademicValidationException v
                    ? v.Message
                    : "Lỗi lưu kết quả kiểm định; có thể tiếp tục mà không tải lại PDF.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                throw;
            }
            job.AcademicValidationCheckpointLessons = validated;
            job.AcademicValidationStatus = technicalCount > 0 ? "TECHNICAL_PENDING" : "ATTEMPTED";
            job.AcademicValidationResultHistoryHash = AcademicAutoValidator.Hash(json);
            await staging.SaveJobAsync(job, CancellationToken.None);

            var previousTimeout = db.Database.GetCommandTimeout();
            int count;
            try
            {
                db.Database.SetCommandTimeout(120);
                count = await db.Database.ExecuteSqlAsync(
                    $"UPDATE dbo.academic_flows SET History={json},Revision=Revision+1 WHERE Id={id} AND OwnerId={actor} AND Revision={body.Revision} AND ApprovedAt IS NULL AND PublishedAt IS NULL AND DATALENGTH(History)=DATALENGTH({active.History}) AND CONVERT(varbinary(max),History)=CONVERT(varbinary(max),{active.History})", ct);
            }
            catch (Exception)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Lỗi lưu lịch sử kiểm định vào cơ sở dữ liệu; có thể tiếp tục với cùng khóa idempotency.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                throw;
            }
            finally
            {
                db.Database.SetCommandTimeout(previousTimeout);
            }
            if (count != 1)
            {
                job.Status = "FAILED";
                job.AcademicValidationStatus = "INTERRUPTED";
                job.LastError = "Phiên bản đã thay đổi trong lúc kiểm định.";
                await staging.SaveJobAsync(job, CancellationToken.None);
                return Conflict("Phiên bản đã thay đổi, hãy tải lại.");
            }

            job.Status = "COMPLETED";
            job.Stage = "CONTENT_RETRIEVED";
            job.BlueprintRevision = body.Revision + 1;
            job.AcademicValidationResultRevision = body.Revision + 1;
            job.CreatedDraftUnits = validated.Length;
            job.AcademicRecoveryCheckpoint = null;
            await staging.SaveJobAsync(job, CancellationToken.None);
            await AuditQuietlyAsync(auth, actor, "BLUEPRINT_ACADEMIC_VALIDATION_RESUMED", "academic_flows", id,
                new { BaseRevision = body.Revision, ResultRevision = body.Revision + 1, TechnicalFailureCount = technicalCount }, ct);
            return AcademicValidationOutcome(id, job, body.Revision + 1, technicalCount, replay: false);
        }
        finally
        {
            gate.Release();
        }
    }

    private static async Task<IResult> ReviewRuleSource(Guid id, RuleSourceReviewRequest body, HttpContext h,
        ExamReadinessDbContext db, AcademicAuthService auth, CancellationToken ct)
    {
        var actor = Actor(h);
        var flow = await Load(db, actor, id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.PublishedAt != null) return Conflict("Hồ sơ đã xuất bản và không thể thay đổi rà soát nguồn.");
        if (body.Revision != flow.Revision || flow.Revision < 1) return Conflict("Phiên bản đã thay đổi. Hãy tải lại.");

        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var active = await Load(db, actor, id, ct);
        if (active == null || active.PublishedAt != null || active.Revision != body.Revision)
            return Conflict("Phiên bản đã thay đổi hoặc hồ sơ đã xuất bản.");
        var track = await db.ExamTracks.SingleAsync(x => x.Id == flow.TrackId, ct);
        var rule = await db.AdmissionRuleSets.SingleAsync(x => x.Id == track.RuleSetId, ct);
        if (rule.Status != "DRAFT") return Conflict("Quy chế đã công bố, không thể thay đổi căn cứ.");
        var school = await db.Schools.SingleAsync(x => x.Id == flow.SchoolId, ct);
        var now = DateTime.UtcNow;
        var evidence = new BlueprintRuleSourceEvidence(body.SourceType, rule.ScopeType, rule.AcademicYear,
            rule.TargetSchoolName, rule.ProvinceCode, rule.SourceReference, body.Evidence, body.Decision,
            actor, now, body.Note);
        BlueprintPublicationPolicy.ValidateRuleSource(evidence, school.Name, school.ProvinceCode, flow.AcademicYear);

        rule.BlueprintSourceType = body.SourceType;
        rule.BlueprintSourceEvidence = body.Evidence?.Trim();
        rule.BlueprintSourceDecision = body.Decision;
        rule.BlueprintSourceReviewedBy = actor;
        rule.BlueprintSourceReviewedAt = now;
        rule.BlueprintSourceReviewNote = body.Note!.Trim();
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_RULE_SOURCE_REVIEWED", "admission_rule_sets", rule.Id,
            new { body.SourceType, body.Decision, body.Evidence, body.Note, body.Revision }, ct);
        return Results.Ok(new { id, rule.BlueprintSourceType, rule.BlueprintSourceEvidence, rule.BlueprintSourceDecision,
            rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt, rule.BlueprintSourceReviewNote });
    }

    private static async Task<IResult> ReviewCitations(Guid id, CitationReviewRequest body, HttpContext h,
        ExamReadinessDbContext db, AcademicAuthService auth, CancellationToken ct)
    {
        var actor = Actor(h);
        var flow = await Load(db, actor, id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.PublishedAt != null) return Conflict("Hồ sơ đã xuất bản và không thể thay đổi rà soát trích dẫn.");
        if (body.Revision != flow.Revision || flow.Revision < 1) return Conflict("Phiên bản đã thay đổi. Hãy tải lại.");

        var history = BlueprintHistory.Read(flow.History, flow.Revision).ToList();
        if (history.Count < flow.Revision || body.Citations is null || body.Citations.Length > 500 ||
            body.Claims is { Length: > 500 })
            return Validation("Danh sách trích dẫn không hợp lệ.");
        var index = flow.Revision - 1;
        var rows = history[index].Lessons;
        var required = rows.SelectMany(row => BlueprintBook.CitationsForReview(row).Select(c => (row.Id, c.Text))).ToArray();
        var decisions = body.Citations.Select(c => (c.LessonId, c.Text)).ToArray();
        if (decisions.Distinct().Count() != decisions.Length || decisions.Length != required.Length ||
            required.Except(decisions).Any() || decisions.Except(required).Any())
            return Validation("Rà soát phải bao gồm chính xác từng trích dẫn đang hiển thị.");

        // Claims are optional only for backward-compatible citation-only callers;
        // omitting them preserves the persisted claim decisions untouched.
        var reviewClaims = body.Claims is not null;
        var requiredClaims = reviewClaims
            ? rows.SelectMany(row => BlueprintBook.ClaimsForReview(row).Select(claim => (row.Id, claim.BlockId))).ToArray()
            : Array.Empty<(Guid, string)>();
        var claimDecisions = reviewClaims
            ? body.Claims!.Select(claim => (claim.LessonId, claim.BlockId)).ToArray()
            : Array.Empty<(Guid, string)>();
        if (claimDecisions.Distinct().Count() != claimDecisions.Length || claimDecisions.Length != requiredClaims.Length ||
            requiredClaims.Except(claimDecisions).Any() || claimDecisions.Except(requiredClaims).Any())
            return Validation("Rà soát phải bao gồm chính xác từng claim/block đang hiển thị.");

        var byCitation = body.Citations.ToDictionary(c => (c.LessonId, c.Text));
        var byClaim = reviewClaims ? body.Claims!.ToDictionary(c => (c.LessonId, c.BlockId)) : new Dictionary<(Guid, string), ClaimReviewDecision>();
        var now = DateTime.UtcNow;
        var reviewed = rows.Select(row => row with
        {
            CitationReviews = BlueprintBook.CitationsForReview(row).Select(citation =>
            {
                var decision = byCitation[(row.Id, citation.Text)];
                var result = new BlueprintCitationEvidence(citation.Text, decision.Decision, decision.Evidence,
                    actor, now, decision.Note);
                BlueprintPublicationPolicy.ValidateCitation(result);
                return result;
            }).ToArray(),
            ClaimEvidence = !reviewClaims ? BlueprintBook.ClaimsForReview(row) : BlueprintBook.ClaimsForReview(row).Select(claim =>
            {
                var decision = byClaim[(row.Id, claim.BlockId)];
                var verification = BlueprintBook.VerificationStatusForDecision(decision.Decision);
                if (decision.HumanException)
                {
                    if (claim.MachineResult != "NOT_RUN" || decision.Decision != "SUPPORTED" ||
                        claim.Origin == "UNVERIFIED" || string.IsNullOrWhiteSpace(decision.Note))
                        throw new AcademicValidationException("Ngoại lệ cần căn cứ và không được ghi đè kết quả máy.");
                    verification = "HUMAN_EXCEPTION";
                }
                var result = claim with
                {
                    ReviewerDecision = decision.Decision,
                    SourceReference = decision.SourceReference?.Trim(),
                    SourcePage = decision.SourcePage?.Trim(),
                    SourceExcerpt = decision.SourceExcerpt?.Trim(),
                    ReviewedBy = actor,
                    ReviewedAt = now,
                    Note = decision.Note?.Trim(),
                    VerificationStatus = verification,
                    ReviewHistory = [.. claim.ReviewHistory, new ClaimReviewHistory(now, actor, decision.Decision,
                        decision.Note?.Trim(), claim.Origin, verification)]
                };
                BlueprintPublicationPolicy.ValidateClaimReview(result);
                return result;
            }).ToArray()
        }).ToArray();
        reviewed = reviewed.Select(row => row with { Quality = LessonQuality.Review(row) }).ToArray();
        history[index] = history[index] with { Lessons = reviewed };
        var json = BlueprintHistory.Write(history);
        var count = await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET History={json} WHERE Id={id} AND OwnerId={actor} AND Revision={body.Revision} AND PublishedAt IS NULL AND History={flow.History}", ct);
        if (count != 1) return Conflict("Phiên bản đã thay đổi hoặc hồ sơ đã xuất bản. Hãy tải lại.");
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_CITATIONS_REVIEWED", "academic_flows", id,
            new { body.Revision, CitationCount = decisions.Length }, ct);
        if (flow.ApprovedAt != null)
        {
            var hook = h.RequestServices.GetService<IInteractiveApprovalHook>();
            if (hook is not null)
            {
                var unitIds = rows.Select(r => r.Id).ToArray();
                var lessonContentIds = await db.LessonContents.AsNoTracking()
                    .Where(l => unitIds.Contains(l.CurriculumUnitId))
                    .Select(l => l.Id)
                    .ToListAsync(ct);
                if (lessonContentIds.Count > 0)
                    await hook.OnLessonSourceOrCitationsChangedAsync(lessonContentIds, "Trạng thái rà soát trích dẫn nguồn đã thay đổi sau khi duyệt.", CancellationToken.None);
            }
        }
        return Results.Ok(new { id, revision = body.Revision, citationsReviewed = decisions.Length });
    }

    /// <summary>Targeted human decision for one review-by-exception queue item.</summary>
    private static async Task<IResult> ReviewException(Guid id, ExceptionReviewRequest body, HttpContext h,
        ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct)
    {
        var actor = Actor(h);
        var flow = await Load(db, actor, id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.PublishedAt != null) return Conflict("Hồ sơ đã xuất bản và không thể thay đổi rà soát.");
        if (body.Revision != flow.Revision || flow.Revision < 1) return Conflict("Phiên bản đã thay đổi. Hãy tải lại.");
        var decision = (body.Decision ?? "").Trim().ToUpperInvariant();
        if (decision is not ("ACCEPT" or "VERIFY" or "REJECT")) return Validation("Quyết định không hợp lệ.");
        var note = body.Note?.Trim() ?? "";
        var history = BlueprintHistory.Read(flow.History, flow.Revision).ToList();
        if (history.Count < flow.Revision) return Validation("Danh sách bài học không hợp lệ.");
        var index = flow.Revision - 1;
        var rows = history[index].Lessons;
        var lessonPos = Array.FindIndex(rows, r => r.Id == body.LessonId);
        if (lessonPos < 0) return NotFound("Bài học");
        var lesson = rows[lessonPos];
        var now = DateTime.UtcNow;
        BlueprintLesson updated;
        var kind = (body.Kind ?? "").Trim().ToUpperInvariant();

        if (kind == "CLAIM")
        {
            if (string.IsNullOrWhiteSpace(body.BlockId)) return Validation("Thiếu mã khối cần rà soát.");
            var claims = BlueprintBook.ClaimsForReview(lesson);
            var claimPos = Array.FindIndex(claims, c => c.BlockId == body.BlockId);
            if (claimPos < 0) return NotFound("Nội dung cần rà soát");
            var claim = claims[claimPos];
            var report = LessonQuality.Review(lesson, staging.ProvenanceV2);
            var blockIssues = report.Issues.Where(i => i.BlockId == claim.BlockId).ToArray();
            var (category, _) = BlueprintReviewPolicy.ClassifyClaim(claim, blockIssues);
            if (category == BlueprintReviewCategories.Blocking && decision != "REJECT")
                return Validation("Nội dung đang bị chặn không thể chấp nhận bằng ghi chú. Hãy sửa nội dung hoặc yêu cầu tạo lại khối/bài liên quan.");
            BlueprintClaimEvidence result;
            if (decision == "REJECT")
            {
                if (note.Length == 0) return Validation("Trả lại để sửa cần ghi rõ lý do.");
                result = claim with
                {
                    ReviewerDecision = "CONTRADICTED",
                    VerificationStatus = "CONTRADICTED",
                    ReviewedBy = actor, ReviewedAt = now, Note = note,
                    ReviewHistory = [.. claim.ReviewHistory, new ClaimReviewHistory(now, actor, "CONTRADICTED", note, claim.Origin, "CONTRADICTED")]
                };
            }
            else
            {
                if (decision != "ACCEPT") return Validation("Claim chỉ chấp nhận ngoại lệ có căn cứ hoặc trả lại để sửa.");
                var sourceReference = !string.IsNullOrWhiteSpace(body.SourceReference) ? body.SourceReference.Trim()
                    : !string.IsNullOrWhiteSpace(claim.SourceReference) ? claim.SourceReference.Trim() : null;
                var sourcePage = !string.IsNullOrWhiteSpace(body.SourcePage) ? body.SourcePage.Trim()
                    : !string.IsNullOrWhiteSpace(claim.SourcePage) ? claim.SourcePage.Trim() : null;
                var sourceExcerpt = !string.IsNullOrWhiteSpace(body.SourceExcerpt) ? body.SourceExcerpt.Trim()
                    : !string.IsNullOrWhiteSpace(claim.SourceExcerpt) ? claim.SourceExcerpt.Trim() : null;
                if (sourceReference is null || sourcePage is null || sourceExcerpt is null)
                    return Validation("Chấp nhận ngoại lệ cần nguồn, trang hoặc đoạn và đoạn trích bằng chứng.");
                if (note.Length == 0) return Validation("Chấp nhận ngoại lệ chưa xác minh cần ghi rõ lý do.");
                claim = AcademicAutoValidator.AttachHumanEvidence(lesson, claim, sourceReference, sourcePage, sourceExcerpt);
                var pointer = claim.EvidencePointers.FirstOrDefault(p => p.PdfPage is not null);
                if (sourcePage is not null && pointer?.PdfPage is { } pdfPage
                    && !sourcePage.Contains(pdfPage.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    return Validation("Trang đã chọn không khớp trang PDF của bằng chứng đối chiếu hiện có.");
                result = claim with
                {
                    ReviewerDecision = "SUPPORTED",
                    SourceReference = sourceReference,
                    SourcePage = sourcePage,
                    SourceExcerpt = sourceExcerpt,
                    ReviewedBy = actor, ReviewedAt = now, Note = note,
                    VerificationStatus = "HUMAN_EXCEPTION",
                    ReviewHistory = [.. claim.ReviewHistory, new ClaimReviewHistory(now, actor, "SUPPORTED", note, claim.Origin, "HUMAN_EXCEPTION")]
                };
                BlueprintPublicationPolicy.ValidateClaimReview(result);
            }
            var newClaims = claims.ToArray();
            newClaims[claimPos] = result;
            updated = lesson with { ClaimEvidence = newClaims };
        }
        else if (kind == "CITATION")
        {
            if (string.IsNullOrWhiteSpace(body.CitationText)) return Validation("Thiếu trích dẫn cần rà soát.");
            if (decision == "REJECT") return Validation("Trích dẫn không thể bị loại bằng một nút; hãy xác minh, chấp nhận ngoại lệ có lý do, hoặc sửa nội dung liên quan.");
            var citations = BlueprintBook.CitationsForReview(lesson);
            var citationPos = Array.FindIndex(citations, c => string.Equals(c.Text.Trim(), body.CitationText.Trim(), StringComparison.OrdinalIgnoreCase));
            if (citationPos < 0) return NotFound("Trích dẫn");
            var citation = citations[citationPos];
            var (category, _) = BlueprintReviewPolicy.ClassifyCitation(lesson, citation);
            if (category == BlueprintReviewCategories.NonSource)
                return Validation("Chuỗi này không phải tham chiếu nguồn nên không tạo quyết định xác minh giả cho nó.");
            BlueprintCitationEvidence result;
            if (decision == "VERIFY")
            {
                if (string.IsNullOrWhiteSpace(body.Evidence)) return Validation("Xác minh trích dẫn cần bằng chứng đối chiếu.");
                if (note.Length == 0) return Validation("Xác minh trích dẫn cần ghi chú kiểm toán.");
                result = citation with { Status = "VERIFIED", Evidence = body.Evidence.Trim(), ReviewedBy = actor, ReviewedAt = now, Note = note };
            }
            else
            {
                if (note.Length == 0) return Validation("Chấp nhận ngoại lệ chưa xác minh cần ghi rõ lý do.");
                result = citation with
                {
                    Status = "ACCEPTED_UNRESOLVED",
                    Evidence = string.IsNullOrWhiteSpace(body.Evidence) ? citation.Evidence : body.Evidence.Trim(),
                    ReviewedBy = actor, ReviewedAt = now, Note = note
                };
            }
            BlueprintPublicationPolicy.ValidateCitation(result);
            var newCitations = citations.ToArray();
            newCitations[citationPos] = result;
            updated = lesson with { CitationReviews = newCitations };
        }
        else return Validation("Loại ngoại lệ không hợp lệ.");

        updated = updated with { Quality = LessonQuality.Review(updated, staging.ProvenanceV2) };
        var newRows = rows.ToArray();
        newRows[lessonPos] = updated;
        history[index] = history[index] with { Lessons = newRows };
        var json = BlueprintHistory.Write(history);
        var count = await db.Database.ExecuteSqlAsync(
            $"UPDATE dbo.academic_flows SET History={json} WHERE Id={id} AND OwnerId={actor} AND Revision={body.Revision} AND PublishedAt IS NULL AND History={flow.History}", ct);
        if (count != 1) return Conflict("Phiên bản đã thay đổi hoặc hồ sơ đã xuất bản. Hãy tải lại.");
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_EXCEPTION_REVIEWED", "academic_flows", id,
            new { body.Revision, Kind = kind, Decision = decision, body.LessonId, body.BlockId, body.CitationText, Note = note }, ct);
        if (flow.ApprovedAt != null)
        {
            var hook = h.RequestServices.GetService<IInteractiveApprovalHook>();
            if (hook is not null)
            {
                var lessonContentIds = await db.LessonContents.AsNoTracking()
                    .Where(l => l.CurriculumUnitId == body.LessonId)
                    .Select(l => l.Id)
                    .ToListAsync(ct);
                if (lessonContentIds.Count > 0)
                    await hook.OnLessonSourceOrCitationsChangedAsync(lessonContentIds, "Quyết định rà soát ngoại lệ đã thay đổi sau khi duyệt.", CancellationToken.None);
            }
        }
        return Results.Ok(new { id, revision = body.Revision, kind, decision });
    }

    private static async Task<IResult> Create(Setup body, HttpContext h, ExamReadinessDbContext db,
        LearningDbContext learning, AcademicAuthService auth, CancellationToken ct)
    {
        if (!NonEmpty(body.Exam, 200) || !NonEmpty(body.Subject, 150) ||
            (!string.IsNullOrWhiteSpace(body.Reference) && !NonEmpty(body.Reference, 1000)) ||
            body.Grade is < 1 or > 12 || body.Year is < 2020 or > 2100)
            return Validation("Kiểm tra kỳ thi, môn, lớp và năm.");
        if (body.TrackId is not Guid selectedTrackId || body.ComponentId is not Guid selectedComponentId ||
            body.CurriculumVersionId is not Guid selectedCurriculumId)
            return Validation("Main Flow 1B chỉ tạo hồ sơ từ track, component và curriculum đã được cấu hình ở Main Flow 1A.");

        var actor = Actor(h);
        var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        School? school;
        if (Guid.TryParse(body.SchoolId, out var schoolId))
        {
            school = await db.Schools.SingleOrDefaultAsync(x => x.Id == schoolId && x.IsActive, ct);
            if (school == null) return NotFound("Trường");
        }
        else
        {
            if (!body.ConfirmSchoolData) return Validation("Quản lý học thuật cần xác nhận độc lập tên trường và mã địa giới trước khi lưu.");
            var source = SchoolDirectory.Schools.SingleOrDefault(s => s.Id == body.SchoolId);
            if ((source != null && (body.Level != source.Level || source.Name != body.Name)) || (!string.IsNullOrEmpty(body.SchoolId) && source == null) || !NonEmpty(body.Name, 250) || !NonEmpty(body.Address, 500)
                || body.Level is not ("THPT" or "THCS" or "TH" or "OTHER") ||
                !SchoolDirectory.Wards.Any(w => w.Code == body.Ward && w.Province == body.Province))
                return Validation("Cần xác nhận trường, địa chỉ, cấp học và đúng cặp tỉnh – xã/phường.");
            if (await db.Schools.AnyAsync(s => s.Name == body.Name.Trim() && s.Address == body.Address.Trim() && s.ProvinceCode == body.Province, ct))
                return Conflict("Trường đã tồn tại. Hãy chọn lại từ danh mục.");

            var sourceUpdatedAt = DateOnly.TryParse(source?.Updated, CultureInfo.InvariantCulture, out var parsedUpdated)
                ? parsedUpdated : (DateOnly?)null;
            var sourceId = source?.ProviderId ?? source?.Id;
            var provider = source?.Provider ?? (source?.Id.StartsWith("Q", StringComparison.OrdinalIgnoreCase) == true ? "wikidata" : null);
            school = new School
            {
                Id = Guid.NewGuid(),
                Code = $"SCH-{Guid.NewGuid():N}",
                Name = body.Name.Trim(),
                ProvinceCode = body.Province,
                Address = body.Address.Trim(),
                SchoolType = "UNKNOWN",
                LevelCode = body.Level,
                Verification = "VERIFIED",
                SourceId = sourceId,
                SourceProvider = provider,
                SourceUrl = source?.Url,
                SourceUpdatedAt = sourceUpdatedAt,
                SourceVersion = source?.Version,
                WardCode = body.Ward,
                VerifiedBy = actor,
                VerifiedAt = now,
                VerificationNote = "Quản lý học thuật đã đối chiếu tên trường và mã địa giới độc lập.",
                IsActive = true,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Schools.Add(school);
            await db.SaveChangesAsync(ct);
        }

        var subject = body.Subject.Trim();
        var exam = body.Exam.Trim();
        string? reference = string.IsNullOrWhiteSpace(body.Reference) ? null : body.Reference.Trim();
        var selected = await (from candidateTrack in db.ExamTracks
                              join candidateRule in db.AdmissionRuleSets on candidateTrack.RuleSetId equals candidateRule.Id
                              where candidateTrack.Id == selectedTrackId
                              select new { Track = candidateTrack, Rule = candidateRule }).SingleOrDefaultAsync(ct);
        if (selected is null || !selected.Track.IsActive) return NotFound("Track đã chọn");
        if (selected.Rule.AcademicYear != body.Year || !string.Equals(selected.Track.Name, exam, StringComparison.Ordinal))
            return Validation("Kỳ thi, năm học và track đã chọn không khớp.");
        if (selected.Rule.Status is not ("DRAFT" or "PUBLISHED"))
            return Conflict("RuleSet đã chọn không còn hiệu lực để mở hồ sơ biên soạn.");
        if (!await db.SchoolExamOfferings.AnyAsync(o => o.SchoolId == school.Id && o.ExamTrackId == selectedTrackId && o.IsActive, ct))
            return Validation("Track chưa được gán cho trường đã chọn.");

        var subjectRow = await learning.Subjects.AsNoTracking().SingleOrDefaultAsync(s => s.Name == subject, ct);
        if (subjectRow is null) return Validation("Môn học chưa có trong danh mục canonical của Main Flow 1A.");
        var component = await db.ExamComponents.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == selectedComponentId && c.IsActive, ct);
        if (component is null || component.SubjectId != subjectRow.Id)
            return Validation("Component không thuộc môn học đã chọn hoặc đã ngừng hoạt động.");
        if (!await db.ExamTrackComponents.AnyAsync(x =>
                x.ExamTrackId == selectedTrackId && x.ExamComponentId == selectedComponentId && x.IsActive, ct))
            return Validation("Component chưa được gắn vào track đã chọn.");
        var curriculumLink = await db.ExamComponentCurricula.AsNoTracking().SingleOrDefaultAsync(x =>
            x.ExamComponentId == selectedComponentId &&
            x.CurriculumVersionId == selectedCurriculumId &&
            x.IsActive, ct);
        if (curriculumLink is null) return Validation("Curriculum chưa được gắn vào component đã chọn.");
        var curriculum = await db.CurriculumVersions.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == selectedCurriculumId, ct);
        if (curriculum is null || curriculum.Status != "DRAFT")
            return Conflict("Chỉ tạo hồ sơ biên soạn từ curriculum DRAFT; curriculum đã xuất bản được tái sử dụng qua liên kết component–curriculum hiện có và không thể sửa tại đây.");
        if (!string.IsNullOrWhiteSpace(reference) &&
            !string.Equals(selected.Rule.SourceReference, reference, StringComparison.Ordinal))
            return Conflict("Căn cứ quy chế không khớp RuleSet đã chọn.");

        var shared = await db.Database.SqlQuery<ExistingFlow>(
            $"SELECT Id,OwnerId FROM dbo.academic_flows WHERE CurriculumId={selectedCurriculumId} AND ExamComponentId={selectedComponentId}")
            .ToListAsync(ct);
        if (shared.Count > 0)
            return shared.Count == 1 && shared[0].OwnerId == actor
                ? Results.Ok(new { id = shared[0].Id })
                : Conflict("Học liệu đang được biên soạn trong hồ sơ khác.");
        var duplicate = await db.Database.SqlQuery<ExistingFlow>(
            $"SELECT Id,OwnerId FROM dbo.academic_flows WHERE SchoolId={school.Id} AND TrackId={selectedTrackId} AND ExamComponentId={selectedComponentId} AND Grade={body.Grade}")
            .SingleOrDefaultAsync(ct);
        if (duplicate != null)
        {
            return Conflict("Hướng này đã có hồ sơ cho phiên bản học liệu khác.");
        }

        var id = Guid.NewGuid();
        await db.Database.ExecuteSqlAsync(
            $"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,ExamComponentId,CurriculumId,Subject,Grade,AcademicYear) VALUES({id},{actor},{school.Id},{selectedTrackId},{selectedComponentId},{selectedCurriculumId},{subject},{body.Grade},{body.Year})",
            ct);
        await tx.CommitAsync(ct);
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_CREATED", "academic_flows", id,
            new { schoolId = school.Id, trackId = selectedTrackId, componentId = selectedComponentId, curriculumVersionId = selectedCurriculumId }, ct);
        return Results.Ok(new { id });
    }

    private sealed record ExistingFlow(Guid Id, Guid OwnerId);
}
