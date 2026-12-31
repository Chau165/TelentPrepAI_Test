using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;

namespace TPAI.Module.ExamReadiness.Academic;

public static partial class AcademicEndpoints
{
    public record SetupPaper(Guid Id, ComponentRequest Paper, Guid? CurriculumId);
    public record Scoring(Guid Id, decimal Weight, bool IsRequired);
    public record Direction(Guid SchoolId, string Name, Scoring[] Papers, Guid? TrackId);
    public record AdmissionSetup(Guid Id, string? Stamp, RuleSetRequest Rule, SetupPaper[] Papers, Direction[] Directions);

    private static string Stamp(AdmissionRuleSet rule, RuleReview review) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            rule, programs = review.Programs.OrderBy(x => x.Id), unassigned = review.Unassigned.OrderBy(x => x.TrackId)
        })));

    private static async Task<IResult> ConfirmAdmissions(AdmissionSetup body, HttpContext http, ExamReadinessDbContext db,
        AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct)
    {
        var (actor, error) = await RequireManagerAsync(http, auth, tokens, ct);
        if (error != null) return error;
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        await using var learning = new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>()
            .UseSqlServer(db.Database.GetDbConnection()).Options);
        await learning.Database.UseTransactionAsync(tx.GetDbTransaction(), ct);
        var failure = await SaveAdmissions(body, db, learning, actor!.UserId, ct);
        if (failure != null) return failure;
        await tx.CommitAsync(ct);
        await AuditQuietlyAsync(auth, actor.UserId, "ADMISSIONS_CONFIRMED", "admission_rule_sets", body.Id,
            new { papers = body.Papers.Length, offerings = body.Directions.Length }, ct);
        return Results.Ok(new { body.Id });
    }

    internal static async Task<IResult?> SaveAdmissions(AdmissionSetup body, ExamReadinessDbContext db,
        LearningDbContext learning, Guid actor, CancellationToken ct)
    {
        if (body.Id == Guid.Empty || body.Rule == null || body.Papers is not { Length: > 0 } || body.Directions is not { Length: > 0 })
            return Validation("Hãy nhập quy chế, trường và bài thi.");
        var input = body.Rule;
        if (ValidateRuleSet(input) != null || !NonEmpty(input.Name, 200) || input.TargetSchoolName?.Length > 250 ||
            input.ScopeType == "NATIONAL" || !NonEmpty(input.ProvinceCode, 32)
            || input.SourceReference?.Length > 1000 || (input.ScopeType == "PROVINCE" && !string.IsNullOrWhiteSpace(input.TargetSchoolName)))
            return Validation("Kiểm tra tên, năm, phạm vi tỉnh hoặc trường và thời hạn.");
        if (body.Directions.Any(d => d == null || !NonEmpty(d.Name, 200) || d.Papers is not { Length: > 0 }
            || d.Papers.Any(x => x == null || x.Weight is <= 0 or > 9999.99m || decimal.Round(x.Weight, 2) != x.Weight)
            || d.Papers.DistinctBy(x => x.Id).Count() != d.Papers.Length))
            return Validation("Mỗi hướng cần tên, bài thi không trùng và hệ số dương (tối đa hai chữ số thập phân).");
        var paperIds = body.Directions.SelectMany(d => d.Papers).Select(p => p.Id).ToHashSet();
        if (body.Papers.Any(p => p == null || p.Paper == null || p.Id == Guid.Empty) ||
            !paperIds.SetEquals(body.Papers.Select(p => p.Id)) || paperIds.Count != body.Papers.Length)
            return Validation("Kiểm tra các bài thi bị trùng hoặc chưa áp dụng cho hướng nào.");

        var now = DateTime.UtcNow;
        var rule = await db.AdmissionRuleSets.SingleOrDefaultAsync(x => x.Id == body.Id, ct);
        if (rule == null)
        {
            if (body.Stamp != null || input.Code != $"TS-{body.Id:N}") return Conflict("Hãy mở lại bản nháp.");
            if (await db.AdmissionRuleSets.AnyAsync(x => x.Name == input.Name.Trim() && x.AcademicYear == input.AcademicYear &&
                x.ProvinceCode == input.ProvinceCode && x.ScopeType == input.ScopeType && x.TargetSchoolName == input.TargetSchoolName, ct))
                return Conflict("Kỳ thi này đã tồn tại. Hãy mở cấu hình hiện có hoặc đặt tên phân biệt.");
            rule = new() { Id = body.Id, Code = input.Code, VersionNo = 1, CreatedAt = now, Status = "DRAFT" };
            db.AdmissionRuleSets.Add(rule);
        }
        else if (body.Stamp == null || rule.Status != "DRAFT" || await BlueprintFlow.Managed(db, rule.Id, ct) ||
                 body.Stamp != Stamp(rule, await InspectRule(db, rule, ct)))
            return Conflict("Cấu hình đã thay đổi hoặc đã lưu. Mở lại từ Tổng quan để kiểm tra.");
        rule.Name = input.Name.Trim();
        rule.AcademicYear = input.AcademicYear;
        rule.ProvinceCode = input.ProvinceCode;
        rule.ScopeType = input.ScopeType;
        rule.SourceReference = string.IsNullOrWhiteSpace(input.SourceReference) ? null : input.SourceReference.Trim();
        rule.TargetSchoolName = input.TargetSchoolName;
        rule.IsPilot = input.IsPilot ?? false;
        rule.EffectiveFrom = input.EffectiveFrom;
        rule.EffectiveTo = input.EffectiveTo;
        rule.ReadinessLevelsJson = input.ReadinessLevelsJson;
        if (db.Entry(rule).State == EntityState.Modified && rule.BlueprintSourceReviewedAt != null)
            return Conflict("Quy chế đã được rà soát. Hãy tạo phiên bản mới.");
        await SaveOrConflictAsync(db, ct);

        var tracks = await db.ExamTracks.Where(t => t.RuleSetId == rule.Id).ToListAsync(ct);
        var trackIds = tracks.Select(t => t.Id).ToArray();
        var associations = await db.ExamTrackComponents.Where(l => trackIds.Contains(l.ExamTrackId)).ToListAsync(ct);
        var offerings = await db.SchoolExamOfferings.Where(o => trackIds.Contains(o.ExamTrackId)).ToListAsync(ct);
        var used = new Dictionary<Guid, Scoring[]>();
        var assigned = new HashSet<(Guid, Guid)>();
        foreach (var d in body.Directions)
        {
            var school = await db.Schools.SingleOrDefaultAsync(s => s.Id == d.SchoolId && s.IsActive, ct);
            if (school == null || school.ProvinceCode != rule.ProvinceCode ||
                rule.ScopeType == "SCHOOL" && school.Name != rule.TargetSchoolName)
                return Validation($"Trường của hướng {d.Name} không khớp phạm vi quy chế.");
            var track = tracks.FirstOrDefault(t => d.TrackId != null ? t.Id == d.TrackId :
                string.Equals(t.Name, d.Name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (track == null)
            {
                if (d.TrackId != null) return Conflict("Hướng không thuộc kỳ thi.");
                track = new() { Id = Guid.NewGuid(), Name = d.Name.Trim(), Code = $"H-{Guid.NewGuid():N}",
                    RuleSetId = rule.Id, CreatedAt = now, IsActive = true };
                db.ExamTracks.Add(track);
                tracks.Add(track);
            }
            if (!track.IsActive || !assigned.Add((school.Id, track.Id)) ||
                used.TryGetValue(track.Id, out var previous) && !previous.SequenceEqual(d.Papers))
                return Conflict("Hướng trùng hoặc có cách tính điểm khác nhau. Đặt tên riêng cho mỗi hướng khác nhau.");
            track.Name = d.Name.Trim();
            if (!used.TryAdd(track.Id, d.Papers)) continue;
            if (associations.Any(l => l.ExamTrackId == track.Id && l.IsActive && !d.Papers.Any(p => p.Id == l.ExamComponentId)))
                return Conflict("Không thể bỏ bài thi đã lưu. Hãy tạo cấu hình mới.");
        }
        if (offerings.Any(o => o.IsActive && !assigned.Contains((o.SchoolId, o.ExamTrackId))) ||
            tracks.Any(t => t.IsActive && !used.ContainsKey(t.Id)))
            return Conflict("Cần giữ các trường và hướng đã lưu trong cấu hình.");
        await SaveOrConflictAsync(db, ct);
        foreach (var item in body.Papers)
        {
            var p = item.Paper;
            if (await ValidateComponentAsync(db, learning, p, ct) != null || !NonEmpty(p.Name, 200) || !NonEmpty(p.AuthorityName, 200) ||
                !NonEmpty(p.ExamVersion, 64) || p.DurationMinutes is null or <= 0 || p.QuestionCount is <= 0 ||
                p.MaxScore > 1000 || decimal.Round(p.MaxScore, 2) != p.MaxScore ||
                !await learning.Subjects.AnyAsync(s => s.Id == p.SubjectId && s.IsActive, ct))
                return Validation($"Kiểm tra môn, thang điểm, thời lượng và đơn vị ra đề của {p.Name}.");
            var component = await db.ExamComponents.SingleOrDefaultAsync(c => c.Id == item.Id, ct);
            if (component == null)
            {
                if (p.Code != $"BT-{item.Id:N}" || p.ExamType is not ("COMMON" or "SPECIALIZED") ||
                    p.AuthorityScope is not ("SCHOOL" or "PROVINCE" or "NATIONAL" or "OTHER"))
                    return Validation("Kiểm tra loại bài thi và phạm vi ra đề.");
                if (await db.ExamComponents.AnyAsync(c => c.SubjectId == p.SubjectId && c.Name == p.Name.Trim() &&
                    c.AuthorityScope == p.AuthorityScope && c.AuthorityName == p.AuthorityName!.Trim() &&
                    c.ExamVersion == p.ExamVersion!.Trim() && c.ExamType == p.ExamType, ct))
                    return Conflict($"{p.Name} đã có trong kho. Chọn bài có sẵn hoặc phân biệt phiên bản.");
                component = NewComponent(p);
                component.Id = item.Id;
                component.IsActive = true;
                db.ExamComponents.Add(component);
            }
            else if (!component.IsActive || component.Code != p.Code || component.SubjectId != p.SubjectId ||
                component.Name != p.Name || component.ExamType != p.ExamType || component.ExamVersion != p.ExamVersion ||
                component.AuthorityName != p.AuthorityName || component.AuthorityScope != p.AuthorityScope ||
                component.MaxScore != p.MaxScore || component.DurationMinutes != p.DurationMinutes ||
                component.QuestionCount != p.QuestionCount || component.ExamFormatJson != p.ExamFormatJson)
                return Conflict("Thông tin bài thi dùng chung đã thay đổi. Hãy chọn lại bài thi.");
            var links = await db.ExamComponentCurricula.Where(l => l.ExamComponentId == item.Id && l.IsActive).ToListAsync(ct);
            var primary = links.FirstOrDefault(l => l.IsPrimary);
            if (primary == null)
            {
                if (await (from l in db.ExamTrackComponents join t in db.ExamTracks on l.ExamTrackId equals t.Id
                           join r in db.AdmissionRuleSets on t.RuleSetId equals r.Id
                           where l.ExamComponentId == item.Id && r.Status == "PUBLISHED" select l.Id).AnyAsync(ct))
                {
                    if (item.CurriculumId == null || await BlueprintApply.ResolvePublishedReusableCurriculumAsync(db, item.Id, ct) != item.CurriculumId)
                        return Conflict("Không thể thay đổi học liệu đang công bố.");
                    continue;
                }
                if (links.Count == 0 && item.CurriculumId == null)
                {
                    var curriculum = new CurriculumVersion { Id = Guid.NewGuid(), Name = component.Name, VersionNo = 1,
                        Code = $"HL-{component.Id:N}", Status = "DRAFT", CreatedAt = now, CreatedBy = actor };
                    db.CurriculumVersions.Add(curriculum);
                    await SaveOrConflictAsync(db, ct);
                    db.ExamComponentCurricula.Add(new() { Id = Guid.NewGuid(), ExamComponentId = item.Id,
                        CurriculumVersionId = curriculum.Id, IsActive = true, IsPrimary = true, CreatedAt = now });
                    continue;
                }
                primary = links.Find(l => l.CurriculumVersionId == item.CurriculumId);
                if (primary == null) return Conflict($"Chọn học liệu đã liên kết của {component.Name}.");
                primary.IsPrimary = true;
            }
            if (primary.CurriculumVersionId != item.CurriculumId ||
                !await db.CurriculumVersions.AnyAsync(v => v.Id == primary.CurriculumVersionId && (v.Status == "DRAFT" || v.Status == "PUBLISHED"), ct))
                return Conflict("Phiên bản học liệu chính đã thay đổi hoặc ngừng sử dụng.");
        }
        await SaveOrConflictAsync(db, ct);
        foreach (var (schoolId, trackId) in assigned)
        {
            var existing = offerings.Find(o => o.SchoolId == schoolId && o.ExamTrackId == trackId);
            if (existing is { IsActive: false }) return Conflict("Hướng này đã ngừng tuyển sinh tại trường.");
            if (existing == null) db.SchoolExamOfferings.Add(new() { Id = Guid.NewGuid(), SchoolId = schoolId,
                ExamTrackId = trackId, IsActive = true, CreatedAt = now });
        }
        foreach (var (trackId, papers) in used)
        {
            var order = associations.Where(x => x.ExamTrackId == trackId).Select(x => x.DisplayOrder).DefaultIfEmpty().Max();
            foreach (var paper in papers)
            {
                var link = associations.Find(x => x.ExamTrackId == trackId && x.ExamComponentId == paper.Id);
                if (link is { IsActive: false }) return Conflict("Bài thi đã ngừng áp dụng.");
                if (link == null)
                {
                    link = new() { Id = Guid.NewGuid(), ExamTrackId = trackId, ExamComponentId = paper.Id,
                        IsActive = true, DisplayOrder = ++order, CreatedAt = now };
                    db.ExamTrackComponents.Add(link);
                }
                link.Weight = paper.Weight;
                link.IsRequired = paper.IsRequired;
            }
        }
        await SaveOrConflictAsync(db, ct);
        return null;
    }
}
