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

namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintFlow
{
    public record Setup(string? SchoolId, string Name, string Address, string Province, string Ward, string Level,
        string Exam, short Year, string? Reference, string Subject, byte Grade)
    {
        public bool ConfirmSchoolData { get; init; }
    }
    public record Decision(int Revision, decimal MaxScore);
    public record RuleSourceReviewRequest(int Revision, string SourceType, string? Evidence, string Decision, string? Note);
    public record CitationReviewDecision(Guid LessonId, string Text, string Decision, string? Evidence, string? Note);
    public record ClaimReviewDecision(Guid LessonId, string BlockId, string Decision, string? SourceReference,
        string? SourcePage, string? SourceExcerpt, string? Note, bool HumanException = false);
    public record CitationReviewRequest(int Revision, CitationReviewDecision[] Citations, ClaimReviewDecision[]? Claims = null);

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
                    ? $"DeepTutor trả lỗi HTTP {(int)statusCode}{(string.IsNullOrWhiteSpace(ex.Operation) ? "" : $" tại {ex.Operation}")}. Thử lại để tiếp tục."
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
        routes.MapGet("/{id:guid}", async (Guid id, HttpContext h, ExamReadinessDbContext db, CancellationToken ct) =>
        {
            var flow = await Load(db, Actor(h), id, ct);
            if (flow == null) return NotFound("Hồ sơ");
            var track = await db.ExamTracks.SingleAsync(t => t.Id == flow.TrackId, ct);
            var rule = await db.AdmissionRuleSets.SingleAsync(t => t.Id == track.RuleSetId, ct);
            var school = await db.Schools.SingleAsync(s => s.Id == flow.SchoolId, ct);
            return Results.Ok(new
            {
                flow.Id, flow.Subject, flow.Grade, trackId = track.Id, ruleSetId = rule.Id,
                academicYear = flow.AcademicYear, flow.Revision, flow.ApprovedAt, flow.PublishedAt,
                school = school.Name, schoolProvince = school.ProvinceCode, exam = track.Name,
                rule.SourceReference, ruleAcademicYear = rule.AcademicYear, rule.ScopeType, rule.ProvinceCode, rule.TargetSchoolName,
                rule.BlueprintSourceType, rule.BlueprintSourceEvidence, rule.BlueprintSourceDecision,
                rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt, rule.BlueprintSourceReviewNote,
                history = BlueprintHistory.Read(flow.History, flow.Revision)
            });
        });
        routes.MapPost("/{id:guid}/revisions", Revise);
        routes.MapPost("/{id:guid}/rule-source/review", ReviewRuleSource);
        routes.MapPost("/{id:guid}/citations/review", ReviewCitations);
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
        var lessons = body.Lessons == null ? await BlueprintBook.Generate(flow, previous, body, staging, ingestion, ai, ct) : BlueprintBook.Merge(previous, body.Lessons, Actor(h), staging.ProvenanceV2, staging.DeterministicDeduplication);
        if (lessons.Sum(x => BlueprintBook.CitationsForReview(x).Length) > 500)
            return Validation("Vượt giới hạn 500 trích dẫn. Hãy chia nhỏ tài liệu.");
        history.Add(new BlueprintRevision(body.Lessons != null ? "Chỉnh sửa thủ công" : body.Target == null ? "Sinh từ tài liệu" : body.Feedback!, lessons));
        var json = BlueprintHistory.Write(history);
        var count = await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET History={json},Revision=Revision+1 WHERE Id={id} AND OwnerId={flow.OwnerId} AND Revision={body.Revision} AND ApprovedAt IS NULL AND PublishedAt IS NULL AND History={flow.History}", ct);
        return count == 1 ? Results.Ok(new { id }) : Conflict("Phiên bản đã thay đổi, hãy tải lại.");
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
            body.Claims is null || body.Claims.Length > 500)
            return Validation("Danh sách trích dẫn không hợp lệ.");
        var index = flow.Revision - 1;
        var rows = history[index].Lessons;
        var required = rows.SelectMany(row => BlueprintBook.CitationsForReview(row).Select(c => (row.Id, c.Text))).ToArray();
        var decisions = body.Citations.Select(c => (c.LessonId, c.Text)).ToArray();
        if (decisions.Distinct().Count() != decisions.Length || decisions.Length != required.Length ||
            required.Except(decisions).Any() || decisions.Except(required).Any())
            return Validation("Rà soát phải bao gồm chính xác từng trích dẫn đang hiển thị.");

        var requiredClaims = rows.SelectMany(row => BlueprintBook.ClaimsForReview(row).Select(claim => (row.Id, claim.BlockId))).ToArray();
        var claimDecisions = body.Claims.Select(claim => (claim.LessonId, claim.BlockId)).ToArray();
        if (claimDecisions.Distinct().Count() != claimDecisions.Length || claimDecisions.Length != requiredClaims.Length ||
            requiredClaims.Except(claimDecisions).Any() || claimDecisions.Except(requiredClaims).Any())
            return Validation("Rà soát phải bao gồm chính xác từng claim/block đang hiển thị.");

        var byCitation = body.Citations.ToDictionary(c => (c.LessonId, c.Text));
        var byClaim = body.Claims.ToDictionary(c => (c.LessonId, c.BlockId));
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
            ClaimEvidence = BlueprintBook.ClaimsForReview(row).Select(claim =>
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

    private static async Task<IResult> Create(Setup body, HttpContext h, ExamReadinessDbContext db, AcademicAuthService auth, CancellationToken ct)
    {
        if (!NonEmpty(body.Exam, 200) || !NonEmpty(body.Subject, 150) ||
            (!string.IsNullOrWhiteSpace(body.Reference) && !NonEmpty(body.Reference, 1000)) ||
            body.Grade is < 1 or > 12 || body.Year is < 2020 or > 2100)
            return Validation("Kiểm tra kỳ thi, môn, lớp và năm.");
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
            school = new School { Id = Guid.NewGuid(), Code = $"SCH-{Guid.NewGuid():N}", Name = body.Name.Trim(), ProvinceCode = body.Province, Address = body.Address.Trim(), SchoolType = "UNKNOWN", IsActive = true, CreatedAt = now, UpdatedAt = now };
            db.Schools.Add(school);
            await db.SaveChangesAsync(ct);
            var sourceUpdatedAt = DateOnly.TryParse(source?.Updated, CultureInfo.InvariantCulture, out var parsedUpdated) ? parsedUpdated : (DateOnly?)null;
            var sourceId = source?.ProviderId ?? source?.Id;
            var provider = source?.Provider ?? (source?.Id.StartsWith("Q", StringComparison.OrdinalIgnoreCase) == true ? "wikidata" : null);
            var verificationNote = "Quản lý học thuật đã đối chiếu tên trường và mã địa giới độc lập.";
            await db.Database.ExecuteSqlAsync($"INSERT dbo.school_directory_profiles(SchoolId,SourceProvider,SourceId,SourceUrl,SourceUpdatedAt,SourceVersion,WardCode,LevelCode,Verification,VerifiedBy,VerifiedAt,VerificationNote) VALUES({school.Id},{provider},{sourceId},{source?.Url},{sourceUpdatedAt},{source?.Version},{body.Ward},{body.Level},'VERIFIED',{actor},{now},{verificationNote})", ct);
        }

        var subject = body.Subject.Trim();
        var exam = body.Exam.Trim();
        string? reference = string.IsNullOrWhiteSpace(body.Reference) ? null : body.Reference.Trim();
        var existing = await (from offering in db.SchoolExamOfferings
                              join candidateTrack in db.ExamTracks on offering.ExamTrackId equals candidateTrack.Id
                              join candidateRule in db.AdmissionRuleSets on candidateTrack.RuleSetId equals candidateRule.Id
                              where offering.SchoolId == school.Id && offering.IsActive && candidateTrack.IsActive &&
                                    candidateTrack.Name == exam && candidateRule.ScopeType == "SCHOOL" &&
                                    candidateRule.TargetSchoolName == school.Name && candidateRule.ProvinceCode == school.ProvinceCode &&
                                    candidateRule.AcademicYear == body.Year
                              select new { Track = candidateTrack, Rule = candidateRule }).ToListAsync(ct);
        if (existing.Count > 1) return Conflict("Có nhiều cấu hình cùng trường, kỳ thi và năm. Cần xử lý trùng trước khi tạo môn.");
        if (existing.Count == 1 && (existing[0].Rule.Status != "DRAFT" || existing[0].Rule.SourceReference != reference))
            return Conflict("Kỳ thi này đã có quy chế khác hoặc đã xuất bản. Không thể gắn thêm môn vào cấu hình hiện tại.");

        if (existing.Count == 1)
        {
            var duplicate = await db.Database.SqlQuery<ExistingFlow>($"SELECT Id,OwnerId FROM dbo.academic_flows WHERE SchoolId={school.Id} AND TrackId={existing[0].Track.Id} AND Subject={subject} AND Grade={body.Grade}")
                .SingleOrDefaultAsync(ct);
            if (duplicate != null)
            {
                if (duplicate.OwnerId != actor) return Conflict("Môn học này đã có hồ sơ trong kỳ thi.");
                await tx.CommitAsync(ct);
                return Results.Ok(new { id = duplicate.Id });
            }
        }

        var id = Guid.NewGuid();
        AdmissionRuleSet rule;
        ExamTrack track;
        if (existing.Count == 1)
        {
            rule = existing[0].Rule;
            track = existing[0].Track;
        }
        else
        {
            rule = new AdmissionRuleSet { Id = Guid.NewGuid(), Code = $"BP-{id:N}", Name = exam, VersionNo = 1, AcademicYear = body.Year, ScopeType = "SCHOOL", TargetSchoolName = school.Name, ProvinceCode = school.ProvinceCode, SourceReference = reference, Status = "DRAFT", CreatedAt = now };
            db.AdmissionRuleSets.Add(rule);
            track = new ExamTrack { Id = Guid.NewGuid(), RuleSetId = rule.Id, Code = rule.Code, Name = rule.Name, IsActive = true, CreatedAt = now };
            db.ExamTracks.Add(track);
            await db.SaveChangesAsync(ct);
            db.SchoolExamOfferings.Add(new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = school.Id, ExamTrackId = track.Id, IsActive = true, CreatedAt = now });
            await db.SaveChangesAsync(ct);
        }
        await db.Database.ExecuteSqlAsync($"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,Subject,Grade,AcademicYear) VALUES({id},{actor},{school.Id},{track.Id},{subject},{body.Grade},{body.Year})", ct);
        await tx.CommitAsync(ct);
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_CREATED", "academic_flows", id, new { schoolId = school.Id, trackId = track.Id }, ct);
        return Results.Ok(new { id });
    }

    private sealed record ExistingFlow(Guid Id, Guid OwnerId);
}
