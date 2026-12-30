using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>Curriculum authoring, source staging/linking/indexing, DeepTutor draft generation, Question Bank review, provider readiness.</summary>
public static class AcademicCurriculumEndpoints
{
    public static IEndpointRouteBuilder MapAcademicCurriculumEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/academic").WithTags("Academic Manager (Main Flow 1)");

        // ---- Curriculum versions & units ----
        group.MapGet("/curricula", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, int? take, int? skip, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await db.CurriculumVersions.AsNoTracking().Where(c => c.CreatedBy == principal!.UserId).OrderByDescending(c => c.CreatedAt).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(PublicCurriculum));
        });

        group.MapPost("/curricula", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CurriculumRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!ValidCode(body.Code) || !NonEmpty(body.Name, 400)) return Validation("Mã và tên chương trình là bắt buộc.");
            var versionNo = body.VersionNo ?? 1;
            if (versionNo < 1) return Validation("versionNo phải >= 1.");
            if (await db.CurriculumVersions.AnyAsync(c => c.Code == body.Code.Trim() && c.VersionNo == versionNo, ct)) return Conflict("Mã+phiên bản chương trình đã tồn tại (UQ_curriculum_version).");
            var curriculum = new CurriculumVersion { Id = Guid.NewGuid(), Code = body.Code.Trim(), Name = body.Name.Trim(), VersionNo = versionNo, Status = "DRAFT", CreatedBy = principal!.UserId, CreatedAt = DateTime.UtcNow };
            db.CurriculumVersions.Add(curriculum);
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal.UserId, "CURRICULUM_CREATED", "curriculum_versions", curriculum.Id, new { curriculum.Code }, ct);
            return Results.Created($"/api/academic/curricula/{curriculum.Id}", PublicCurriculum(curriculum));
        });

        group.MapGet("/curricula/{id:guid}/units", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.CurriculumVersions.AnyAsync(c => c.Id == id && c.CreatedBy == principal!.UserId, ct)) return NotFound("Chương trình");
            var units = await VisibleUnitsAsync(db, id, principal!.UserId, ct);
            var rows = await units.OrderBy(u => u.SortOrder).ToListAsync(ct);
            return Results.Ok(rows.Select(u => new { u.Id, u.CurriculumVersionId, u.ParentUnitId, u.SkillId, u.UnitType, u.Title, u.SortOrder, u.EstimatedMinutes, u.IsActive }));
        });

        group.MapPost("/curricula/{id:guid}/units", async (Guid id, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CurriculumUnitRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var curriculum = await db.CurriculumVersions.FirstOrDefaultAsync(c => c.Id == id && c.CreatedBy == principal!.UserId, ct);
            if (curriculum is null) return NotFound("Chương trình");
            if (await BlueprintFlow.Managed(db, curriculum.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (curriculum.Status != "DRAFT") return Conflict("Chỉ thêm unit vào chương trình DRAFT; bản PUBLISHED là bất biến (hãy clone sang phiên bản mới).");
            if (body.UnitType is not ("LESSON" or "TOPIC" or "CHAPTER")) return Validation("unitType phải thuộc LESSON/TOPIC/CHAPTER (CK_unit_type).");
            if (!NonEmpty(body.Title, 500)) return Validation("Tiêu đề unit là bắt buộc.");
            if (body.EstimatedMinutes is not null and < 1) return Validation("estimatedMinutes phải > 0 khi có giá trị (CK_unit_minutes).");
            if (body.ParentUnitId is not null && !await db.CurriculumUnits.AnyAsync(u => u.Id == body.ParentUnitId && u.CurriculumVersionId == id, ct)) return Validation("parentUnitId không thuộc chương trình này.");
            if (body.SkillId is not null && !await learning.Skills.AnyAsync(s => s.Id == body.SkillId, ct)) return Validation("skillId không tồn tại.");
            var unit = new CurriculumUnit { Id = Guid.NewGuid(), CurriculumVersionId = id, ParentUnitId = body.ParentUnitId, SkillId = body.SkillId, UnitType = body.UnitType, Title = body.Title.Trim(), SortOrder = body.SortOrder ?? 1, EstimatedMinutes = body.EstimatedMinutes, IsActive = body.IsActive ?? true };
            db.CurriculumUnits.Add(unit);
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "CURRICULUM_UNIT_CREATED", "curriculum_units", unit.Id, new { unit.Title }, ct);
            return Results.Created($"/api/academic/curricula/{id}/units", new { unit.Id, unit.CurriculumVersionId, unit.ParentUnitId, unit.SkillId, unit.UnitType, unit.Title, unit.SortOrder, unit.EstimatedMinutes, unit.IsActive });
        });

        group.MapPost("/curricula/{id:guid}/publish", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var curriculum = await db.CurriculumVersions.FirstOrDefaultAsync(c => c.Id == id && c.CreatedBy == principal!.UserId, ct);
            if (curriculum is null) return NotFound("Chương trình");
            if (await BlueprintFlow.Managed(db, curriculum.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (curriculum.Status != "DRAFT") return Conflict($"Không thể xuất bản chương trình đang ở trạng thái {curriculum.Status}.");
            if (!await db.CurriculumUnits.AnyAsync(u => u.CurriculumVersionId == id, ct)) return Validation("Chương trình cần ít nhất một unit trước khi xuất bản.");
            var drafts = await (from lesson in db.LessonContents
                                join unit in db.CurriculumUnits on lesson.CurriculumUnitId equals unit.Id
                                where unit.CurriculumVersionId == id && lesson.ContentJson != null
                                select lesson.ContentJson).ToListAsync(ct);
            foreach (var draft in drafts) LessonQuality.ValidateLegacy(draft!);
            curriculum.Status = "PUBLISHED"; curriculum.PublishedAt = DateTime.UtcNow; curriculum.PublishedBy = principal!.UserId;
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal.UserId, "CURRICULUM_PUBLISHED", "curriculum_versions", id, new { curriculum.Code }, ct);
            return Results.Ok(PublicCurriculum(curriculum));
        });

        group.MapPost("/curricula/{id:guid}/clone", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CloneCurriculumRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var source = await db.CurriculumVersions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id && c.CreatedBy == principal!.UserId, ct);
            if (source is null) return NotFound("Chương trình");
            if (!ValidCode(body.NewCode) || !NonEmpty(body.NewName, 400)) return Validation("newCode/newName là bắt buộc.");
            var versionNo = body.NewVersionNo ?? (await db.CurriculumVersions.Where(c => c.Code == body.NewCode.Trim()).Select(c => (int?)c.VersionNo).MaxAsync(ct) ?? 0) + 1;
            if (await db.CurriculumVersions.AnyAsync(c => c.Code == body.NewCode.Trim() && c.VersionNo == versionNo, ct)) return Conflict("Mã+phiên bản đích đã tồn tại.");
            var clone = new CurriculumVersion { Id = Guid.NewGuid(), Code = body.NewCode.Trim(), Name = body.NewName.Trim(), VersionNo = versionNo, Status = "DRAFT", CreatedBy = principal!.UserId, CreatedAt = DateTime.UtcNow };
            db.CurriculumVersions.Add(clone);
            var units = await VisibleUnitsAsync(db, id, principal!.UserId, ct);
            var sourceUnits = await units.OrderBy(u => u.SortOrder).ToListAsync(ct);
            var idMap = new Dictionary<Guid, Guid>();
            foreach (var u in sourceUnits) idMap[u.Id] = Guid.NewGuid();
            foreach (var u in sourceUnits)
            {
                db.CurriculumUnits.Add(new CurriculumUnit
                {
                    Id = idMap[u.Id], CurriculumVersionId = clone.Id,
                    ParentUnitId = u.ParentUnitId is not null && idMap.TryGetValue(u.ParentUnitId.Value, out var p) ? p : null,
                    SkillId = u.SkillId, UnitType = u.UnitType, Title = u.Title, SortOrder = u.SortOrder,
                    EstimatedMinutes = u.EstimatedMinutes, IsActive = u.IsActive
                });
            }
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal.UserId, "CURRICULUM_CLONED", "curriculum_versions", clone.Id, new { SourceId = id, clone.Code }, ct);
            return Results.Created($"/api/academic/curricula/{clone.Id}", PublicCurriculum(clone));
        });

        // ---- Source upload staging -> link -> DeepTutor index ----
        group.MapGet("/sources", async (HttpContext http, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            http.Response.Headers["Deprecation"] = "true";
            http.Response.Headers["X-Migration-Target"] = "/api/academic/flow/{id}/sources";
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var rows = await staging.ListManifestsAsync(ct);
            return Results.Ok(rows.Where(m => m.FlowId == null && m.UploadedBy == principal!.UserId).OrderByDescending(m => m.CreatedAt).Select(PublicManifest));
        });

        group.MapPost("/sources/stage", async (HttpContext http, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!http.Request.HasFormContentType) return Validation("Yêu cầu multipart form với trường file.");
            var form = await http.Request.ReadFormAsync(ct);
            var file = form.Files.FirstOrDefault();
            if (file is null || file.Length == 0) return Validation("Chưa chọn tệp hợp lệ.");
            var title = form["title"].FirstOrDefault();
            var citation = form["sourceCitation"].FirstOrDefault();
            Guid? flowId = null;
            if (form.ContainsKey("flowId"))
            {
                if (!Guid.TryParse(form["flowId"].FirstOrDefault(), out var parsed)) return Validation("Sai mã hồ sơ.");
                var db = http.RequestServices.GetRequiredService<ExamReadinessDbContext>();
                var flow = await BlueprintFlow.Load(db, principal!.UserId, parsed, ct);
                if (flow is null || flow.ApprovedAt != null) return Conflict("Hồ sơ không còn nhận tài liệu.");
                flowId = parsed;
            }
            try
            {
                await using var stream = file.OpenReadStream();
                var manifest = await staging.StageAsync(stream, file.FileName, file.ContentType, title, citation, principal!.UserId, ct);
                if (flowId.HasValue) { manifest.FlowId=flowId; await staging.SaveAsync(manifest,ct); }
                await AuditQuietlyAsync(auth, principal.UserId, "SOURCE_STAGED", "source_staging", manifest.Id, new { manifest.OriginalFileName, manifest.Sha256 }, ct);
                return Results.Created($"/api/academic/sources/{manifest.Id}/status", PublicManifest(manifest));
            }
            catch (AcademicValidationException ex) { return Validation(ex.Message); }
        });

        group.MapGet("/sources/{id:guid}/status", async (Guid id, HttpContext http, SourceStagingService staging, IAcademicSourceIngestionPort ingestion, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var manifest = await staging.GetAsync(id, ct);
            if (manifest is null || manifest.UploadedBy != principal!.UserId) return NotFound("Nguồn đã stage");
            if (manifest.Status == "INDEXING")
            {
                var before = manifest.Status;
                try { await RefreshIndexStateAsync(manifest, staging, ingestion, ct); }
                catch (DeepTutorConfigurationException ex)
                {
                    manifest.Status = "BLOCKED";
                    manifest.LastError = DeepTutorClient.Redact(ex.Message);
                    manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
                    await staging.SaveAsync(manifest, ct);
                    return Error(503, manifest.LastError, "BLOCKED");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    manifest.IndexEvidence = "Không truy cập được DeepTutor khi thăm dò tiến độ (giữ nguyên INDEXING, không tuyên bố thành công).";
                    manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
                    await staging.SaveAsync(manifest, ct);
                }
                if (before != manifest.Status && manifest.Status == "INDEXED")
                    await AuditQuietlyAsync(auth, principal!.UserId, "SOURCE_INDEXED", "source_staging", manifest.Id, new { manifest.KnowledgeBaseName }, ct);
            }
            return Results.Ok(PublicManifest(manifest));
        });

        group.MapPost("/sources/{id:guid}/link", async (Guid id, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, LinkSourceRequest body, CancellationToken ct) =>
        {
            http.Response.Headers["Deprecation"] = "true";
            http.Response.Headers["X-Migration-Target"] = "/api/academic/flow/{id}/approve";
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var manifest = await staging.GetAsync(id, ct);
            if (manifest is null || manifest.UploadedBy != principal!.UserId) return NotFound("Nguồn đã stage");
            if (manifest.FlowId.HasValue) return Conflict("Nguồn thuộc bản thiết kế, chỉ liên kết khi duyệt.");
            if (body.SkillId is null && body.CurriculumUnitId is null) return Validation("Phải chọn ít nhất một trong skillId/curriculumUnitId (CK_material_scope cấm cả hai đều null).");
            if (body.SkillId is not null && !await learning.Skills.AnyAsync(s => s.Id == body.SkillId.Value, ct)) return Validation("skillId không tồn tại.");
            if (body.CurriculumUnitId is Guid unitId)
            {
                var unit = await db.CurriculumUnits.AsNoTracking().SingleOrDefaultAsync(u => u.Id == unitId &&
                    db.CurriculumVersions.Any(c => c.Id == u.CurriculumVersionId && c.CreatedBy == principal!.UserId), ct);
                if (unit == null || await BlueprintFlow.Managed(db, unit.CurriculumVersionId, ct)) return NotFound("Đơn vị chương trình");
            }
            if (manifest.LearningMaterialId is not null) return Conflict("Nguồn này đã được liên kết vào learning_materials.");
            var materialType = (body.MaterialType ?? MaterialTypeFromExtension(Path.GetExtension(manifest.OriginalFileName))).ToUpperInvariant();
            if (materialType is not ("PDF" or "DOCX" or "SLIDES" or "IMAGE" or "WEB_LINK" or "OTHER")) return Validation("materialType không hợp lệ (CK_material_type).");
            var material = new LearningMaterial
            {
                Id = Guid.NewGuid(), CurriculumUnitId = body.CurriculumUnitId, SkillId = body.SkillId,
                UploadedBy = principal!.UserId, Title = body.Title ?? manifest.Title ?? manifest.OriginalFileName,
                MaterialType = materialType, StorageUri = $"local-staging://{manifest.Id:N}/{manifest.StoredFileName}",
                SourceCitation = body.SourceCitation ?? manifest.SourceCitation, ApprovalStatus = "DRAFT", CreatedAt = DateTime.UtcNow
            };
            db.LearningMaterials.Add(material);
            await db.SaveChangesAsync(ct);
            if (manifest.Status != "INDEXED") manifest.Status = "LINKED";
            manifest.LearningMaterialId = material.Id; manifest.SkillId = body.SkillId; manifest.CurriculumUnitId = body.CurriculumUnitId;
            await staging.SaveAsync(manifest, ct);
            await AuditQuietlyAsync(auth, principal.UserId, "SOURCE_LINKED", "learning_materials", material.Id, new { StagedSourceId = id, material.MaterialType }, ct);
            return Results.Created($"/api/academic/sources/{id}/link", new { material.Id, material.Title, material.MaterialType, material.ApprovalStatus, SkillId = material.SkillId, CurriculumUnitId = material.CurriculumUnitId, StorageUri = material.StorageUri });
        });

        group.MapPost("/sources/{id:guid}/index", async (Guid id, HttpContext http, SourceStagingService staging, IAcademicSourceIngestionPort ingestion, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var manifest = await staging.GetAsync(id, ct);
            if (manifest is null || manifest.UploadedBy != principal!.UserId) return NotFound("Nguồn đã stage");
            if (manifest.Status == "INDEXED") return Results.Ok(PublicManifest(manifest)); // idempotent: never re-upload a verified source
            var kbName = manifest.KnowledgeBaseName ?? $"tpai-{manifest.LearningMaterialId ?? manifest.Id:N}";
            manifest.KnowledgeBaseName = kbName;
            if (manifest.Status == "INDEXING")
            {
                // Resume polling only — no duplicate upload.
                try { var state = await RefreshIndexStateAsync(manifest, staging, ingestion, ct); if (state == IndexingState.Succeeded) await AuditQuietlyAsync(auth, principal!.UserId, "SOURCE_INDEXED", "source_staging", manifest.Id, new { KnowledgeBase = kbName }, ct); }
                catch (DeepTutorConfigurationException ex)
                {
                    manifest.Status = "BLOCKED";
                    manifest.LastError = DeepTutorClient.Redact(ex.Message);
                    manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
                    await staging.SaveAsync(manifest, ct);
                    return Error(503, manifest.LastError, "BLOCKED");
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { /* keep INDEXING; status endpoint will re-poll */ }
                return manifest.Status == "INDEXED" ? Results.Ok(PublicManifest(manifest)) : Results.Accepted($"/api/academic/sources/{manifest.Id}/status", PublicManifest(manifest));
            }
            manifest.Status = "INDEXING"; manifest.LastError = null;
            manifest.IndexStartedAt ??= DateTimeOffset.UtcNow; manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
            await staging.SaveAsync(manifest, ct);
            try
            {
                if (!manifest.UpstreamUploadConfirmed)
                {
                    manifest.UploadAttempts++;
                    await staging.SaveAsync(manifest, ct);
                    var filePath = staging.GetStoredFilePath(manifest);
                    var outcome = await ingestion.CreateAndUploadAsync(kbName, filePath, manifest.OriginalFileName, ct);
                    if (outcome == "ALREADY_EXISTS")
                    {
                        // KB exists from an earlier attempt whose flag may not have persisted; ensure the file is present exactly once via the upload route.
                        await ingestion.UploadToExistingKbAsync(kbName, filePath, manifest.OriginalFileName, ct);
                    }
                    manifest.UpstreamUploadConfirmed = true;
                    await staging.SaveAsync(manifest, ct);
                }
                // Bounded poll within this request; afterwards the status endpoint continues polling (202 INDEXING).
                for (var attempt = 0; attempt < 6; attempt++)
                {
                    var state = await RefreshIndexStateAsync(manifest, staging, ingestion, ct);
                    if (state is IndexingState.Succeeded or IndexingState.Failed) break;
                    if (attempt < 5) await Task.Delay(3000, ct);
                }
                if (manifest.Status == "INDEXED")
                {
                    await AuditQuietlyAsync(auth, principal!.UserId, "SOURCE_INDEXED", "source_staging", manifest.Id, new { KnowledgeBase = kbName }, ct);
                    return Results.Ok(PublicManifest(manifest));
                }
                if (manifest.Status == "INDEX_FAILED")
                    return Error(502, DeepTutorClient.Redact(manifest.LastError ?? "Lập chỉ mục thất bại ở DeepTutor."), "INDEX_FAILED");
                return Results.Accepted($"/api/academic/sources/{manifest.Id}/status", PublicManifest(manifest));
            }
            catch (DeepTutorConfigurationException ex)
            {
                manifest.Status = "BLOCKED"; manifest.LastError = DeepTutorClient.Redact(ex.Message); manifest.IndexUpdatedAt = DateTimeOffset.UtcNow; await staging.SaveAsync(manifest, ct);
                return Error(503, manifest.LastError, "BLOCKED");
            }
            catch (DeepTutorUpstreamException ex)
            {
                manifest.Status = "INDEX_FAILED"; manifest.LastError = ex.Message; manifest.IndexUpdatedAt = DateTimeOffset.UtcNow; await staging.SaveAsync(manifest, ct);
                return Error(502, DeepTutorClient.Redact(ex.Message), "INDEX_FAILED");
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                // Upstream operation timed out client-side; indexing may still finish upstream — stay INDEXING, never fake success.
                manifest.IndexEvidence = "Yêu cầu DeepTutor quá thời gian chờ phía TalentPrep; lập chỉ mục có thể vẫn đang chạy ở thượng nguồn. Hãy thăm dò lại trạng thái.";
                manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
                await staging.SaveAsync(manifest, ct);
                return Results.Accepted($"/api/academic/sources/{manifest.Id}/status", PublicManifest(manifest));
            }
            catch (Exception ex) when (ex is HttpRequestException)
            {
                manifest.Status = "BLOCKED"; manifest.LastError = "DeepTutor không thể truy cập được (kiểm tra dịch vụ/địa chỉ/mạng).";
                manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
                await staging.SaveAsync(manifest, ct);
                return Error(503, manifest.LastError, "BLOCKED");
            }
        });

        // ---- Retired legacy AI draft generation endpoint (replaced by 5-step Main Flow 1 /api/academic/flow/{id}/revisions) ----
        group.MapPost("/curricula/{id:guid}/generate-draft", (Guid id) =>
            Results.Json(new
            {
                error = "Endpoint sinh bản nháp AI cũ đã ngừng hoạt động. Hãy dùng quy trình 5 bước Biên soạn học liệu (/api/academic/flow/{id}/revisions). Lịch sử tác vụ vẫn xem tại /api/academic/generation-jobs.",
                code = "ENDPOINT_RETIRED",
                migrationTarget = "/api/academic/flow/{id}/revisions"
            }, statusCode: StatusCodes.Status410Gone));

        group.MapGet("/generation-jobs", async (HttpContext http, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var jobs = await staging.ListJobsAsync(ct);
            var visible = await GenerationJobDrafts.AccessibleAsync(db, principal!.UserId, jobs, ct);
            return Results.Ok(visible.Select(j => PublicJob(j.Job, j.Flow, j.Curriculum)));
        });

        group.MapGet("/generation-jobs/{id:guid}", async (Guid id, HttpContext http, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var target = await GenerationJobDrafts.FindAsync(db, staging, principal!.UserId, id, ct);
            if (target is null) return NotFound("Tác vụ sinh bản nháp");
            return Results.Ok(PublicJob(target.Job, target.Flow, target.Curriculum));
        });

        group.MapGet("/generation-jobs/{id:guid}/lesson-drafts", async (Guid id, HttpContext http, ExamReadinessDbContext db, SourceStagingService staging, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var target = await GenerationJobDrafts.FindAsync(db, staging, principal!.UserId, id, ct);
            if (target is null) return NotFound("Tác vụ sinh bản nháp");
            var job = target.Job;
            if (target.Flow is not null)
            {
                var flow = await BlueprintFlow.Load(db, principal.UserId, target.Flow.Id, ct);
                if (flow is null) return NotFound("Tác vụ sinh bản nháp");
                try
                {
                    var selected = GenerationJobDrafts.SelectBlueprintLessons(flow, job);
                    return Results.Ok(GenerationJobDrafts.ProjectBlueprintDrafts(selected, flow, job));
                }
                catch (AcademicValidationException ex) { return Validation(ex.Message); }
            }

            if (job.Status is not ("COMPLETED" or "PARTIAL")) return Results.Ok(Array.Empty<LessonDraftItem>());
            return Results.Ok(await ClassicDraftsAsync(db, job, ct));
        });

        // ---- Lesson DRAFT preview/edit (human review gate before any publish) ----
        group.MapGet("/curricula/{id:guid}/lesson-drafts", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await db.CurriculumVersions.AnyAsync(c => c.Id == id && c.CreatedBy == principal!.UserId, ct)) return NotFound("Chương trình");
            var units = await VisibleUnitsAsync(db, id, principal!.UserId, ct);
            var rows = await (from u in units
                              join l in db.LessonContents.AsNoTracking() on u.Id equals l.CurriculumUnitId
                              orderby u.SortOrder
                              select new { Unit = u, Lesson = l }).ToListAsync(ct);
            return Results.Ok(rows.Select(r => new
            {
                unitId = r.Unit.Id,
                unitTitle = r.Unit.Title,
                unitType = r.Unit.UnitType,
                sortOrder = r.Unit.SortOrder,
                skillId = r.Unit.SkillId,
                lessonId = r.Lesson.Id,
                lessonTitle = r.Lesson.Title,
                approvalStatus = r.Lesson.ApprovalStatus,
                sourceMaterialId = r.Lesson.SourceMaterialId,
                contentJson = r.Lesson.ContentJson
            }));
        });

        group.MapPatch("/lessons/{lessonId:guid}", async (Guid lessonId, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, LessonPatchRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var lesson = await db.LessonContents.FirstOrDefaultAsync(l => l.Id == lessonId, ct);
            if (lesson is null) return NotFound("Bài học");
            var unit = await db.CurriculumUnits.AsNoTracking().FirstOrDefaultAsync(u => u.Id == lesson.CurriculumUnitId, ct);
            if (unit is null) return NotFound("Bài học");
            var curriculum = await db.CurriculumVersions.AsNoTracking().FirstOrDefaultAsync(c => c.Id == unit.CurriculumVersionId && c.CreatedBy == principal!.UserId, ct);
            if (curriculum is null) return NotFound("Bài học");
            if (lesson.SourceMaterialId is Guid sourceId && !await db.LearningMaterials.AnyAsync(
                m => m.Id == sourceId && m.UploadedBy == principal!.UserId, ct)) return NotFound("Bài học");
            if (curriculum.Status != "DRAFT") return Conflict("Chỉ sửa bài nháp khi chương trình còn DRAFT; bản đã xuất bản là bất biến.");
            if (await BlueprintFlow.Managed(db, curriculum.Id, ct)) return Conflict("Dùng quy trình biên soạn để quản lý bản này.");
            if (lesson.ApprovalStatus != "DRAFT") return Conflict("Chỉ sửa bài học ở trạng thái DRAFT.");
            if (body.ContentJson is not null)
            {
                if (!IsValidJson(body.ContentJson)) return Validation("contentJson phải là JSON hợp lệ (CK_lesson_json).");
                if (!GenerationJobDrafts.PreservesProvenance(lesson.ContentJson, body.ContentJson))
                    return Validation("Không thể thay đổi thông tin nguồn của bài học.");
                lesson.ContentJson = body.ContentJson;
            }
            if (body.Title is not null)
            {
                if (!NonEmpty(body.Title, 500)) return Validation("Tiêu đề bài học không hợp lệ.");
                lesson.Title = body.Title.Trim();
            }
            if (lesson.ContentJson is null && lesson.MediaUri is null) return Validation("Bài học cần contentJson hoặc mediaUri (CK_lesson_payload).");
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal!.UserId, "LESSON_DRAFT_EDITED", "lesson_contents", lesson.Id, new { lesson.Title }, ct);
            var hook = http.RequestServices.GetService<IInteractiveApprovalHook>();
            if (hook is not null)
                await hook.OnLessonSourceOrCitationsChangedAsync([lesson.Id], "Nội dung bài học đã được chỉnh sửa thủ công.", CancellationToken.None);
            return Results.Ok(new { lesson.Id, lesson.Title, lesson.ApprovalStatus, lesson.VersionNo });
        });

        // ---- Question Bank: manual path + human review (AI question generation BLOCKED until PoC proves a supported route) ----
        group.MapGet("/questions", async (HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, Guid? skillId, int? take, int? skip, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            IQueryable<Question> query = db.Questions.AsNoTracking();
            if (skillId is not null) query = query.Where(q => q.SkillId == skillId.Value);
            var rows = await query.OrderByDescending(q => q.CreatedAt).Skip(ClampSkip(skip)).Take(ClampTake(take)).ToListAsync(ct);
            return Results.Ok(rows.Select(q => new { q.Id, q.SkillId, q.SourceMaterialId, q.QuestionCode, q.OriginType, q.QuestionType, q.Difficulty, q.PromptLatex, q.ApprovalStatus, q.VersionNo, q.IsActive, q.CreatedAt }));
        });

        group.MapGet("/questions/{id:guid}", async (Guid id, HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var q = await db.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (q is null) return NotFound("Câu hỏi");
            var skill = await learning.Skills.AsNoTracking().Where(s => s.Id == q.SkillId).Select(s => new { s.Code, s.Name }).FirstOrDefaultAsync(ct);
            var material = q.SourceMaterialId is null ? null : await db.LearningMaterials.AsNoTracking().Where(m => m.Id == q.SourceMaterialId.Value).Select(m => new { m.Title, m.SourceCitation, m.MaterialType }).FirstOrDefaultAsync(ct);
            var steps = await db.QuestionSteps.AsNoTracking().Where(s => s.QuestionId == id).OrderBy(s => s.StepNo)
                .Select(s => new { s.Id, s.QuestionId, s.StepNo, s.PromptLatex, s.AnswerKeyJson, s.MaxPoints }).ToListAsync(ct);
            return Results.Ok(new
            {
                q.Id, q.SkillId, SkillCode = skill?.Code, SkillName = skill?.Name,
                q.SourceMaterialId, SourceMaterialTitle = material?.Title, SourceMaterialCitation = material?.SourceCitation, SourceMaterialType = material?.MaterialType,
                q.QuestionCode, q.OriginType, q.QuestionType, q.Difficulty, q.PromptLatex, q.AnswerKeyJson, q.RubricJson, q.StaticHintLatex,
                q.ApprovalStatus, q.VersionNo, q.IsActive, q.CreatedBy, q.ApprovedBy, q.ApprovedAt, q.CreatedAt, Steps = steps
            });
        });

        group.MapPost("/questions", async (HttpContext http, ExamReadinessDbContext db, LearningDbContext learning, AcademicAuthService auth, SignedTokenService tokens, QuestionRequest body, CancellationToken ct) =>
        {
            var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            if (!await learning.Skills.AnyAsync(s => s.Id == body.SkillId, ct)) return Validation("skillId không tồn tại.");
            if (body.QuestionType is not ("MCQ" or "SHORT_ANSWER" or "PROOF_ESSAY" or "SCAFFOLDED")) return Validation("questionType phải thuộc MCQ/SHORT_ANSWER/PROOF_ESSAY/SCAFFOLDED (CK_question_type).");
            if (body.Difficulty is < 1 or > 5) return Validation("difficulty phải thuộc 1..5 (CK_question_difficulty).");
            if (string.IsNullOrWhiteSpace(body.PromptLatex)) return Validation("promptLatex là bắt buộc.");
            if (!IsValidJson(body.AnswerKeyJson)) return Validation("answerKeyJson phải là JSON hợp lệ (CK_question_answer_json).");
            if (body.RubricJson is not null && !IsValidJson(body.RubricJson)) return Validation("rubricJson phải là JSON hợp lệ.");
            if (body.SourceMaterialId is not null && !await db.LearningMaterials.AnyAsync(m => m.Id == body.SourceMaterialId.Value, ct)) return Validation("sourceMaterialId không tồn tại.");
            var origin = body.OriginType ?? "HUMAN";
            if (origin is not ("HUMAN" or "IMPORT")) return Validation("Tạo thủ công chỉ dùng originType HUMAN/IMPORT; originType AI chỉ dành cho bản nháp sinh bởi DeepTutor đã được chứng minh.");
            var question = new Question
            {
                Id = Guid.NewGuid(), SkillId = body.SkillId, SourceMaterialId = body.SourceMaterialId, QuestionCode = body.QuestionCode,
                OriginType = origin, QuestionType = body.QuestionType, Difficulty = body.Difficulty, PromptLatex = body.PromptLatex,
                AnswerKeyJson = body.AnswerKeyJson, RubricJson = body.RubricJson, StaticHintLatex = body.StaticHintLatex,
                VersionNo = 1, ApprovalStatus = "DRAFT", CreatedBy = principal!.UserId, IsActive = true, CreatedAt = DateTime.UtcNow
            };
            db.Questions.Add(question);
            if (body.Steps is not null)
            {
                var seen = new HashSet<int>();
                foreach (var step in body.Steps)
                {
                    if (step.StepNo < 1 || !seen.Add(step.StepNo)) return Validation("stepNo phải >= 1 và không trùng trong một câu hỏi.");
                    if (!IsValidJson(step.AnswerKeyJson)) return Validation("answerKeyJson của bước phải là JSON hợp lệ.");
                    if (step.MaxPoints <= 0) return Validation("maxPoints của bước phải > 0.");
                    if (string.IsNullOrWhiteSpace(step.PromptLatex)) return Validation("promptLatex của bước là bắt buộc.");
                    db.QuestionSteps.Add(new QuestionStep { Id = Guid.NewGuid(), QuestionId = question.Id, StepNo = step.StepNo, PromptLatex = step.PromptLatex, AnswerKeyJson = step.AnswerKeyJson, MaxPoints = step.MaxPoints });
                }
            }
            await db.SaveChangesAsync(ct);
            await AuditQuietlyAsync(auth, principal.UserId, "QUESTION_CREATED", "questions", question.Id, new { question.QuestionCode, question.OriginType }, ct);
            return Results.Created($"/api/academic/questions/{question.Id}", new { question.Id, question.SkillId, question.QuestionCode, question.OriginType, question.QuestionType, question.Difficulty, question.ApprovalStatus, question.VersionNo });
        });

        group.MapPost("/questions/{id:guid}/submit-review", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
            await TransitionQuestionAsync(id, http, db, auth, tokens, ct, from: ["DRAFT", "REJECTED"], to: "IN_REVIEW", action: "QUESTION_SUBMITTED_FOR_REVIEW"));

        group.MapPost("/questions/{id:guid}/approve", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
            await TransitionQuestionAsync(id, http, db, auth, tokens, ct, from: ["IN_REVIEW"], to: "APPROVED", action: "QUESTION_APPROVED"));

        group.MapPost("/questions/{id:guid}/reject", async (Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct) =>
            await TransitionQuestionAsync(id, http, db, auth, tokens, ct, from: ["IN_REVIEW"], to: "REJECTED", action: "QUESTION_REJECTED"));

        group.MapPost("/questions/generate-drafts", () =>
            Results.Json(new
            {
                error = "Endpoint sinh câu hỏi tự động cũ đã ngừng hoạt động vì chưa có route REST tổng quát từ DeepTutor. Hãy tạo câu hỏi qua POST /api/academic/questions.",
                code = "ENDPOINT_RETIRED",
                migrationTarget = "/api/academic/questions"
            }, statusCode: StatusCodes.Status410Gone));

        // ---- Provider readiness (server-side only; keys never leave the backend) ----
        // Ordinary call: cheap health probes only. ?deep=true additionally verifies embedding preflight for the
        // configured probe KB and the 9Router gateway — call it from an explicit button, not on every page load.
        group.MapGet("/deeptutor/readiness", async (HttpContext http, IAcademicSourceIngestionPort ingestion, IAcademicContentGenerationPort generation, NineRouterReadinessChecker nineRouter, DeepTutorOptions deepTutorOptions, AcademicAuthService auth, SignedTokenService tokens, bool? deep, CancellationToken ct) =>
        {
            var (_, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
            var reasons = new List<string>();
            var knowledge = await ingestion.GetKnowledgeHealthAsync(ct);
            var books = await generation.GetBooksHealthAsync(ct);
            if (!knowledge.Healthy) reasons.Add($"Knowledge chưa khỏe: {knowledge.Detail} (probe {knowledge.Probe}).");
            if (!books.Healthy) reasons.Add($"Books chưa khỏe: {books.Detail} (probe {books.Probe}).");
            var serviceConnected = knowledge.Reachable || books.Reachable;
            var authInvalid = knowledge.StatusCode is 401 or 403 || books.StatusCode is 401 or 403;
            var authValid = serviceConnected && !authInvalid && (knowledge.Healthy || books.Healthy);
            if (authInvalid) reasons.Add("Phiên DeepTutor bị từ chối (401/403): kiểm tra tài khoản dịch vụ DEEPTUTOR_SERVICE_*.");
            var nr = await nineRouter.CheckAsync(ct);
            bool? embeddingReady = null;
            bool? llmReady = null;
            if (deep == true)
            {
                llmReady = nr.Configured && nr.Reachable && nr.ComboAdvertised;
                if (!llmReady.Value) reasons.Add($"9Router gateway chưa sẵn sàng cho combo đã cấu hình: {nr.Detail}");
                if (string.IsNullOrWhiteSpace(deepTutorOptions.ProbeKnowledgeBaseName))
                {
                    embeddingReady = false;
                    reasons.Add("Deep preflight: chưa cấu hình DeepTutor:ProbeKnowledgeBaseName để kiểm tra embedding.");
                }
                else
                {
                    try
                    {
                        var readiness = await ingestion.GetIndexingReadinessAsync(deepTutorOptions.ProbeKnowledgeBaseName, ct);
                        var progress = await ingestion.GetIndexProgressAsync(deepTutorOptions.ProbeKnowledgeBaseName, ct);
                        var (classified, _) = IndexingClassifier.Classify(progress, readiness, null);
                        var configured = readiness is not null && readiness.Value.ValueKind == JsonValueKind.Object
                            && readiness.Value.TryGetProperty("embedding_configured", out var ec) && ec.ValueKind == JsonValueKind.True;
                        embeddingReady = configured && classified != IndexingState.Failed;
                        if (!embeddingReady.Value) reasons.Add("Deep preflight: embedding của probe KB chưa sẵn sàng (kiểm tra embedding_configured/trạng thái lập chỉ mục).");
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or DeepTutorUpstreamException)
                    {
                        embeddingReady = false;
                        reasons.Add("Deep preflight: không truy cập được DeepTutor để kiểm tra embedding (dịch vụ có thể đang dừng).");
                    }
                }
            }
            var ready = knowledge.Healthy && books.Healthy && authValid && embeddingReady == true && llmReady == true;
            var status = ready ? "READY" : (serviceConnected && knowledge.Healthy && books.Healthy ? "CONNECTED" : "BLOCKED");
            if (!deep == true && status == "CONNECTED")
                reasons.Add("Kết nối một phần: hãy gọi ?deep=true để xác minh embedding/LLM trước khi tuyên bố READY.");
            return Results.Ok(new DeepTutorReadiness(
                ready, [knowledge, books], status, reasons.Count == 0 ? null : string.Join(" ", reasons), nr,
                ServiceConnected: serviceConnected, AuthValid: authValid, KnowledgeReady: knowledge.Healthy, BooksReady: books.Healthy,
                EmbeddingReady: embeddingReady, LlmReady: llmReady, BlockedReasons: reasons));
        });
        return endpoints;
    }

    /// <summary>Polls upstream progress+readiness once and advances the manifest only on classified terminal evidence.</summary>
    internal static async Task<IndexingState> RefreshIndexStateAsync(StagedSourceManifest manifest, SourceStagingService staging, IAcademicSourceIngestionPort ingestion, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(manifest.KnowledgeBaseName)) return IndexingState.Unknown;
        var progress = await ingestion.GetIndexProgressAsync(manifest.KnowledgeBaseName, ct);
        var readiness = await ingestion.GetIndexingReadinessAsync(manifest.KnowledgeBaseName, ct);
        var (state, evidence) = IndexingClassifier.Classify(progress, readiness, manifest.OriginalFileName);
        manifest.IndexUpdatedAt = DateTimeOffset.UtcNow;
        manifest.IndexEvidence = evidence.Length <= 500 ? evidence : evidence[..500];
        var taskId = progress is not null ? (ExtractString(progress.Value, "task_id") ?? ExtractString(progress.Value, "run_id") ?? ExtractString(progress.Value, "id")) : null;
        if (!string.IsNullOrWhiteSpace(taskId)) manifest.IndexTaskId = taskId;
        if (state == IndexingState.Succeeded)
        {
            manifest.Status = "INDEXED";
            manifest.LastError = null;
        }
        else if (state == IndexingState.Failed)
        {
            manifest.Status = "INDEX_FAILED";
            manifest.LastError = evidence;
        }
        // InProgress/Unknown: remain INDEXING — never upgraded from parser readiness or percent alone.
        await staging.SaveAsync(manifest, ct);
        return state;
    }

    private static async Task<IResult> TransitionQuestionAsync(Guid id, HttpContext http, ExamReadinessDbContext db, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct, string[] from, string to, string action)
    {
        var (principal, error) = await RequireManagerAsync(http, auth, tokens, ct); if (error is not null) return error;
        var question = await db.Questions.FirstOrDefaultAsync(q => q.Id == id, ct);
        if (question is null) return NotFound("Câu hỏi");
        if (!from.Contains(question.ApprovalStatus)) return Conflict($"Không thể chuyển câu hỏi từ trạng thái {question.ApprovalStatus} sang {to}.");
        if (to == "APPROVED")
        {
            if (string.IsNullOrWhiteSpace(question.PromptLatex) || string.IsNullOrWhiteSpace(question.AnswerKeyJson) || !IsValidJson(question.AnswerKeyJson))
                return Validation("Câu hỏi cần đề bài và answerKeyJson hợp lệ trước khi phê duyệt.");
        }
        question.ApprovalStatus = to;
        if (to == "APPROVED") { question.ApprovedBy = principal!.UserId; question.ApprovedAt = DateTime.UtcNow; }
        await db.SaveChangesAsync(ct);
        await AuditQuietlyAsync(auth, principal!.UserId, action, "questions", id, new { question.QuestionCode, To = to }, ct);
        return Results.Ok(new { question.Id, question.QuestionCode, question.ApprovalStatus, question.ApprovedBy, question.ApprovedAt });
    }

    private static Guid? ParseStagedId(string? storageUri)
    {
        if (string.IsNullOrWhiteSpace(storageUri) || !storageUri.StartsWith("local-staging://", StringComparison.Ordinal)) return null;
        var rest = storageUri["local-staging://".Length..];
        var slash = rest.IndexOf('/');
        var idPart = slash > 0 ? rest[..slash] : rest;
        return Guid.TryParse(idPart, out var g) ? g : (Guid.TryParseExact(idPart, "N", out var g2) ? g2 : null);
    }

    private static string? ExtractString(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<string> ExtractTitles(JsonElement root)
    {
        var titles = new List<string>();
        void Walk(JsonElement el, int depth)
        {
            if (depth > 6 || titles.Count >= 50) return;
            if (el.ValueKind == JsonValueKind.Array) { foreach (var item in el.EnumerateArray()) Walk(item, depth + 1); return; }
            if (el.ValueKind != JsonValueKind.Object) return;
            foreach (var prop in el.EnumerateObject())
            {
                if ((prop.Name.Equals("title", StringComparison.OrdinalIgnoreCase) || prop.Name.Equals("name", StringComparison.OrdinalIgnoreCase) || prop.Name.Equals("heading", StringComparison.OrdinalIgnoreCase))
                    && prop.Value.ValueKind == JsonValueKind.String)
                {
                    var t = prop.Value.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(t)) titles.Add(t);
                }
            }
            foreach (var prop in el.EnumerateObject()) Walk(prop.Value, depth + 1);
        }
        Walk(root, 0);
        return titles;
    }

    internal static string MaterialTypeFromExtension(string extension) => extension.ToLowerInvariant() switch
    {
        ".pdf" => "PDF", ".docx" => "DOCX", ".png" or ".jpg" or ".jpeg" => "IMAGE", ".md" or ".txt" => "OTHER", _ => "OTHER"
    };

    private static object PublicCurriculum(CurriculumVersion c) => new { c.Id, c.Code, c.Name, c.VersionNo, c.Status, c.CreatedBy, c.PublishedBy, c.PublishedAt, c.CreatedAt };
    internal static object PublicManifest(StagedSourceManifest m) => new { m.Id, m.OriginalFileName, m.Sha256, m.SizeBytes, m.ContentType, m.Title, m.SourceCitation, m.Status, m.LearningMaterialId, m.SkillId, m.CurriculumUnitId, m.KnowledgeBaseName, m.LastError, m.UpstreamUploadConfirmed, m.UploadAttempts, m.IndexTaskId, m.IndexStartedAt, m.IndexUpdatedAt, m.IndexEvidence, m.CreatedAt };
    // The first approver owns the shared curriculum, not every contributor's draft.
    // BlueprintApply creates one chapter parent per subject chapter, and one material per source.
    private static async Task<IQueryable<CurriculumUnit>> VisibleUnitsAsync(ExamReadinessDbContext db,
        Guid id, Guid actor, CancellationToken ct)
    {
        var units = db.CurriculumUnits.AsNoTracking().Where(u => u.CurriculumVersionId == id);
        if (!await BlueprintFlow.Managed(db, id, ct)) return units;
        var owned = from u in units
                    join l in db.LessonContents on u.Id equals l.CurriculumUnitId
                    join m in db.LearningMaterials on l.SourceMaterialId equals m.Id
                    where m.UploadedBy == actor
                    select u;
        return units.Where(u => owned.Any(child => child.Id == u.Id || child.ParentUnitId == u.Id));
    }

    private static async Task<LessonDraftItem[]> ClassicDraftsAsync(ExamReadinessDbContext db,
        GenerationJobManifest job, CancellationToken ct)
    {
        var rows = await (from u in db.CurriculumUnits.AsNoTracking()
                          join l in db.LessonContents.AsNoTracking() on u.Id equals l.CurriculumUnitId
                          where u.CurriculumVersionId == job.CurriculumVersionId
                          orderby u.SortOrder
                          select new LessonDraftItem(u.Id, u.Title, u.UnitType, u.SortOrder, u.SkillId,
                              l.Id, l.Title, l.ApprovalStatus, l.SourceMaterialId, l.ContentJson)).ToListAsync(ct);
        return rows.Where(r => GenerationJobDrafts.MatchesClassic(r.ContentJson, job)).ToArray();
    }

    private static object PublicJob(GenerationJobManifest j) => PublicJob(j, null, null);

    private static object PublicJob(GenerationJobManifest j, JobFlowContext? flow, CurriculumVersion? curriculum) => new
    {
        j.Id,
        j.CurriculumVersionId,
        j.IdempotencyKey,
        j.Status,
        j.Stage,
        j.AcademicValidationStatus,
        j.AcademicValidationBaseRevision,
        j.AcademicValidationResultRevision,
        j.KnowledgeBaseName,
        j.ExternalBookId,
        PageCount = j.PageIds.Count,
        j.CreatedDraftUnits,
        j.LastError,
        j.LastErrorCode,
        j.LastOperation,
        j.LastHttpStatus,
        j.CreatedAt,
        j.UpdatedAt,
        TargetKind = flow is not null ? "BLUEPRINT_FLOW" : "CURRICULUM",
        FlowId = flow?.Id,
        TargetName = flow?.DisplayName ?? curriculum?.Name,
        LinkedCurriculumVersionId = flow is not null ? flow.CurriculumId : curriculum?.Id,
        IsBlueprintManaged = flow is not null || (curriculum?.Code.StartsWith("BP-", StringComparison.Ordinal) == true),
        FlowRevision = flow?.Revision,
        FlowApproved = flow?.ApprovedAt is not null,
        FlowPublished = flow?.PublishedAt is not null
    };

    public sealed record CurriculumRequest(string Code, string Name, int? VersionNo);
    public sealed record CurriculumUnitRequest(Guid? ParentUnitId, Guid? SkillId, string UnitType, string Title, int? SortOrder, int? EstimatedMinutes, bool? IsActive);
    public sealed record CloneCurriculumRequest(string NewCode, string NewName, int? NewVersionNo);
    public sealed record LinkSourceRequest(Guid? SkillId, Guid? CurriculumUnitId, string? Title, string? MaterialType, string? SourceCitation);
    public sealed record GenerateDraftRequest(IReadOnlyList<string>? KnowledgeBaseNames, IReadOnlyList<Guid>? SourceMaterialIds, string? UserIntent, string? Language, string? IdempotencyKey);
    public sealed record LessonPatchRequest(string? Title, string? ContentJson);
    public sealed record QuestionStepRequest(int StepNo, string PromptLatex, string AnswerKeyJson, decimal MaxPoints);
    public sealed record QuestionRequest(Guid SkillId, Guid? SourceMaterialId, string? QuestionCode, string? OriginType, string QuestionType, byte Difficulty, string PromptLatex, string AnswerKeyJson, string? RubricJson, string? StaticHintLatex, IReadOnlyList<QuestionStepRequest>? Steps);
}
