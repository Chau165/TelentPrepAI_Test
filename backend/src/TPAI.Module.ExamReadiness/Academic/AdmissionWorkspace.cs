using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;

namespace TPAI.Module.ExamReadiness.Academic;

public static partial class AcademicEndpoints
{
    internal record PaperView(Guid Id, string Name, string ExamType, decimal Weight, bool IsRequired,
        short? DurationMinutes, decimal MaxScore, Guid? CurriculumId, string? Curriculum, int? Version, bool Ready);
    internal record ProgramView(Guid Id, Guid SchoolId, string School, Guid TrackId, string Name, short Year,
        string? Reference, List<PaperView> Papers);
    internal record RuleReview(List<ProgramView> Programs, List<string> Blockers, List<ProgramView> Unassigned);

    internal static bool StudentVisible(string status, int offerings, int blockers) =>
        status == "PUBLISHED" && offerings > 0 && blockers == 0;

    internal static async Task<IResult?> PublishAdmissions(ExamReadinessDbContext db, AdmissionRuleSet rule,
        Guid managerId, CancellationToken ct)
    {
        if (rule.Status != "DRAFT") return Conflict("Chỉ công bố quy chế đang ở trạng thái nháp.");
        var report = await InspectRule(db, rule, ct);
        if (report.Blockers.Count != 0) return Conflict(string.Join(" ", report.Blockers.Distinct().Take(4)));
        rule.Status = "PUBLISHED";
        rule.PublishedAt = DateTime.UtcNow;
        rule.PublishedBy = managerId;
        await SaveOrConflictAsync(db, ct);
        return null;
    }

