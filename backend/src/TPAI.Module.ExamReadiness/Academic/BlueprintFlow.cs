using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Data.SqlClient;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;

namespace TPAI.Module.ExamReadiness.Academic;

public static class BlueprintFlow
{
    public record Setup(string? SchoolId, string Name, string Address, string Province, string Ward, string Level,
        string Exam, short Year, string Reference, string Subject, byte Grade);
    public record Decision(int Revision, decimal MaxScore);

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
            catch (Exception ex) when (ex is SqlException or DbUpdateException) { return Conflict("Không lưu được dữ liệu. Kiểm tra migration 004, liên kết và dữ liệu trùng."); }
            catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or DeepTutorConfigurationException or DeepTutorUpstreamException)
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
        routes.MapGet("/", async (HttpContext h, ExamReadinessDbContext db, CancellationToken ct) =>
            await db.Database.SqlQuery<FlowSummary>($"SELECT TOP 100 f.Id,t.name Exam,s.name School,f.Revision,f.ApprovedAt,f.PublishedAt FROM dbo.academic_flows f JOIN dbo.exam_tracks t ON t.id=f.TrackId JOIN dbo.schools s ON s.id=f.SchoolId WHERE OwnerId={Actor(h)} ORDER BY f.CreatedAt DESC").ToListAsync(ct));
        routes.MapGet("/{id:guid}", async (Guid id, HttpContext h, ExamReadinessDbContext db, CancellationToken ct) =>
        {
            var flow = await Load(db, Actor(h), id, ct);
            if (flow == null) return NotFound("Hồ sơ");
            var track = await db.ExamTracks.SingleAsync(t => t.Id == flow.TrackId, ct);
            var rule = await db.AdmissionRuleSets.SingleAsync(t => t.Id == track.RuleSetId, ct);
            var school = await db.Schools.SingleAsync(s => s.Id == flow.SchoolId, ct);
            return Results.Ok(new { flow.Id, flow.Subject, flow.Grade, flow.Revision, flow.ApprovedAt, flow.PublishedAt, school = school.Name, exam = track.Name, rule.SourceReference, rule.AcademicYear, history = JsonSerializer.Deserialize<BlueprintRevision[]>(flow.History) });
        });
        routes.MapPost("/{id:guid}/revisions", Revise);
        routes.MapPost("/{id:guid}/approve", async (Guid id, Decision body, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct) =>
            await Decide(id, body, false, h, db, staging, auth, ct));
        routes.MapPost("/{id:guid}/publish", async (Guid id, Decision body, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct) =>
            await Decide(id, body, true, h, db, staging, auth, ct));
    }

    public record FlowSummary(Guid Id, string Exam, string School, int Revision, DateTime? ApprovedAt, DateTime? PublishedAt);

    private static async Task<IResult> Decide(Guid id, Decision body, bool publish, HttpContext h, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, CancellationToken ct)
    {
        var flow = await Load(db, Actor(h), id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (!await BlueprintApply.Commit(db, staging, flow, body.Revision, publish, body.MaxScore, ct)) return Results.Ok(new { id });
        await AuditQuietlyAsync(auth, Actor(h), publish ? "BLUEPRINT_PUBLISHED" : "BLUEPRINT_APPROVED", "academic_flows", id, new { flow.Revision }, ct);
        return Results.Ok(new { id });
    }

    private static async Task<IResult> Revise(Guid id, BlueprintEdit body, HttpContext h, ExamReadinessDbContext db,
        SourceStagingService staging, IAcademicSourceIngestionPort ingestion, IAcademicContentGenerationPort ai, CancellationToken ct)
    {
        var flow = await Load(db, Actor(h), id, ct);
        if (flow == null) return NotFound("Hồ sơ");
        if (flow.ApprovedAt != null || flow.Revision != body.Revision) return Conflict("Đã duyệt hoặc có phiên bản mới. Hãy tải lại.");
        var history = JsonSerializer.Deserialize<List<BlueprintRevision>>(flow.History)!;
        var previous = history.LastOrDefault()?.Lessons ?? [];
        if (body.Lessons != null) BlueprintBook.Validate(body.Lessons);
        if (body.Feedback?.Length > 2000) return Validation("Yêu cầu chỉnh sửa tối đa 2.000 ký tự.");
        var lessons = body.Lessons == null ? await BlueprintBook.Generate(flow, previous, body, staging, ingestion, ai, ct) : BlueprintBook.Merge(previous, body.Lessons);
        history.Add(new BlueprintRevision(body.Lessons != null ? "Chỉnh sửa thủ công" : body.Target == null ? "Sinh từ tài liệu" : body.Feedback!, lessons));
        var json = JsonSerializer.Serialize(history);
        var count = await db.Database.ExecuteSqlAsync($"UPDATE dbo.academic_flows SET History={json},Revision=Revision+1 WHERE Id={id} AND Revision={body.Revision} AND ApprovedAt IS NULL", ct);
        return count == 1 ? Results.Ok(new { id }) : Conflict("Phiên bản đã thay đổi, hãy tải lại.");
    }

    private static async Task<IResult> Create(Setup body, HttpContext h, ExamReadinessDbContext db, AcademicAuthService auth, CancellationToken ct)
    {
        if (!NonEmpty(body.Exam, 200) || !NonEmpty(body.Subject, 150) || !NonEmpty(body.Reference, 1000) || body.Grade is < 1 or > 12 || body.Year is < 2020 or > 2100)
            return Validation("Kiểm tra kỳ thi, môn, lớp, năm và nguồn quy chế.");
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
            await db.Database.ExecuteSqlAsync($"INSERT dbo.school_directory_profiles(SchoolId,SourceId,WardCode,LevelCode) VALUES({school.Id},{source?.Id},{body.Ward},{body.Level})", ct);
        }
        var id = Guid.NewGuid();
        var rule = new AdmissionRuleSet { Id = Guid.NewGuid(), Code = $"BP-{id:N}", Name = body.Exam.Trim(), VersionNo = 1, AcademicYear = body.Year, ScopeType = "SCHOOL", TargetSchoolName = school.Name, ProvinceCode = school.ProvinceCode, SourceReference = body.Reference.Trim(), Status = "DRAFT", CreatedAt = now };
        db.AdmissionRuleSets.Add(rule);
        var track = new ExamTrack { Id = Guid.NewGuid(), RuleSetId = rule.Id, Code = rule.Code, Name = rule.Name, IsActive = true, CreatedAt = now };
        db.ExamTracks.Add(track);
        await db.SaveChangesAsync(ct);
        db.SchoolExamOfferings.Add(new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = school.Id, ExamTrackId = track.Id, IsActive = true, CreatedAt = now });
        await db.SaveChangesAsync(ct);
        await db.Database.ExecuteSqlAsync($"INSERT dbo.academic_flows(Id,OwnerId,SchoolId,TrackId,Subject,Grade) VALUES({id},{actor},{school.Id},{track.Id},{body.Subject.Trim()},{body.Grade})", ct);
        await tx.CommitAsync(ct);
        await AuditQuietlyAsync(auth, actor, "BLUEPRINT_CREATED", "academic_flows", id, new { schoolId = school.Id, trackId = track.Id }, ct);
        return Results.Ok(new { id });
    }
}
