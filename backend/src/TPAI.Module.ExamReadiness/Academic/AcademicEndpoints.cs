using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>Academic Manager slice: auth, schools/offerings, RuleSets, tracks/components, taxonomy. All mutations require ACADEMIC_MANAGER/PLATFORM_ADMIN.</summary>
public static class AcademicEndpoints
{
    public static IEndpointRouteBuilder MapAcademicEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/academic").WithTags("Academic Manager (Main Flow 1)");

        BlueprintFlow.Map(group);
        group.MapPost("/auth/login", async (LoginRequest body, AcademicAuthService auth, SignedTokenService tokens, AcademicAuthOptions options, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Email) || string.IsNullOrWhiteSpace(body.Password))
                return Validation("Email và mật khẩu là bắt buộc.");
            var principal = await auth.AuthenticateAsync(body.Email, body.Password, ct);
            if (principal is null) return Error(401, "Thông tin đăng nhập không đúng hoặc tài khoản bị khóa.", "UNAUTHORIZED");
            if (!principal.IsAcademicManager) return Error(403, "Tài khoản không có vai trò Quản lý học thuật.", "FORBIDDEN");
            var (token, expires) = auth.IssueToken(principal, TimeSpan.FromHours(Math.Max(1, options.TokenHours)));
            await AuditQuietlyAsync(auth, principal.UserId, "ACADEMIC_LOGIN", "users", principal.UserId, new { }, ct);
            return Results.Ok(new { accessToken = token, expiresAt = expires, user = PublicUser(principal) });
        });

        group.MapGet("/me", async (HttpContext http, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct);
            return error ?? Results.Ok(PublicUser(principal!));
        });

        // ---- Schools & offerings ----
        group.MapGet("/schools", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.Schools.AsNoTracking().OrderBy(s => s.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicSchool));
        });

        group.MapPost("/schools", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, SchoolRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 500)) return Validation("Mã trường (1-64 ký tự) và tên trường là bắt buộc.");
            if (body.SchoolType is not null and not ("UNKNOWN" or "OTHER" or "GENERAL" or "SPECIALIZED")) return Validation("schoolType phải thuộc UNKNOWN/OTHER/GENERAL/SPECIALIZED (CK_schools_school_type).");
            if (await db.Schools.AnyAsync(s => s.Code == body.Code.Trim(), ct)) return Conflict("Mã trường đã tồn tại (UQ_schools_code).");
            var school = new School { Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), ProvinceCode = body.ProvinceCode, Address = body.Address, SchoolType = body.SchoolType, ManagingAuthority = body.ManagingAuthority, LevelCode = body.LevelCode?.Trim().ToUpperInvariant() ?? "OTHER", IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
            db.Schools.Add(school);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "SCHOOL_CREATED", "schools", school.Id, new { school.Code }, ct);
            return Results.Created($"/api/academic/schools/{school.Id}", PublicSchool(school));
        });

        group.MapPatch("/schools/{id:guid}", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, SchoolPatchRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var school = await db.Schools.FirstOrDefaultAsync(s => s.Id == id, ct);
            if (school is null) return NotFound("Trường");
            if (body.Name is not null) { if (!NonEmpty(body.Name, 500)) return Validation("Tên trường không hợp lệ."); school.Name = body.Name.Trim(); }
            if (body.ProvinceCode is not null) school.ProvinceCode = body.ProvinceCode;
            if (body.Address is not null) school.Address = body.Address;
            if (body.SchoolType is not null) { if (body.SchoolType is not ("UNKNOWN" or "OTHER" or "GENERAL" or "SPECIALIZED")) return Validation("schoolType không hợp lệ."); school.SchoolType = body.SchoolType; }
            if (body.LevelCode is not null) school.LevelCode = body.LevelCode.Trim().ToUpperInvariant();
            if (body.IsActive is not null) school.IsActive = body.IsActive.Value;
            school.UpdatedAt = DateTime.UtcNow;
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "SCHOOL_UPDATED", "schools", school.Id, new { school.Code }, ct);
            return Results.Ok(PublicSchool(school));
        });

        group.MapGet("/schools/{id:guid}/offerings", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.Schools.AnyAsync(s => s.Id == id, ct)) return NotFound("Trường");
            var rows = await db.SchoolExamOfferings.AsNoTracking().Where(o => o.SchoolId == id).ToListAsync(ct);
            return Results.Ok(rows.Select(o => new { o.Id, o.SchoolId, o.ExamTrackId, o.IsActive, o.CreatedAt }));
        });

        group.MapPost("/schools/{id:guid}/offerings", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, OfferingRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.Schools.AnyAsync(s => s.Id == id, ct)) return NotFound("Trường");
            var offeringTrack = await db.ExamTracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == body.ExamTrackId, ct);
            if (offeringTrack is null) return Validation("examTrackId không tồn tại.");
            var offeringRule = await db.AdmissionRuleSets.AsNoTracking().FirstOrDefaultAsync(r => r.Id == offeringTrack.RuleSetId, ct);
            if (offeringRule is null) return Validation("RuleSet của track không tồn tại.");
            if (offeringRule.Status != "DRAFT") return Conflict("Không thêm offering vào cấu hình tuyển sinh đã xuất bản.");
            if (await BlueprintFlow.Managed(db, body.ExamTrackId, ct)) return Conflict("Cấu hình thuộc quy trình biên soạn.");
            if (await db.SchoolExamOfferings.AnyAsync(o => o.SchoolId == id && o.ExamTrackId == body.ExamTrackId, ct)) return Conflict("Trường đã có offering cho track này (UQ_school_exam_offerings_school_track).");
            var offering = new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = id, ExamTrackId = body.ExamTrackId, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow };
            db.SchoolExamOfferings.Add(offering);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "OFFERING_CREATED", "school_exam_offerings", offering.Id, new { offering.ExamTrackId }, ct);
            return Results.Created($"/api/academic/schools/{id}/offerings", new { offering.Id, offering.SchoolId, offering.ExamTrackId, offering.IsActive });
        });

        // ---- RuleSets ----
        group.MapGet("/rulesets", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.AdmissionRuleSets.AsNoTracking().OrderByDescending(r => r.AcademicYear).ThenBy(r => r.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicRuleSet));
        });

        group.MapPost("/rulesets", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, RuleSetRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var validation = ValidateRuleSet(body); if (validation is not null) return validation;
            var ruleSet = new AdmissionRuleSet
            {
                Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), VersionNo = body.VersionNo ?? 1,
                AcademicYear = body.AcademicYear, ScopeType = body.ScopeType, ProvinceCode = body.ProvinceCode,
                TargetSchoolName = body.TargetSchoolName, SourceReference = body.SourceReference, ReadinessLevelsJson = body.ReadinessLevelsJson,
                Status = "DRAFT", EffectiveFrom = body.EffectiveFrom, EffectiveTo = body.EffectiveTo, IsPilot = body.IsPilot ?? false, CreatedAt = DateTime.UtcNow
            };
            db.AdmissionRuleSets.Add(ruleSet);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "RULESET_CREATED", "admission_rule_sets", ruleSet.Id, new { ruleSet.Code, ruleSet.VersionNo }, ct);
            return Results.Created($"/api/academic/rulesets/{ruleSet.Id}", PublicRuleSet(ruleSet));
        });

        group.MapPatch("/rulesets/{id:guid}", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, RuleSetRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var ruleSet = await db.AdmissionRuleSets.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (ruleSet is null) return NotFound("RuleSet");
            if (ruleSet.Code.StartsWith("BP-") && await BlueprintFlow.Managed(db, ruleSet.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (ruleSet.Status != "DRAFT") return Conflict("Chỉ sửa RuleSet ở trạng thái DRAFT; bản đã xuất bản là bất biến (hãy tạo version mới).");
            var validation = ValidateRuleSet(body); if (validation is not null) return validation;
            ruleSet.Name = body.Name.Trim(); ruleSet.AcademicYear = body.AcademicYear; ruleSet.ScopeType = body.ScopeType;
            ruleSet.ProvinceCode = body.ProvinceCode; ruleSet.TargetSchoolName = body.TargetSchoolName; ruleSet.SourceReference = body.SourceReference;
            ruleSet.ReadinessLevelsJson = body.ReadinessLevelsJson; ruleSet.EffectiveFrom = body.EffectiveFrom; ruleSet.EffectiveTo = body.EffectiveTo;
            if (body.IsPilot is not null) ruleSet.IsPilot = body.IsPilot.Value;
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "RULESET_UPDATED", "admission_rule_sets", id, new { ruleSet.Code }, ct);
            return Results.Ok(PublicRuleSet(ruleSet));
        });

        group.MapPost("/rulesets/{id:guid}/publish", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var ruleSet = await db.AdmissionRuleSets.FirstOrDefaultAsync(r => r.Id == id, ct);
            if (ruleSet is null) return NotFound("RuleSet");
            if (await BlueprintFlow.Managed(db, ruleSet.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (ruleSet.Status != "DRAFT") return Conflict($"Không thể xuất bản RuleSet đang ở trạng thái {ruleSet.Status}.");
            var trackIds = await db.ExamTracks.AsNoTracking()
                .Where(track => track.RuleSetId == id && track.IsActive)
                .Select(track => track.Id)
                .ToListAsync(ct);
            if (trackIds.Count == 0) return Conflict("RuleSet cần ít nhất một track hoạt động trước khi xuất bản.");
            var trackLinks = await db.ExamTrackComponents.AsNoTracking()
                .Where(link => trackIds.Contains(link.ExamTrackId) && link.IsActive)
                .ToListAsync(ct);
            if (trackIds.Any(trackId => !trackLinks.Any(link => link.ExamTrackId == trackId)))
                return Conflict("Mỗi track hoạt động cần ít nhất một exam component.");
            var componentIds = trackLinks.Select(link => link.ExamComponentId).Distinct().ToArray();
            if (await db.ExamComponentCurricula.AsNoTracking()
                    .Where(link => componentIds.Contains(link.ExamComponentId) && link.IsActive)
                    .Select(link => link.ExamComponentId)
                    .Distinct()
                    .CountAsync(ct) != componentIds.Length)
                return Conflict("Mỗi exam component cần ít nhất một curriculum hoạt động trước khi xuất bản.");
            ruleSet.Status = "PUBLISHED"; ruleSet.PublishedAt = DateTime.UtcNow; ruleSet.PublishedBy = principal!.UserId;
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal.UserId, "RULESET_PUBLISHED", "admission_rule_sets", id, new { ruleSet.Code }, ct);
            return Results.Ok(PublicRuleSet(ruleSet));
        });

        // ---- Exam tracks & reusable components ----
        group.MapGet("/tracks", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.ExamTracks.AsNoTracking().OrderBy(t => t.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(t => new { t.Id, t.RuleSetId, t.Code, t.Name, t.TargetSchoolGroup, t.IsActive }));
        });

        group.MapPost("/tracks", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, TrackRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400)) return Validation("Mã và tên track là bắt buộc.");
            var ruleSet = await db.AdmissionRuleSets.AsNoTracking().FirstOrDefaultAsync(r => r.Id == body.RuleSetId, ct);
            if (ruleSet is null) return Validation("ruleSetId không tồn tại.");
            if (ruleSet.Status != "DRAFT") return Conflict("Chỉ thêm track vào RuleSet DRAFT; bản đã xuất bản là bất biến.");
            if (await db.ExamTracks.AnyAsync(t => t.RuleSetId == body.RuleSetId && t.Code == body.Code.Trim(), ct)) return Conflict("Mã track đã tồn tại trong RuleSet này (UQ_exam_track_ruleset_code).");
            var track = new ExamTrack { Id = Guid.NewGuid(), RuleSetId = body.RuleSetId, Code = body.Code.Trim(), Name = body.Name.Trim(), TargetSchoolGroup = body.TargetSchoolGroup, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow };
            db.ExamTracks.Add(track);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "TRACK_CREATED", "exam_tracks", track.Id, new { track.Code }, ct);
            return Results.Created($"/api/academic/tracks/{track.Id}", new { track.Id, track.RuleSetId, track.Code, track.Name, track.TargetSchoolGroup, track.IsActive });
        });

        group.MapGet("/components", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? subjectId, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            IQueryable<ExamComponent> query = db.ExamComponents.AsNoTracking().Where(c => c.IsActive);
            if (subjectId is not null) query = query.Where(c => c.SubjectId == subjectId.Value);
            var rows = await query.OrderBy(c => c.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicComponent));
        });

        group.MapPost("/components", async (HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var validation = await ValidateComponentAsync(db, learning, body, ct);
            if (validation is not null) return validation;
            var component = NewComponent(body);
            db.ExamComponents.Add(component);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "COMPONENT_CREATED", "exam_components", component.Id, new { component.Code, component.ExamType, component.AuthorityScope }, ct);
            return Results.Created($"/api/academic/components/{component.Id}", PublicComponent(component));
        });

        group.MapGet("/tracks/{id:guid}/components", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamTracks.AnyAsync(t => t.Id == id, ct)) return NotFound("Exam track");
            var rows = await (from link in db.ExamTrackComponents.AsNoTracking()
                              join component in db.ExamComponents.AsNoTracking() on link.ExamComponentId equals component.Id
                              where link.ExamTrackId == id && link.IsActive
                              orderby link.DisplayOrder, component.Code
                              select new { Component = component, Link = link }).ToListAsync(ct);
            return Results.Ok(rows.Select(row => PublicTrackComponent(row.Component, row.Link)));
        });

        group.MapPost("/tracks/{id:guid}/components", async (Guid id, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var trackError = await EnsureTrackDraftAsync(db, id, ct);
            if (trackError is not null) return trackError;
            var validation = await ValidateComponentAsync(db, learning, body, ct);
            if (validation is not null) return validation;
            var component = await FindComponentByIdentityAsync(db, body, ct);
            if (component is null)
            {
                component = NewComponent(body);
                db.ExamComponents.Add(component);
            }
            else if (!component.IsActive) return Conflict("Exam component đã ngừng hoạt động.");
            var weight = body.Weight ?? 1m;
            if (weight <= 0) return Validation("weight phải > 0.");
            var displayOrder = body.DisplayOrder ?? (await db.ExamTrackComponents.Where(x => x.ExamTrackId == id).MaxAsync(x => (int?)x.DisplayOrder, ct) ?? 0) + 1;
            if (await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == id && x.ExamComponentId == component.Id, ct))
                return Conflict("Track đã gán component này (UQ_track_component).");
            if (await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == id && x.DisplayOrder == displayOrder, ct))
                return Conflict("Display order đã tồn tại trong track.");
            db.ExamTrackComponents.Add(new ExamTrackComponent
            {
                Id = Guid.NewGuid(), ExamTrackId = id,
                ExamComponentId = component.Id, Weight = weight, IsRequired = body.IsRequired ?? true,
                DisplayOrder = displayOrder, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow
            });
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "TRACK_COMPONENT_LINKED", "exam_track_components", component.Id, new { trackId = id, component.Code, weight }, ct);
            var link = await db.ExamTrackComponents.AsNoTracking().SingleAsync(x => x.ExamTrackId == id && x.ExamComponentId == component.Id, ct);
            return Results.Created($"/api/academic/tracks/{id}/components/{component.Id}", PublicTrackComponent(component, link));
        });

        group.MapPost("/tracks/{trackId:guid}/components/{componentId:guid}", async (Guid trackId, Guid componentId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, TrackComponentRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var trackError = await EnsureTrackDraftAsync(db, trackId, ct);
            if (trackError is not null) return trackError;
            if (body.Weight <= 0 || body.DisplayOrder <= 0) return Validation("weight và displayOrder phải > 0.");
            var component = await db.ExamComponents.AsNoTracking().FirstOrDefaultAsync(c => c.Id == componentId && c.IsActive, ct);
            if (component is null) return NotFound("Exam component");
            if (await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == trackId && x.ExamComponentId == componentId, ct))
                return Conflict("Track đã gán component này (UQ_track_component).");
            if (await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == trackId && x.DisplayOrder == body.DisplayOrder, ct))
                return Conflict("Display order đã tồn tại trong track.");
            var link = new ExamTrackComponent
            {
                Id = Guid.NewGuid(), ExamTrackId = trackId, ExamComponentId = componentId, Weight = body.Weight,
                IsRequired = body.IsRequired ?? true, DisplayOrder = body.DisplayOrder, IsActive = body.IsActive ?? true,
                CreatedAt = DateTime.UtcNow
            };
            db.ExamTrackComponents.Add(link);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "TRACK_COMPONENT_LINKED", "exam_track_components", link.Id, new { trackId, componentId }, ct);
            return Results.Created($"/api/academic/tracks/{trackId}/components/{componentId}", PublicTrackComponent(component, link));
        });

        group.MapGet("/components/{componentId:guid}/skills", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
            await ListComponentSkills(componentId, http, db, learning, auth, tokens, ct));

        group.MapPost("/components/{componentId:guid}/skills", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentSkillRequest body, CancellationToken ct) =>
            await LinkComponentSkill(componentId, null, http, db, learning, auth, tokens, body, ct));

        group.MapGet("/tracks/{trackId:guid}/components/{componentId:guid}/skills", async (Guid trackId, Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == trackId && x.ExamComponentId == componentId, ct)) return NotFound("Exam component");
            return await ListComponentSkills(componentId, http, db, learning, auth, tokens, ct, alreadyAuthorized: true);
        });

        group.MapPost("/tracks/{trackId:guid}/components/{componentId:guid}/skills", async (Guid trackId, Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentSkillRequest body, CancellationToken ct) =>
            await LinkComponentSkill(componentId, trackId, http, db, learning, auth, tokens, body, ct));

        group.MapGet("/components/{componentId:guid}/curricula", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId, ct)) return NotFound("Exam component");
            var rows = await (from link in db.ExamComponentCurricula.AsNoTracking()
                              join curriculum in db.CurriculumVersions.AsNoTracking() on link.CurriculumVersionId equals curriculum.Id
                              where link.ExamComponentId == componentId && link.IsActive
                              orderby link.IsPrimary descending, curriculum.VersionNo descending
                              select new { link.Id, link.ExamComponentId, link.CurriculumVersionId, link.IsPrimary, link.IsActive, curriculum.Code, curriculum.Name, curriculum.VersionNo, curriculum.Status }).ToListAsync(ct);
            return Results.Ok(rows);
        });

        group.MapPost("/components/{componentId:guid}/curricula", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, ComponentCurriculumRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId, ct)) return NotFound("Exam component");
            var curriculum = await db.CurriculumVersions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == body.CurriculumVersionId, ct);
            if (curriculum is null) return Validation("curriculumVersionId không tồn tại.");
            var inPublishedRuleSet = await (from componentLink in db.ExamTrackComponents
                                            join track in db.ExamTracks on componentLink.ExamTrackId equals track.Id
                                            join rule in db.AdmissionRuleSets on track.RuleSetId equals rule.Id
                                            where componentLink.ExamComponentId == componentId && rule.Status == "PUBLISHED"
                                            select componentLink.Id).AnyAsync(ct);
            if (inPublishedRuleSet && (curriculum.Status != "DRAFT" || body.IsPrimary))
                return Conflict("Component đã được dùng trong RuleSet xuất bản; chỉ được gắn thêm curriculum DRAFT không chính để chuẩn bị phiên bản mới, không thay đổi cấu hình đã xuất bản.");
            if (await db.ExamComponentCurricula.AnyAsync(x => x.ExamComponentId == componentId && x.CurriculumVersionId == body.CurriculumVersionId, ct))
                return Conflict("Chương trình đã được gắn với component này.");
            if (body.IsPrimary && await db.ExamComponentCurricula.AnyAsync(x => x.ExamComponentId == componentId && x.IsPrimary && x.IsActive, ct))
                return Conflict("Component đã có curriculum chính; hãy tạo bản draft mới rồi thay thế có kiểm soát.");
            var link = new ExamComponentCurriculum { Id = Guid.NewGuid(), ExamComponentId = componentId, CurriculumVersionId = body.CurriculumVersionId, IsPrimary = body.IsPrimary, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow };
            db.ExamComponentCurricula.Add(link);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "COMPONENT_CURRICULUM_LINKED", "exam_component_curricula", link.Id, new { componentId, body.CurriculumVersionId }, ct);
            return Results.Created($"/api/academic/components/{componentId}/curricula", new { link.Id, link.ExamComponentId, link.CurriculumVersionId, link.IsPrimary, link.IsActive });
        });

        group.MapGet("/components/{componentId:guid}/historical-papers", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId, ct)) return NotFound("Exam component");
            var rows = await db.PastExamPapers.AsNoTracking().Where(p => p.ComponentId == componentId).OrderByDescending(p => p.ExamYear).ThenBy(p => p.PaperCode).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicPastPaper));
        });

        group.MapPost("/components/{componentId:guid}/historical-papers", async (Guid componentId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, PastExamPaperRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId, ct)) return NotFound("Exam component");
            if (body.ExamYear is < 2000 or > 2100 || string.IsNullOrWhiteSpace(body.PaperCode) && string.IsNullOrWhiteSpace(body.SessionCode))
                return Validation("examYear phải thuộc 2000..2100 và cần paperCode hoặc sessionCode.");
            if (body.SourceMaterialId is not null && !await db.LearningMaterials.AnyAsync(m => m.Id == body.SourceMaterialId, ct))
                return Validation("sourceMaterialId không tồn tại.");
            if (body.ProvenanceJson is not null && !IsValidJson(body.ProvenanceJson))
                return Validation("provenanceJson phải là JSON hợp lệ.");
            if (await db.PastExamPapers.AnyAsync(p => p.ComponentId == componentId && p.ExamYear == body.ExamYear && p.SessionCode == body.SessionCode && p.PaperCode == body.PaperCode, ct))
                return Conflict("Historical paper đã tồn tại cho component này.");
            var paper = new PastExamPaper
            {
                Id = Guid.NewGuid(), ComponentId = componentId, ExamYear = body.ExamYear, SessionCode = body.SessionCode?.Trim(),
                PaperCode = body.PaperCode?.Trim(), AuthorityName = body.AuthorityName?.Trim(), ExamVersion = body.ExamVersion?.Trim(),
                SourceMaterialId = body.SourceMaterialId, SourceCitation = body.SourceCitation?.Trim(), ProvenanceJson = body.ProvenanceJson,
                ApprovalStatus = "DRAFT", CreatedAt = DateTime.UtcNow
            };
            db.PastExamPapers.Add(paper);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "PAST_EXAM_PAPER_CREATED", "past_exam_papers", paper.Id, new { componentId, paper.ExamYear, paper.PaperCode }, ct);
            return Results.Created($"/api/academic/components/{componentId}/historical-papers/{paper.Id}", PublicPastPaper(paper));
        });

        // ---- Shared academic taxonomy (Learning-owned tables) ----
        group.MapGet("/subjects", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.Subjects.AsNoTracking().OrderBy(s => s.Code).ToListAsync(ct);
            return Results.Ok(rows.Select(s => new { s.Id, s.Code, s.Name, s.IsActive }));
        });
        group.MapPost("/subjects", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, TaxonomySubjectRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 300)) return Validation("Mã và tên môn học là bắt buộc.");
            if (await db.Subjects.AnyAsync(s => s.Code == body.Code.Trim(), ct)) return Conflict("Mã môn học đã tồn tại.");
            var subject = new Subject { Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), IsActive = body.IsActive ?? true };
            db.Subjects.Add(subject); await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "SUBJECT_CREATED", "subjects", subject.Id, new { subject.Code }, ct);
            return Results.Created($"/api/academic/subjects", new { subject.Id, subject.Code, subject.Name, subject.IsActive });
        });
        group.MapGet("/domains", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? subjectId, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            IQueryable<KnowledgeDomain> query = db.KnowledgeDomains.AsNoTracking();
            if (subjectId is not null) query = query.Where(d => d.SubjectId == subjectId.Value);
            var rows = await query.ToListAsync(ct);
            return Results.Ok(rows.Select(d => new { d.Id, d.SubjectId, d.Code, d.Name }));
        });
        group.MapPost("/domains", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, TaxonomyDomainRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 300)) return Validation("Mã và tên domain là bắt buộc.");
            if (!await db.Subjects.AnyAsync(s => s.Id == body.SubjectId, ct)) return Validation("subjectId không tồn tại.");
            if (await db.KnowledgeDomains.AnyAsync(d => d.SubjectId == body.SubjectId && d.Code == body.Code.Trim(), ct)) return Conflict("Mã domain đã tồn tại trong môn học này.");
            var domain = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = body.SubjectId, Code = body.Code.Trim(), Name = body.Name.Trim() };
            db.KnowledgeDomains.Add(domain); await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "DOMAIN_CREATED", "knowledge_domains", domain.Id, new { domain.Code }, ct);
            return Results.Created($"/api/academic/domains", new { domain.Id, domain.SubjectId, domain.Code, domain.Name });
        });
        group.MapGet("/topics", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? domainId, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            IQueryable<KnowledgeTopic> query = db.KnowledgeTopics.AsNoTracking();
            if (domainId is not null) query = query.Where(t => t.DomainId == domainId.Value);
            var rows = await query.ToListAsync(ct);
            return Results.Ok(rows.Select(t => new { t.Id, t.DomainId, t.Code, t.Name }));
        });
        group.MapPost("/topics", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, TaxonomyTopicRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 300)) return Validation("Mã và tên chủ đề là bắt buộc.");
            if (!await db.KnowledgeDomains.AnyAsync(d => d.Id == body.DomainId, ct)) return Validation("domainId không tồn tại.");
            if (await db.KnowledgeTopics.AnyAsync(t => t.DomainId == body.DomainId && t.Code == body.Code.Trim(), ct)) return Conflict("Mã chủ đề đã tồn tại trong domain này.");
            var topic = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = body.DomainId, Code = body.Code.Trim(), Name = body.Name.Trim() };
            db.KnowledgeTopics.Add(topic); await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "TOPIC_CREATED", "knowledge_topics", topic.Id, new { topic.Code }, ct);
            return Results.Created($"/api/academic/topics", new { topic.Id, topic.DomainId, topic.Code, topic.Name });
        });
        group.MapGet("/skills", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? topicId, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            IQueryable<Skill> query = db.Skills.AsNoTracking();
            if (topicId is not null) query = query.Where(s => s.TopicId == topicId.Value);
            var rows = await query.OrderBy(s => s.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicSkill));
        });
        group.MapPost("/skills", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, SkillRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400)) return Validation("Mã và tên kỹ năng là bắt buộc.");
            if (body.GradeLevel is < 1 or > 12) return Validation("gradeLevel phải thuộc 1..12 (CK_skills_grade).");
            if (body.DifficultyTier is < 1 or > 5) return Validation("difficultyTier phải thuộc 1..5 (CK_skills_difficulty).");
            if (!await db.KnowledgeTopics.AnyAsync(t => t.Id == body.TopicId, ct)) return Validation("topicId không tồn tại.");
            if (await db.Skills.AnyAsync(s => s.Code == body.Code.Trim(), ct)) return Conflict("Mã kỹ năng đã tồn tại.");
            var skill = new Skill { Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), TopicId = body.TopicId, LearningObjective = body.LearningObjective, GradeLevel = body.GradeLevel, Description = body.Description, DifficultyTier = body.DifficultyTier, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow };
            db.Skills.Add(skill); await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "SKILL_CREATED", "skills", skill.Id, new { skill.Code }, ct);
            return Results.Created($"/api/academic/skills", PublicSkill(skill));
        });
        group.MapGet("/skill-prerequisites", async (HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.SkillPrerequisites.AsNoTracking().OrderBy(p => p.CreatedAt).ToListAsync(ct);
            return Results.Ok(rows.Select(p => new { p.Id, p.SkillId, p.PrerequisiteSkillId, p.MinMasteryThreshold, p.CreatedAt }));
        });

        group.MapPost("/skills/{id:guid}/prerequisites", async (Guid id, HttpContext http, LearningDbContext db, AcademicAuthService auth, SignedTokenService tokens, PrerequisiteRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!string.Equals((body.RelationType ?? "PREREQUISITE").Trim(), "PREREQUISITE", StringComparison.OrdinalIgnoreCase))
                return Error(422, "Chỉ quan hệ PREREQUISITE đã được duyệt mới ghi vào đồ thị tiên quyết; RELATED/APPLIES/UNKNOWN được lưu kèm bằng chứng riêng và không ép thành tiên quyết.", "RELATION_NOT_PREREQUISITE");
            var outcome = await SkillPrerequisiteWriter.AddAsync(db, id, body.PrerequisiteSkillId, body.MinMasteryThreshold, ct);
            if (!outcome.Success)
                return Results.Json(new
                {
                    error = outcome.Message,
                    code = outcome.Code,
                    cyclePath = outcome.CyclePath?.Select(step => new { skillId = step.SkillId, label = step.Label }).ToArray(),
                    topologicalOrder = outcome.TopologicalOrder
                }, statusCode: outcome.StatusCode);
            var link = outcome.Link!;
            await AuditQuietlyAsync(auth, principal!.UserId, "SKILL_PREREQUISITE_CREATED", "skill_prerequisites", link.Id,
                new { SkillId = id, body.PrerequisiteSkillId, body.MinMasteryThreshold, outcome.TopologicalOrder }, ct);
            return Results.Created($"/api/academic/skills/{id}/prerequisites", new
            {
                link.Id, link.SkillId, link.PrerequisiteSkillId, link.MinMasteryThreshold,
                cyclePath = Array.Empty<object>(),
                topologicalOrder = outcome.TopologicalOrder
            });
        });

        // ---- Configuration summary (A/B/C/D acceptance shape) ----
        group.MapGet("/configuration-summary", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? schoolId, short? year, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (schoolId is null) return Validation("schoolId là bắt buộc.");
            var school = await db.Schools.AsNoTracking().FirstOrDefaultAsync(s => s.Id == schoolId.Value, ct);
            if (school is null) return NotFound("Trường");
            var offerings = await db.SchoolExamOfferings.AsNoTracking().Where(o => o.SchoolId == schoolId.Value && o.IsActive).ToListAsync(ct);
            var result = new List<object>();
            foreach (var offering in offerings)
            {
                var track = await db.ExamTracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == offering.ExamTrackId, ct);
                if (track is null) continue;
                var ruleSet = await db.AdmissionRuleSets.AsNoTracking().FirstOrDefaultAsync(r => r.Id == track.RuleSetId, ct);
                if (year is not null && ruleSet is not null && ruleSet.AcademicYear != year.Value) continue;
                var components = await (from link in db.ExamTrackComponents.AsNoTracking()
                                        join component in db.ExamComponents.AsNoTracking() on link.ExamComponentId equals component.Id
                                        where link.ExamTrackId == track.Id && link.IsActive
                                        orderby link.DisplayOrder
                                        select new { Component = component, Link = link }).ToListAsync(ct);
                var componentIds = components.Select(x => x.Component.Id).ToArray();
                var curriculumLinks = await (from link in db.ExamComponentCurricula.AsNoTracking()
                                             join curriculum in db.CurriculumVersions.AsNoTracking() on link.CurriculumVersionId equals curriculum.Id
                                             where componentIds.Contains(link.ExamComponentId) && link.IsActive
                                             select new { link.ExamComponentId, link.IsPrimary, Curriculum = curriculum }).ToListAsync(ct);
                var primaryCurriculum = curriculumLinks.Where(x => x.IsPrimary).Select(x => x.Curriculum).OrderByDescending(x => x.VersionNo).FirstOrDefault();
                result.Add(new
                {
                    offeringId = offering.Id,
                    track = new { track.Id, track.Code, track.Name },
                    ruleSet = ruleSet is null ? null : new { ruleSet.Id, ruleSet.Code, ruleSet.VersionNo, ruleSet.AcademicYear, ruleSet.ScopeType, ruleSet.ProvinceCode, ruleSet.Status },
                    curriculum = primaryCurriculum is null ? null : new { primaryCurriculum.Id, primaryCurriculum.Code, primaryCurriculum.Name, primaryCurriculum.VersionNo, primaryCurriculum.Status },
                    components = components.Select(row => PublicTrackComponent(row.Component, row.Link)).ToArray(),
                    curricula = curriculumLinks.Select(row => new { row.ExamComponentId, row.Curriculum.Id, row.Curriculum.Code, row.Curriculum.Name, row.Curriculum.VersionNo, row.Curriculum.Status, row.IsPrimary }).ToArray()
                });
            }
            return Results.Ok(new { school = PublicSchool(school), year, offerings = result });
        });
        return endpoints;
    }

    private static async Task<IResult?> EnsureTrackDraftAsync(ExamReadinessDbContext db, Guid trackId, CancellationToken ct)
    {
        var track = await db.ExamTracks.AsNoTracking().FirstOrDefaultAsync(t => t.Id == trackId, ct);
        if (track is null) return NotFound("Exam track");
        var rule = await db.AdmissionRuleSets.AsNoTracking().FirstOrDefaultAsync(r => r.Id == track.RuleSetId, ct);
        return rule is null ? Validation("RuleSet của track không tồn tại.") :
            rule.Status != "DRAFT" ? Conflict("Track thuộc RuleSet đã xuất bản; cấu hình đã bất biến.") : null;
    }

    private static async Task<IResult?> ValidateComponentAsync(ExamReadinessDbContext db, LearningDbContext learning, ComponentRequest body, CancellationToken ct)
    {
        if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400) || body.MaxScore <= 0)
            return Validation("Mã/tên component và maxScore > 0 là bắt buộc.");
        if (!await learning.Subjects.AnyAsync(s => s.Id == body.SubjectId, ct)) return Validation("subjectId không tồn tại.");
        if (body.ExamFormatJson is not null && !IsValidJson(body.ExamFormatJson)) return Validation("examFormatJson phải là JSON hợp lệ.");
        var scope = (body.AuthorityScope ?? "UNSPECIFIED").Trim().ToUpperInvariant();
        var type = (body.ExamType ?? "COMMON").Trim().ToUpperInvariant();
        if (scope is not ("UNSPECIFIED" or "NATIONAL" or "PROVINCE" or "SCHOOL" or "OTHER")) return Validation("authorityScope không hợp lệ.");
        if (type is not ("COMMON" or "SPECIALIZED" or "SCHOOL_SPECIFIC" or "OTHER")) return Validation("examType không hợp lệ.");
        if (!NonEmpty(body.AuthorityName ?? "UNSPECIFIED", 200) || !NonEmpty(body.ExamVersion ?? "1", 64)) return Validation("authorityName và examVersion không hợp lệ.");
        return null;
    }

    private static async Task<ExamComponent?> FindComponentByIdentityAsync(ExamReadinessDbContext db, ComponentRequest body, CancellationToken ct)
    {
        var scope = (body.AuthorityScope ?? "UNSPECIFIED").Trim().ToUpperInvariant();
        var authority = (body.AuthorityName ?? "UNSPECIFIED").Trim();
        var type = (body.ExamType ?? "COMMON").Trim().ToUpperInvariant();
        var version = (body.ExamVersion ?? "1").Trim();
        return await db.ExamComponents.FirstOrDefaultAsync(c => c.SubjectId == body.SubjectId && c.Code == body.Code.Trim() && c.AuthorityScope == scope
            && c.AuthorityName == authority && c.ExamType == type && c.ExamVersion == version, ct);
    }

    private static ExamComponent NewComponent(ComponentRequest body) => new()
    {
        Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), SubjectId = body.SubjectId,
        AuthorityScope = (body.AuthorityScope ?? "UNSPECIFIED").Trim().ToUpperInvariant(),
        AuthorityName = (body.AuthorityName ?? "UNSPECIFIED").Trim(), ExamType = (body.ExamType ?? "COMMON").Trim().ToUpperInvariant(),
        ExamVersion = (body.ExamVersion ?? "1").Trim(), MaxScore = body.MaxScore, DurationMinutes = body.DurationMinutes,
        QuestionCount = body.QuestionCount, ExamFormatJson = body.ExamFormatJson, IsActive = body.IsActive ?? true
    };

    private static async Task<IResult> ListComponentSkills(Guid componentId, HttpContext http, ExamReadinessDbContext db,
        LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct, bool alreadyAuthorized = false)
    {
        if (!alreadyAuthorized)
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct);
            if (error is not null) return error;
        }
        if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId, ct)) return NotFound("Exam component");
        var links = await db.ExamComponentSkills.AsNoTracking().Where(x => x.ExamComponentId == componentId).ToListAsync(ct);
        var skillIds = links.Select(l => l.SkillId).ToList();
        var skills = await learning.Skills.AsNoTracking().Where(s => skillIds.Contains(s.Id)).Select(s => new { s.Id, s.Code, s.Name }).ToListAsync(ct);
        var map = skills.ToDictionary(s => s.Id);
        return Results.Ok(links.Select(l => new
        {
            l.Id, l.ExamComponentId, l.SkillId, l.PriorityWeight, l.IsRequired,
            SkillCode = map.TryGetValue(l.SkillId, out var sk) ? sk.Code : null,
            SkillName = map.TryGetValue(l.SkillId, out var sk2) ? sk2.Name : null
        }));
    }

    private static async Task<IResult> LinkComponentSkill(Guid componentId, Guid? trackId, HttpContext http, ExamReadinessDbContext db,
        LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentSkillRequest body, CancellationToken ct)
    {
        var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
        var component = await db.ExamComponents.FirstOrDefaultAsync(c => c.Id == componentId, ct);
        if (component is null) return NotFound("Exam component");
        if (trackId is not null && !await db.ExamTrackComponents.AnyAsync(x => x.ExamTrackId == trackId && x.ExamComponentId == componentId, ct))
            return NotFound("Exam component");
        if (!await learning.Skills.AnyAsync(s => s.Id == body.SkillId, ct)) return Validation("skillId không tồn tại.");
        if (body.PriorityWeight <= 0) return Validation("priorityWeight phải > 0 (CK_component_skill_weight).");
        if (await (from componentLink in db.ExamTrackComponents
                   join track in db.ExamTracks on componentLink.ExamTrackId equals track.Id
                   join rule in db.AdmissionRuleSets on track.RuleSetId equals rule.Id
                   where componentLink.ExamComponentId == componentId && rule.Status == "PUBLISHED"
                   select componentLink.Id).AnyAsync(ct))
            return Conflict("Component đã thuộc cấu hình xuất bản; không thể sửa skill dùng chung.");
        if (await db.ExamComponentSkills.AnyAsync(x => x.ExamComponentId == componentId && x.SkillId == body.SkillId, ct))
            return Conflict("Skill đã được gán cho component này (UQ_component_skill).");
        var skillLink = new ExamComponentSkill { Id = Guid.NewGuid(), ExamComponentId = componentId, SkillId = body.SkillId, PriorityWeight = body.PriorityWeight, IsRequired = body.IsRequired ?? false };
        db.ExamComponentSkills.Add(skillLink);
        await SaveOrConflictAsync(db, ct);
        await AuditQuietlyAsync(auth, principal!.UserId, "COMPONENT_SKILL_LINKED", "exam_component_skills", skillLink.Id, new { component.Code, body.SkillId }, ct);
        return Results.Created($"/api/academic/components/{componentId}/skills", new { skillLink.Id, skillLink.ExamComponentId, skillLink.SkillId, skillLink.PriorityWeight, skillLink.IsRequired });
    }

    private static IResult? ValidateRuleSet(RuleSetRequest body)
    {
        if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400)) return Validation("Mã và tên RuleSet là bắt buộc.");
        if (body.AcademicYear is < 2020 or > 2100) return Validation("academicYear phải thuộc 2020..2100 (CK_ruleset_year).");
        if (body.ScopeType is not ("NATIONAL" or "PROVINCE" or "SCHOOL")) return Validation("scopeType phải thuộc NATIONAL/PROVINCE/SCHOOL (CK_ruleset_scope).");
        if (body.ScopeType == "PROVINCE" && string.IsNullOrWhiteSpace(body.ProvinceCode)) return Validation("RuleSet cấp tỉnh cần provinceCode.");
        if (body.ScopeType == "SCHOOL" && string.IsNullOrWhiteSpace(body.TargetSchoolName)) return Validation("RuleSet cấp trường cần targetSchoolName khớp trường đích.");
        if (body.ReadinessLevelsJson is not null && !IsValidJson(body.ReadinessLevelsJson)) return Validation("readinessLevelsJson phải là JSON hợp lệ.");
        if (body.EffectiveFrom is not null && body.EffectiveTo is not null && body.EffectiveTo < body.EffectiveFrom) return Validation("effectiveTo phải >= effectiveFrom (CK_ruleset_effective).");
        return null;
    }

    private static async Task SaveOrConflictAsync(DbContext db, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true
            || ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
            || ex.InnerException?.Message.Contains("2627", StringComparison.Ordinal) == true
            || ex.InnerException?.Message.Contains("2601", StringComparison.Ordinal) == true)
        {
            throw new AcademicConflictException("Dữ liệu trùng khóa duy nhất trong cơ sở dữ liệu.", ex);
        }
    }

    public sealed class AcademicConflictException(string message, Exception inner) : Exception(message, inner);

    private static object PublicUser(AcademicPrincipal p) => new { id = p.UserId, email = p.Email, fullName = p.FullName, roles = p.Roles };
    private static object PublicSchool(School s) => new { s.Id, s.Code, s.Name, s.ProvinceCode, s.Address, s.SchoolType, s.ManagingAuthority, s.LevelCode, s.Verification, s.SourceId, s.SourceProvider, s.SourceUrl, s.SourceUpdatedAt, s.SourceVersion, s.WardCode, s.VerifiedBy, s.VerifiedAt, s.VerificationNote, s.IsActive, s.CreatedAt, s.UpdatedAt };
    private static object PublicRuleSet(AdmissionRuleSet r) => new { r.Id, r.Code, r.Name, r.VersionNo, r.AcademicYear, r.ScopeType, r.ProvinceCode, r.TargetSchoolName, r.SourceReference, r.Status, r.EffectiveFrom, r.EffectiveTo, r.IsPilot, r.PublishedAt, r.PublishedBy, r.CreatedAt };
    private static object PublicComponent(ExamComponent c) => new { c.Id, c.Code, c.Name, c.SubjectId, c.AuthorityScope, c.AuthorityName, c.ExamType, c.ExamVersion, c.MaxScore, c.DurationMinutes, c.QuestionCount, c.ExamFormatJson, c.IsActive };
    private static object PublicTrackComponent(ExamComponent c, ExamTrackComponent link) => new
    {
        c.Id,
        trackId = link.ExamTrackId,
        c.Code,
        c.Name,
        c.SubjectId,
        c.AuthorityScope,
        c.AuthorityName,
        c.ExamType,
        c.ExamVersion,
        c.MaxScore,
        c.DurationMinutes,
        c.QuestionCount,
        c.ExamFormatJson,
        isActive = link.IsActive,
        componentIsActive = c.IsActive,
        weight = link.Weight,
        link.IsRequired,
        displayOrder = link.DisplayOrder
    };
    private static object PublicPastPaper(PastExamPaper p) => new { p.Id, p.ComponentId, p.ExamYear, p.SessionCode, p.PaperCode, p.AuthorityName, p.ExamVersion, p.SourceMaterialId, p.SourceCitation, p.ProvenanceJson, p.ApprovalStatus, p.CreatedAt };
    private static object PublicSkill(Skill s) => new { s.Id, s.Code, s.Name, s.TopicId, s.LearningObjective, s.GradeLevel, s.DifficultyTier, s.IsActive };

    public sealed record LoginRequest(string Email, string Password);
    public sealed record SchoolRequest(string Code, string Name, string? ProvinceCode, string? Address, string? SchoolType, string? ManagingAuthority, bool? IsActive, string? LevelCode = null);
    public sealed record SchoolPatchRequest(string? Name, string? ProvinceCode, string? Address, string? SchoolType, bool? IsActive, string? LevelCode = null);
    public sealed record OfferingRequest(Guid ExamTrackId, bool? IsActive);
    public sealed record RuleSetRequest(string Code, string Name, int? VersionNo, short AcademicYear, string ScopeType, string? ProvinceCode, string? TargetSchoolName, string? SourceReference, string? ReadinessLevelsJson, DateOnly? EffectiveFrom, DateOnly? EffectiveTo, bool? IsPilot);
    public sealed record TrackRequest(Guid RuleSetId, string Code, string Name, string? TargetSchoolGroup, bool? IsActive);
    public sealed record ComponentRequest(string Code, string Name, Guid SubjectId, decimal MaxScore, short? DurationMinutes, int? QuestionCount, string? ExamFormatJson, bool? IsActive, string? AuthorityScope = null, string? AuthorityName = null, string? ExamType = null, string? ExamVersion = null, decimal? Weight = null, int? DisplayOrder = null, bool? IsRequired = null);
    public sealed record TrackComponentRequest(decimal Weight, int DisplayOrder, bool? IsRequired, bool? IsActive);
    public sealed record ComponentSkillRequest(Guid SkillId, decimal PriorityWeight, bool? IsRequired);
    public sealed record ComponentCurriculumRequest(Guid CurriculumVersionId, bool IsPrimary, bool? IsActive = null);
    public sealed record PastExamPaperRequest(short ExamYear, string? SessionCode, string? PaperCode, string? AuthorityName, string? ExamVersion, Guid? SourceMaterialId, string? SourceCitation, string? ProvenanceJson);
    public sealed record TaxonomySubjectRequest(string Code, string Name, bool? IsActive);
    public sealed record TaxonomyDomainRequest(Guid SubjectId, string Code, string Name);
    public sealed record TaxonomyTopicRequest(Guid DomainId, string Code, string Name);
    public sealed record SkillRequest(string Code, string Name, Guid TopicId, string? LearningObjective, byte GradeLevel, string? Description, byte DifficultyTier, bool? IsActive);
    public sealed record PrerequisiteRequest(Guid PrerequisiteSkillId, decimal MinMasteryThreshold, string? RelationType = "PREREQUISITE");
}