    internal static string? StudentBody(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                doc.RootElement.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
                ? body.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    private static BlueprintRuleSourceEvidence Evidence(AdmissionRuleSet rule) =>
        new(rule.BlueprintSourceType, rule.ScopeType, rule.AcademicYear, rule.TargetSchoolName,
            rule.ProvinceCode, rule.SourceReference, rule.BlueprintSourceEvidence, rule.BlueprintSourceDecision,
            rule.BlueprintSourceReviewedBy, rule.BlueprintSourceReviewedAt, rule.BlueprintSourceReviewNote);

    internal static async Task<RuleReview> InspectRule(ExamReadinessDbContext db, AdmissionRuleSet rule, CancellationToken ct)
    {
        var result = new RuleReview([], [], []);
        var errors = result.Blockers;
        var tracks = await db.ExamTracks.AsNoTracking().Where(t => t.RuleSetId == rule.Id && t.IsActive)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id).ToListAsync(ct);
        if (tracks.Count == 0) errors.Add("Chưa có hướng tuyển sinh.");
        var ids = tracks.Select(t => t.Id).ToArray();
        var schools = await (from o in db.SchoolExamOfferings join s in db.Schools on o.SchoolId equals s.Id
                             where ids.Contains(o.ExamTrackId) && o.IsActive
                             orderby o.CreatedAt, o.Id
                             select new { o.Id, o.ExamTrackId, School = s }).AsNoTracking().ToListAsync(ct);
        var rows = await (from l in db.ExamTrackComponents join c in db.ExamComponents on l.ExamComponentId equals c.Id
                          where ids.Contains(l.ExamTrackId) && l.IsActive orderby l.DisplayOrder
                          select new { Link = l, Paper = c }).AsNoTracking().ToListAsync(ct);
        var components = rows.Select(x => x.Paper.Id).Distinct().ToArray();
        var links = await (from l in db.ExamComponentCurricula join v in db.CurriculumVersions on l.CurriculumVersionId equals v.Id
                           where l.IsActive && components.Contains(l.ExamComponentId)
                           orderby l.IsPrimary descending, v.VersionNo descending
                           select new { l.ExamComponentId, l.IsPrimary, v.Id, v.Name, v.VersionNo }).ToListAsync(ct);
        var eligible = new Dictionary<Guid, Guid?>();
        foreach (var id in components)
        {
            try { eligible[id] = await BlueprintApply.ResolvePublishedReusableCurriculumAsync(db, id, ct); }
            catch (AcademicValidationException) { eligible[id] = null; }
        }
        var approvedIds = eligible.Values.OfType<Guid>().Distinct().ToArray();
        var states = await db.Set<AdmissionFlowState>().AsNoTracking()
            .Where(x => x.CurriculumId.HasValue && approvedIds.Contains(x.CurriculumId.Value)).ToListAsync(ct);
        var incomplete = states.Where(x => x.ApprovedAt == null || x.PublishedAt == null || x.Revision < 1)
            .Select(x => x.CurriculumId!.Value).ToHashSet();
        var publishedFlows = states.Select(x => x.CurriculumId!.Value).Except(incomplete).ToHashSet();
        var content = await (from u in db.CurriculumUnits join l in db.LessonContents on u.Id equals l.CurriculumUnitId
                             where u.IsActive && u.UnitType == "LESSON" && approvedIds.Contains(u.CurriculumVersionId)
                             select new { u.CurriculumVersionId, l.ContentJson }).ToListAsync(ct);
        var invalid = content.Where(x => !SqlSourcePublicationGate.AreLessonCitationsReviewed(x.ContentJson, requireVerified: true,
                publishedFlow: publishedFlows.Contains(x.CurriculumVersionId))
            || string.IsNullOrWhiteSpace(StudentBody(x.ContentJson))).Select(x => x.CurriculumVersionId).ToHashSet();
        foreach (var track in tracks)
        {
            var papers = new List<PaperView>();
            foreach (var row in rows.Where(x => x.Link.ExamTrackId == track.Id))
            {
                var c = row.Paper;
                var candidates = links.Where(x => x.ExamComponentId == c.Id).ToList();
                var version = candidates.Find(x => x.Id == eligible[c.Id] || x.IsPrimary)
                    ?? (candidates.Count == 1 ? candidates[0] : null);
                var ready = version != null && eligible[c.Id] == version.Id && !incomplete.Contains(version.Id) && !invalid.Contains(version.Id);
                if (!c.IsActive || c.MaxScore <= 0 || row.Link.Weight <= 0 || c.DurationMinutes is <= 0 ||
                    (rule.Status == "DRAFT" && (c.DurationMinutes == null || c.AuthorityName == "UNSPECIFIED" || c.AuthorityScope == "UNSPECIFIED")))
                    errors.Add($"{track.Name} · {c.Name}: thông tin bài thi không hợp lệ.");
                if (!ready) errors.Add($"{track.Name} · {c.Name}: " + (version == null
                    ? (candidates.Count > 1 ? "chọn phiên bản học liệu chính." : "chưa gắn học liệu.")
                    : invalid.Contains(version.Id) ? "thiếu nội dung hoặc trích dẫn đã xác minh."
                    : "cần hoàn tất phê duyệt và xuất bản học liệu chính."));
                papers.Add(new(c.Id, c.Name, c.ExamType, row.Link.Weight, row.Link.IsRequired,
                    c.DurationMinutes, c.MaxScore, version?.Id, version?.Name, version?.VersionNo, ready));
            }
            if (papers.Count == 0) errors.Add($"{track.Name}: thiếu bài thi.");
            if (!schools.Any(x => x.ExamTrackId == track.Id))
            {
                errors.Add($"{track.Name}: chưa chọn trường.");
                result.Unassigned.Add(new(Guid.Empty, Guid.Empty, "", track.Id, track.Name, rule.AcademicYear, rule.SourceReference, papers));
            }
            foreach (var item in schools.Where(x => x.ExamTrackId == track.Id))
            {
                var school = item.School;
                if (!school.IsActive) errors.Add($"{school.Name}: trường đã ngừng hoạt động.");
                if (rule.Status == "DRAFT" || !string.IsNullOrWhiteSpace(rule.SourceReference))
                {
                    try { BlueprintPublicationPolicy.ValidateRuleSource(Evidence(rule), school.Name, school.ProvinceCode, rule.AcademicYear); }
                    catch (AcademicValidationException ex) { errors.Add($"{school.Name}: {ex.Message}"); }
                }
                result.Programs.Add(new(item.Id, school.Id, school.Name, track.Id, track.Name,
                    rule.AcademicYear, rule.SourceReference, papers));
            }
        }
        return result;
    }

