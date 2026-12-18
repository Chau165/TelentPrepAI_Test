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
            var school = new School { Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), ProvinceCode = body.ProvinceCode, Address = body.Address, SchoolType = body.SchoolType, ManagingAuthority = body.ManagingAuthority, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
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
            if (!await db.ExamTracks.AnyAsync(t => t.Id == body.ExamTrackId, ct)) return Validation("examTrackId không tồn tại.");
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
            if (ruleSet.Code.StartsWith("BP-") && await BlueprintFlow.Managed(db, ruleSet.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (ruleSet.Status != "DRAFT") return Conflict($"Không thể xuất bản RuleSet đang ở trạng thái {ruleSet.Status}.");
            ruleSet.Status = "PUBLISHED"; ruleSet.PublishedAt = DateTime.UtcNow; ruleSet.PublishedBy = principal!.UserId;
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal.UserId, "RULESET_PUBLISHED", "admission_rule_sets", id, new { ruleSet.Code }, ct);
            return Results.Ok(PublicRuleSet(ruleSet));
        });

        // ---- Exam tracks & components ----
        group.MapGet("/tracks", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.ExamTracks.AsNoTracking().OrderBy(t => t.Code).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(t => new { t.Id, t.RuleSetId, t.Code, t.Name, t.TargetSchoolGroup, t.CurriculumVersionId, t.IsActive }));
        });

        group.MapPost("/tracks", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, TrackRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400)) return Validation("Mã và tên track là bắt buộc.");
            if (!await db.AdmissionRuleSets.AnyAsync(r => r.Id == body.RuleSetId, ct)) return Validation("ruleSetId không tồn tại.");
            if (await BlueprintFlow.Managed(db, body.RuleSetId, ct)) return Conflict("Cấu hình thuộc quy trình biên soạn.");
            if (body.CurriculumVersionId is not null && !await db.CurriculumVersions.AnyAsync(c => c.Id == body.CurriculumVersionId, ct)) return Validation("curriculumVersionId không tồn tại.");
            if (await db.ExamTracks.AnyAsync(t => t.RuleSetId == body.RuleSetId && t.Code == body.Code.Trim(), ct)) return Conflict("Mã track đã tồn tại trong RuleSet này (UQ_exam_track_ruleset_code).");
            var track = new ExamTrack { Id = Guid.NewGuid(), RuleSetId = body.RuleSetId, Code = body.Code.Trim(), Name = body.Name.Trim(), TargetSchoolGroup = body.TargetSchoolGroup, CurriculumVersionId = body.CurriculumVersionId, IsActive = body.IsActive ?? true, CreatedAt = DateTime.UtcNow };
            db.ExamTracks.Add(track);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "TRACK_CREATED", "exam_tracks", track.Id, new { track.Code }, ct);
            return Results.Created($"/api/academic/tracks/{track.Id}", new { track.Id, track.RuleSetId, track.Code, track.Name, track.CurriculumVersionId, track.IsActive });
        });

        group.MapGet("/tracks/{id:guid}/components", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamTracks.AnyAsync(t => t.Id == id, ct)) return NotFound("Exam track");
            var rows = await db.ExamComponents.AsNoTracking().Where(c => c.ExamTrackId == id).OrderBy(c => c.DisplayOrder).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicComponent));
        });

        group.MapPost("/tracks/{id:guid}/components", async (Guid id, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamTracks.AnyAsync(t => t.Id == id, ct)) return NotFound("Exam track");
            if (await BlueprintFlow.Managed(db, id, ct)) return Conflict("Cấu hình thuộc quy trình biên soạn.");
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400) || body.Weight <= 0 || body.MaxScore <= 0) return Validation("Mã/tên component bắt buộc; weight và maxScore phải > 0.");
            if (!await learning.Subjects.AnyAsync(s => s.Id == body.SubjectId, ct)) return Validation("subjectId không tồn tại.");
            if (body.ExamFormatJson is not null && !IsValidJson(body.ExamFormatJson)) return Validation("examFormatJson phải là JSON hợp lệ.");
            if (await db.ExamComponents.AnyAsync(c => c.ExamTrackId == id && c.Code == body.Code.Trim(), ct)) return Conflict("Mã component đã tồn tại trong track (UQ_component_track_code).");
            var component = new ExamComponent { Id = Guid.NewGuid(), ExamTrackId = id, Code = body.Code.Trim(), Name = body.Name.Trim(), SubjectId = body.SubjectId, Weight = body.Weight, MaxScore = body.MaxScore, DurationMinutes = body.DurationMinutes, QuestionCount = body.QuestionCount, ExamFormatJson = body.ExamFormatJson, IsActive = body.IsActive ?? true, DisplayOrder = body.DisplayOrder ?? 1 };
            db.ExamComponents.Add(component);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "COMPONENT_CREATED", "exam_components", component.Id, new { component.Code }, ct);
            return Results.Created($"/api/academic/tracks/{id}/components", PublicComponent(component));
        });

        group.MapGet("/tracks/{trackId:guid}/components/{componentId:guid}/skills", async (Guid trackId, Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.ExamComponents.AnyAsync(c => c.Id == componentId && c.ExamTrackId == trackId, ct)) return NotFound("Exam component");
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
        });

        group.MapPost("/tracks/{trackId:guid}/components/{componentId:guid}/skills", async (Guid trackId, Guid componentId, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, ComponentSkillRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var component = await db.ExamComponents.FirstOrDefaultAsync(c => c.Id == componentId && c.ExamTrackId == trackId, ct);
            if (component is null) return NotFound("Exam component");
            if (!await learning.Skills.AnyAsync(s => s.Id == body.SkillId, ct)) return Validation("skillId không tồn tại.");
            if (await BlueprintFlow.Managed(db, trackId, ct)) return Conflict("Cấu hình thuộc quy trình biên soạn.");
            if (body.PriorityWeight <= 0) return Validation("priorityWeight phải > 0 (CK_component_skill_weight).");
            if (await db.ExamComponentSkills.AnyAsync(x => x.ExamComponentId == componentId && x.SkillId == body.SkillId, ct)) return Conflict("Skill đã được gán cho component này (UQ_component_skill).");
            var link = new ExamComponentSkill { Id = Guid.NewGuid(), ExamComponentId = componentId, SkillId = body.SkillId, PriorityWeight = body.PriorityWeight, IsRequired = body.IsRequired ?? false };
            db.ExamComponentSkills.Add(link);
            await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "COMPONENT_SKILL_LINKED", "exam_component_skills", link.Id, new { component.Code, body.SkillId }, ct);
            return Results.Created($"/api/academic/tracks/{trackId}/components/{componentId}/skills", new { link.Id, link.ExamComponentId, link.SkillId, link.PriorityWeight, link.IsRequired });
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
            if (!await db.Skills.AnyAsync(s => s.Id == id, ct)) return NotFound("Kỹ năng");
            if (!await db.Skills.AnyAsync(s => s.Id == body.PrerequisiteSkillId, ct)) return Validation("prerequisiteSkillId không tồn tại.");
            if (body.MinMasteryThreshold is < 0 or > 100) return Validation("minMasteryThreshold phải thuộc 0..100 (CK_prereq_threshold).");
            if (await db.SkillPrerequisites.AnyAsync(p => p.SkillId == id && p.PrerequisiteSkillId == body.PrerequisiteSkillId, ct)) return Conflict("Quan hệ tiên quyết đã tồn tại.");
            var edges = await db.SkillPrerequisites.AsNoTracking().Select(p => new { p.SkillId, p.PrerequisiteSkillId }).ToListAsync(ct);
            if (SkillGraph.WouldCreateCycle(id, body.PrerequisiteSkillId, edges.Select(e => (e.SkillId, e.PrerequisiteSkillId))))
                return Validation("Quan hệ tiên quyết này tạo chu trình (DAG bị vi phạm).");
            var link = new SkillPrerequisite { Id = Guid.NewGuid(), SkillId = id, PrerequisiteSkillId = body.PrerequisiteSkillId, MinMasteryThreshold = body.MinMasteryThreshold, CreatedAt = DateTime.UtcNow };
            db.SkillPrerequisites.Add(link); await SaveOrConflictAsync(db, ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "SKILL_PREREQUISITE_CREATED", "skill_prerequisites", link.Id, new { SkillId = id, body.PrerequisiteSkillId }, ct);
            return Results.Created($"/api/academic/skills/{id}/prerequisites", new { link.Id, link.SkillId, link.PrerequisiteSkillId, link.MinMasteryThreshold });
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
                var curriculum = track.CurriculumVersionId is null ? null : await db.CurriculumVersions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == track.CurriculumVersionId.Value, ct);
                var components = await db.ExamComponents.AsNoTracking().Where(c => c.ExamTrackId == track.Id).OrderBy(c => c.DisplayOrder).ToListAsync(ct);
                result.Add(new
                {
                    offeringId = offering.Id,
                    track = new { track.Id, track.Code, track.Name, track.CurriculumVersionId },
                    ruleSet = ruleSet is null ? null : new { ruleSet.Id, ruleSet.Code, ruleSet.VersionNo, ruleSet.AcademicYear, ruleSet.ScopeType, ruleSet.ProvinceCode, ruleSet.Status },
                    curriculum = curriculum is null ? null : new { curriculum.Id, curriculum.Code, curriculum.Name, curriculum.VersionNo, curriculum.Status },
                    components = components.Select(PublicComponent).ToArray()
                });
            }
            return Results.Ok(new { school = PublicSchool(school), year, offerings = result });
        });
        return endpoints;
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
    private static object PublicSchool(School s) => new { s.Id, s.Code, s.Name, s.ProvinceCode, s.Address, s.SchoolType, s.ManagingAuthority, s.IsActive, s.CreatedAt, s.UpdatedAt };
    private static object PublicRuleSet(AdmissionRuleSet r) => new { r.Id, r.Code, r.Name, r.VersionNo, r.AcademicYear, r.ScopeType, r.ProvinceCode, r.TargetSchoolName, r.SourceReference, r.Status, r.EffectiveFrom, r.EffectiveTo, r.IsPilot, r.PublishedAt, r.PublishedBy, r.CreatedAt };
    private static object PublicComponent(ExamComponent c) => new { c.Id, c.ExamTrackId, c.Code, c.Name, c.SubjectId, c.Weight, c.MaxScore, c.DurationMinutes, c.QuestionCount, c.IsActive, c.DisplayOrder };
    private static object PublicSkill(Skill s) => new { s.Id, s.Code, s.Name, s.TopicId, s.LearningObjective, s.GradeLevel, s.DifficultyTier, s.IsActive };

    public sealed record LoginRequest(string Email, string Password);
    public sealed record SchoolRequest(string Code, string Name, string? ProvinceCode, string? Address, string? SchoolType, string? ManagingAuthority, bool? IsActive);
    public sealed record SchoolPatchRequest(string? Name, string? ProvinceCode, string? Address, string? SchoolType, bool? IsActive);
    public sealed record OfferingRequest(Guid ExamTrackId, bool? IsActive);
    public sealed record RuleSetRequest(string Code, string Name, int? VersionNo, short AcademicYear, string ScopeType, string? ProvinceCode, string? TargetSchoolName, string? SourceReference, string? ReadinessLevelsJson, DateOnly? EffectiveFrom, DateOnly? EffectiveTo, bool? IsPilot);
    public sealed record TrackRequest(Guid RuleSetId, string Code, string Name, string? TargetSchoolGroup, Guid? CurriculumVersionId, bool? IsActive);
    public sealed record ComponentRequest(string Code, string Name, Guid SubjectId, decimal Weight, decimal MaxScore, short? DurationMinutes, int? QuestionCount, string? ExamFormatJson, bool? IsActive, int? DisplayOrder);
    public sealed record ComponentSkillRequest(Guid SkillId, decimal PriorityWeight, bool? IsRequired);
    public sealed record TaxonomySubjectRequest(string Code, string Name, bool? IsActive);
    public sealed record TaxonomyDomainRequest(Guid SubjectId, string Code, string Name);
    public sealed record TaxonomyTopicRequest(Guid DomainId, string Code, string Name);
    public sealed record SkillRequest(string Code, string Name, Guid TopicId, string? LearningObjective, byte GradeLevel, string? Description, byte DifficultyTier, bool? IsActive);
    public sealed record PrerequisiteRequest(Guid PrerequisiteSkillId, decimal MinMasteryThreshold);
}