    internal static async Task<List<ProgramView>> PublishedPrograms(ExamReadinessDbContext db, Guid? offeringId, CancellationToken ct)
    {
        var programs = new List<ProgramView>();
        var rules = db.AdmissionRuleSets.AsNoTracking().Where(r => r.Status == "PUBLISHED");
        if (offeringId.HasValue)
            rules = rules.Where(r => db.ExamTracks.Any(t => t.RuleSetId == r.Id &&
                db.SchoolExamOfferings.Any(o => o.Id == offeringId && o.ExamTrackId == t.Id)));
        foreach (var rule in await rules.ToListAsync(ct))
        {
            var review = await InspectRule(db, rule, ct);
            if (StudentVisible(rule.Status, review.Programs.Count, review.Blockers.Count)) programs.AddRange(review.Programs);
        }
        return programs;
    }

    internal static async Task<IResult> StudentPrograms(ExamReadinessDbContext db, ISourcePublicationGate gate,
        Guid studentId, Guid? offeringId, Guid? curriculumId, CancellationToken ct)
    {
        var programs = await PublishedPrograms(db, offeringId, ct);
        var target = await db.LearnerAdmissionTargets.AsNoTracking().SingleOrDefaultAsync(t => t.StudentId == studentId && t.IsCurrent, ct);
        if (offeringId == null && curriculumId == null)
            return Results.Ok(programs.Select(p => new { p.Id, p.SchoolId, p.School, p.TrackId, p.Name, p.Year, p.Reference, p.Papers,
                selected = target?.ExamTrackId == p.TrackId && target.SchoolName == p.School }));
        var chosen = programs.Find(p => p.Id == offeringId);
        if (curriculumId == null || chosen == null || target?.ExamTrackId != chosen.TrackId || target.SchoolName != chosen.School ||
            !chosen.Papers.Any(x => x.CurriculumId == curriculumId) ||
            !await gate.IsStudentAuthorizedForTrackAsync(studentId, chosen.TrackId, curriculumId.Value, ct))
            return NotFound("Chương trình");
        var lessons = await (from u in db.CurriculumUnits join l in db.LessonContents on u.Id equals l.CurriculumUnitId
                             where u.IsActive && u.UnitType == "LESSON" && u.CurriculumVersionId == curriculumId && l.ApprovalStatus == "APPROVED"
                             orderby u.SortOrder, l.Title select new { l.Title, l.ContentJson }).ToListAsync(ct);
        return Results.Ok(lessons.Select(l => new { l.Title, Body = StudentBody(l.ContentJson) }));
    }

    internal static async Task SelectProgram(ExamReadinessDbContext db, Guid studentId, ProgramView program, CancellationToken ct)
    {
        var current = await db.LearnerAdmissionTargets.SingleOrDefaultAsync(t => t.StudentId == studentId && t.IsCurrent, ct);
        if (current?.ExamTrackId == program.TrackId && current.SchoolName == program.School) return;
        var now = DateTime.UtcNow;
        if (current != null)
        {
            current.IsCurrent = false;
            current.EndedAt = now;
            await db.SaveChangesAsync(ct);
        }
        db.LearnerAdmissionTargets.Add(new() { Id = Guid.NewGuid(), StudentId = studentId, ExamTrackId = program.TrackId,
            SchoolName = program.School, ChosenAt = now, IsCurrent = true });
        await db.SaveChangesAsync(ct);
    }

    private static void MapAdmissions(RouteGroupBuilder group)
    {
        group.MapPost("/admissions", ConfirmAdmissions);
        group.MapPost("/admissions/{id:guid}/source", async (Guid id, BlueprintFlow.RuleSourceReviewRequest body,
            HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (actor, error) = await RequireManagerAsync(http, auth, tokens, ct);
            if (error != null) return error;
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
            var rule = await db.AdmissionRuleSets.SingleOrDefaultAsync(r => r.Id == id, ct);
            if (rule == null || rule.Status != "DRAFT" || body.Decision != "VERIFIED")
                return Conflict("Chỉ xác minh căn cứ của quy chế chưa công bố.");
            var schools = await (from t in db.ExamTracks join o in db.SchoolExamOfferings on t.Id equals o.ExamTrackId
                                 join s in db.Schools on o.SchoolId equals s.Id
                                 where t.RuleSetId == id && t.IsActive && o.IsActive && s.IsActive select s).ToListAsync(ct);
            if (schools.Count == 0) return Validation("Chọn trường trước khi xác minh.");
            rule.BlueprintSourceType = body.SourceType;
            rule.BlueprintSourceDecision = body.Decision;
            rule.BlueprintSourceReviewNote = body.Note?.Trim();
            rule.BlueprintSourceEvidence = body.Evidence?.Trim();
            rule.BlueprintSourceReviewedBy = actor!.UserId;
            rule.BlueprintSourceReviewedAt = DateTime.UtcNow;
            foreach (var school in schools)
                BlueprintPublicationPolicy.ValidateRuleSource(Evidence(rule), school.Name, school.ProvinceCode, rule.AcademicYear);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            await AuditQuietlyAsync(auth, actor.UserId, "ADMISSION_SOURCE_VERIFIED", "admission_rule_sets", id, new { body.SourceType }, ct);
            return Results.Ok(new { id });
        });
        group.MapGet("/admissions", async (HttpContext http, ExamReadinessDbContext db, LearningDbContext learning,
            AcademicAuthService auth, SignedTokenService tokens, SourceStagingService staging, CancellationToken ct) =>
        {
            var (actor, error) = await RequireManagerAsync(http, auth, tokens, ct);
            if (error != null) return error;
            var rules = await db.AdmissionRuleSets.AsNoTracking().Where(r => r.Status == "DRAFT" || r.Status == "PUBLISHED")
                .OrderByDescending(r => r.AcademicYear).ThenByDescending(r => r.CreatedAt).ToListAsync(ct);
            var schools = await db.Schools.AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).ToListAsync(ct);
            var tracks = await db.ExamTracks.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
            var components = await db.ExamComponents.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
            var curricula = await (from l in db.ExamComponentCurricula join v in db.CurriculumVersions on l.CurriculumVersionId equals v.Id
                                   where l.IsActive select new { l.ExamComponentId, l.IsPrimary, v.Id, v.Code, v.Name, v.VersionNo, v.Status }).ToListAsync(ct);
            var subjects = await learning.Subjects.AsNoTracking().Where(x => x.IsActive).Select(x => new { x.Id, x.Name, x.Code }).ToListAsync(ct);
            var flows = await db.Database.SqlQuery<FlowRow>($"SELECT * FROM dbo.academic_flows WHERE PublishedAt IS NULL").ToListAsync(ct);
            var jobs = await staging.ListJobsAsync(ct);
            var sources = await staging.ListManifestsAsync(ct);
            var progress = new List<object>();
            foreach (var f in flows)
            {
                var track = tracks.Find(x => x.Id == f.TrackId);
                var rule = rules.Find(x => x.Id == track?.RuleSetId);
                var school = schools.Find(x => x.Id == f.SchoolId);
                if (rule == null || school == null) continue;
                var mine = f.OwnerId == actor!.UserId;
                var job = jobs.Where(j => j.CurriculumVersionId == f.Id && j.CreatedBy == f.OwnerId).MaxBy(j => j.UpdatedAt);
                var exceptions = 0;
                if (mine && f.Revision > 0)
                {
                    var history = BlueprintHistory.Read(f.History, f.Revision);
                    var lessons = history.ElementAtOrDefault(f.Revision - 1)?.Lessons ?? [];
                    var rows = BlueprintFlow.IncludePendingValidationDiagnostics(lessons, jobs, f.Id, f.OwnerId, f.Revision, f.History);
                    exceptions = BlueprintReviewPolicy.Build(rows, Evidence(rule), school.Name, school.ProvinceCode,
                        f.AcademicYear, staging.ProvenanceV2).UnresolvedExceptionCount;
                }
                progress.Add(new { id = mine ? f.Id : (Guid?)null, f.CurriculumId, f.TrackId, f.ApprovedAt, f.Revision,
                    sources = sources.Count(s => s.FlowId == f.Id), job = job?.Status, exceptions });
            }
            var reports = new List<object>();
            var managedTracks = (await db.Set<AdmissionFlowState>().Select(f => f.TrackId).Distinct().ToListAsync(ct)).ToHashSet();
            foreach (var r in rules)
            {
                var review = await InspectRule(db, r, ct);
                reports.Add(new { rule = PublicRuleSet(r), r.ReadinessLevelsJson, review.Programs, review.Unassigned, review.Blockers,
                    stamp = Stamp(r, review), managed = tracks.Any(t => t.RuleSetId == r.Id && managedTracks.Contains(t.Id)) });
            }
            return Results.Ok(new { actor!.UserId, reports, schools = schools.Select(PublicSchool), subjects,
                components = components.Select(PublicComponent), curricula, progress, tracks });
        });
    }
}
