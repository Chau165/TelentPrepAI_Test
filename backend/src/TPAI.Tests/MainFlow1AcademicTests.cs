using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Domain;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Domain;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using TPAI.SharedKernel.Security;
using Xunit;

namespace TPAI.Tests;

public sealed class MainFlow1AcademicTests
{
    [Fact]
    public void PasswordHasher_RoundTrip_AndRejectsWrongPassword()
    {
        var hash = PasswordHasher.Hash("mat-khau-chi-dung-cuc-bo-123");
        Assert.StartsWith("pbkdf2$", hash);
        Assert.True(PasswordHasher.Verify("mat-khau-chi-dung-cuc-bo-123", hash));
        Assert.False(PasswordHasher.Verify("sai-mat-khau", hash));
        Assert.False(PasswordHasher.Verify("x", "not-a-hash"));
    }

    [Fact]
    public void SignedToken_RoundTrip_TamperAndExpiryRejected()
    {
        var service = new SignedTokenService("test-signing-key-that-is-long-enough-for-hmac-0123456789");
        var userId = Guid.NewGuid();
        var (token, _) = service.Issue(userId, "manager@example.local", ["ACADEMIC_MANAGER", "PLATFORM_ADMIN"], TimeSpan.FromHours(1));
        var claims = service.Validate(token);
        Assert.NotNull(claims);
        Assert.Equal(userId, claims!.UserId);
        Assert.Contains("ACADEMIC_MANAGER", claims.Roles);
        Assert.Null(service.Validate(token + "x"));
        var (expired, _) = service.Issue(userId, "manager@example.local", ["ACADEMIC_MANAGER"], TimeSpan.FromSeconds(-10));
        Assert.Null(service.Validate(expired));
    }

    [Fact]
    public void SkillGraph_DetectsCycleAndSelfLoop()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var c = Guid.NewGuid();
        var edges = new[] { (a, b), (b, c) }; // a depends on b, b depends on c
        Assert.True(SkillGraph.WouldCreateCycle(c, a, edges)); // c -> a would cycle a->b->c->a
        Assert.True(SkillGraph.WouldCreateCycle(a, a, edges));
        Assert.False(SkillGraph.WouldCreateCycle(c, Guid.NewGuid(), edges));
    }

    [Fact]
    public async Task SourceStaging_ComputesSha256_AndRejectsBadSignature()
    {
        var root = Path.Combine(Path.GetTempPath(), "tpai-test-staging-" + Guid.NewGuid().ToString("N"));
        var service = new SourceStagingService(new AcademicStagingOptions { RootPath = root, MaxFileBytes = 1024 * 1024 });
        try
        {
            var pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.7\n%test-content\n");
            var manifest = await service.StageAsync(new MemoryStream(pdfBytes), "toan9-chuong1.pdf", "application/pdf", "Toán 9", "Sach Toan 9", Guid.NewGuid(), CancellationToken.None);
            Assert.Equal("STAGED", manifest.Status);
            Assert.Equal(64, manifest.Sha256.Length);
            Assert.True(File.Exists(service.GetStoredFilePath(manifest)));
            var loaded = await service.GetAsync(manifest.Id, CancellationToken.None);
            Assert.Equal(manifest.Sha256, loaded!.Sha256);

            Assert.True(await service.DeleteAsync(manifest.Id, CancellationToken.None));
            Assert.False(File.Exists(service.GetStoredFilePath(manifest)));
            Assert.Null(await service.GetAsync(manifest.Id, CancellationToken.None));
            Assert.False(await service.DeleteAsync(manifest.Id, CancellationToken.None));

            // MIME spoofing: exe bytes named .pdf must be rejected by signature check.
            await Assert.ThrowsAsync<AcademicValidationException>(() =>
                service.StageAsync(new MemoryStream([0x4D, 0x5A, 0x90, 0x00]), "fake.pdf", "application/pdf", null, null, Guid.NewGuid(), CancellationToken.None));
            await Assert.ThrowsAsync<AcademicValidationException>(() =>
                service.StageAsync(new MemoryStream(pdfBytes), "evil.exe", "application/octet-stream", null, null, Guid.NewGuid(), CancellationToken.None));
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task DeepTutorClient_HealthUnreachable_IsReportedHonestly()
    {
        var http = new HttpClient(new ThrowingHandler()) { BaseAddress = new Uri("http://deeptutor.invalid") };
        var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.invalid", TimeoutSeconds = 5 });
        var health = await client.GetKnowledgeHealthAsync(CancellationToken.None);
        Assert.False(health.Reachable);
    }

    [Fact]
    public async Task DeepTutorClient_CreateBook_ParsesProposalContract()
    {
        var handler = new StubHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath == "/api/books" && request.Method == HttpMethod.Post)
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"id\":\"book-123\",\"proposal\":{\"title\":\"Toán 9\"}}", Encoding.UTF8, "application/json")
                };
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });
        var http = new HttpClient(handler);
        var client = new DeepTutorClient(http, new DeepTutorOptions { BaseUrl = "http://deeptutor.local" });
        var created = await client.CreateBookAsync(["tpai-test-kb"], "intent", "vi", CancellationToken.None);
        Assert.Equal("book-123", created.GetProperty("id").GetString());
    }

    [Fact]
    public async Task DeepTutorClient_RecoveryProposalAndCommit_UseIdempotentRevisionBoundContract()
    {
        var operationId = Guid.NewGuid();
        var originalHash = new string('b', 64);
        var candidateHash = new string('c', 64);
        var requestPaths = new List<string>();
        var handler = new StubHandler(request =>
        {
            requestPaths.Add(request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            Assert.Equal(operationId, body.RootElement.GetProperty("operation_id").GetGuid());
            Assert.Equal(7, body.RootElement.GetProperty("expected_revision").GetInt32());
            if (request.RequestUri.AbsolutePath.EndsWith("/propose", StringComparison.Ordinal))
            {
                Assert.Equal("bk_test", body.RootElement.GetProperty("book_id").GetString());
                Assert.Equal("pg_test", body.RootElement.GetProperty("page_id").GetString());
                Assert.Equal("blk_test", body.RootElement.GetProperty("block_id").GetString());
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        operation_id = operationId,
                        status = "PROPOSED",
                        book_revision = 7,
                        original_block_hash = originalHash,
                        candidate_hash = candidateHash,
                        candidate = new { id = "blk_test", type = "text", status = "ready", payload = new { body = "Candidate." } }
                    }), Encoding.UTF8, "application/json")
                };
            }
            Assert.Equal("/api/books/regenerate-block/commit", request.RequestUri.AbsolutePath);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    operation_id = operationId,
                    status = "COMMITTED",
                    book_revision = 8,
                    original_block_hash = originalHash,
                    candidate_hash = candidateHash,
                    candidate = new { id = "blk_test", type = "text", status = "ready", payload = new { body = "Candidate." } }
                }), Encoding.UTF8, "application/json")
            };
        });
        var client = new DeepTutorClient(new HttpClient(handler), new DeepTutorOptions
        {
            BaseUrl = "http://deeptutor.local",
            UsernameEnv = "TPAI_TEST_NO_DEEPTUTOR_USERNAME",
            PasswordEnv = "TPAI_TEST_NO_DEEPTUTOR_PASSWORD"
        });

        var proposal = await client.ProposeBlockRegenerationCandidateAsync(
            "bk_test", "pg_test", "blk_test", "repair reason", 7, operationId, CancellationToken.None);
        var committed = await client.CommitBlockRegenerationCandidateAsync(
            "bk_test", operationId, 7, originalHash, candidateHash, CancellationToken.None);

        Assert.Equal("PROPOSED", proposal.Status);
        Assert.Equal(7, proposal.BookRevision);
        Assert.Equal("blk_test", proposal.CandidateBlock.GetProperty("id").GetString());
        Assert.Equal("COMMITTED", committed.Status);
        Assert.Equal(8, committed.BookRevision);
        Assert.Equal(["/api/books/regenerate-block/propose", "/api/books/regenerate-block/commit"], requestPaths);
    }

    [Fact]
    public async Task SourceStaging_PersistsRecoveryIntentForProcessResume()
    {
        var root = Path.Combine(Path.GetTempPath(), "tpai-recovery-checkpoint-" + Guid.NewGuid().ToString("N"));
        var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root });
        try
        {
            var job = await staging.CreateJobAsync(Guid.NewGuid(), Guid.NewGuid(), "recovery-resume-test",
                CancellationToken.None, blueprint: true);
            var intent = new AcademicBlockRecoveryCheckpoint(
                Guid.NewGuid(), "bk_test", "pg_test", "blk_test", 7, new string('a', 64),
                "Revalidate this block.", "COMMIT_PENDING", new string('b', 64), new string('c', 64));
            job.AcademicRecoveryCheckpoint = intent;
            await staging.SaveJobAsync(job, CancellationToken.None);

            var restarted = new SourceStagingService(new AcademicStagingOptions { RootPath = root });
            var loaded = await restarted.GetJobAsync(job.Id, CancellationToken.None);

            Assert.NotNull(loaded?.AcademicRecoveryCheckpoint);
            Assert.Equal(intent, loaded!.AcademicRecoveryCheckpoint);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused (simulated)");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    // Destructive test: creates and deletes rows. Requires an explicitly named disposable test database.
    [SqlServerCrudFact]
    [Trait("Category", "SqlServerCrud")]
    public async Task SqlServer_CrudFlow_AcademicConfig_AndMaterialScopeCheck()
    {
        Assert.Equal("1", Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD"));
        var cs = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
        Assert.False(string.IsNullOrWhiteSpace(cs), "The CRUD smoke requires a dedicated disposable database connection string.");
        var connection = new SqlConnectionStringBuilder(cs);
        Assert.Matches("(?i)(test|scratch|disposable)", connection.InitialCatalog);
        Assert.True(connection.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase), "CRUD smoke is restricted to local SQL Server test instances.");
        var optsL = new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(cs).Options;
        var optsE = new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(cs).Options;
        var optsP = new DbContextOptionsBuilder<PlatformWorkspacesDbContext>().UseSqlServer(cs).Options;
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid subjectId = Guid.Empty, domainId = Guid.Empty, topicId = Guid.Empty, skillId = Guid.Empty,
             schoolId = Guid.Empty, ruleSetId = Guid.Empty, trackId = Guid.Empty, componentId = Guid.Empty,
             curriculumId = Guid.Empty, unitId = Guid.Empty, materialId = Guid.Empty, questionId = Guid.Empty, userId = Guid.Empty;
        try
        {
            await using (var platform = new PlatformWorkspacesDbContext(optsP))
            {
                var uploader = new User { Id = Guid.NewGuid(), Email = $"mf1test-{suffix}@example.local", PasswordHash = "pbkdf2$1$c2FsdA==$aGFzaA==", FullName = "MF1 Test Uploader", AccountStatus = "ACTIVE", CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                platform.Users.Add(uploader); await platform.SaveChangesAsync(); userId = uploader.Id;
            }
            await using (var learning = new LearningDbContext(optsL))
            {
                var subject = new Subject { Id = Guid.NewGuid(), Code = $"MF1T{suffix}", Name = "Toán (test)", IsActive = true };
                learning.Subjects.Add(subject); await learning.SaveChangesAsync();
                subjectId = subject.Id;
                var domain = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subjectId, Code = "D1", Name = "Đại số" };
                learning.KnowledgeDomains.Add(domain); await learning.SaveChangesAsync(); domainId = domain.Id;
                var topic = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = domainId, Code = "T1", Name = "Phương trình" };
                learning.KnowledgeTopics.Add(topic); await learning.SaveChangesAsync(); topicId = topic.Id;
                var skill = new Skill { Id = Guid.NewGuid(), Code = $"SK{suffix}", Name = "Giải phương trình bậc nhất", TopicId = topicId, GradeLevel = 9, DifficultyTier = 2, IsActive = true, CreatedAt = DateTime.UtcNow };
                learning.Skills.Add(skill); await learning.SaveChangesAsync(); skillId = skill.Id;
            }
            await using (var exam = new ExamReadinessDbContext(optsE))
            {
                var school = new School { Id = Guid.NewGuid(), Code = $"MF1{suffix}", Name = "Trường test", ProvinceCode = "79", IsActive = true, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
                exam.Schools.Add(school); await exam.SaveChangesAsync(); schoolId = school.Id;
                var ruleSet = new AdmissionRuleSet { Id = Guid.NewGuid(), Code = $"RS{suffix}", Name = "RuleSet test 2026", VersionNo = 1, AcademicYear = 2026, ScopeType = "PROVINCE", ProvinceCode = "79", Status = "DRAFT", IsPilot = false, CreatedAt = DateTime.UtcNow };
                exam.AdmissionRuleSets.Add(ruleSet); await exam.SaveChangesAsync(); ruleSetId = ruleSet.Id;
                var track = new ExamTrack { Id = Guid.NewGuid(), RuleSetId = ruleSetId, Code = "TRK1", Name = "Track test", IsActive = true, CreatedAt = DateTime.UtcNow };
                exam.ExamTracks.Add(track); await exam.SaveChangesAsync(); trackId = track.Id;
                var component = new ExamComponent { Id = Guid.NewGuid(), ExamTrackId = trackId, Code = "MATH", Name = "Toán", SubjectId = subjectId, Weight = 1m, MaxScore = 10m, IsActive = true, DisplayOrder = 1 };
                exam.ExamComponents.Add(component); await exam.SaveChangesAsync(); componentId = component.Id;
                exam.SchoolExamOfferings.Add(new SchoolExamOffering { Id = Guid.NewGuid(), SchoolId = schoolId, ExamTrackId = trackId, IsActive = true, CreatedAt = DateTime.UtcNow });
                var curriculum = new CurriculumVersion { Id = Guid.NewGuid(), Code = $"CT{suffix}", Name = "CT test", VersionNo = 1, Status = "DRAFT", CreatedAt = DateTime.UtcNow };
                exam.CurriculumVersions.Add(curriculum); await exam.SaveChangesAsync(); curriculumId = curriculum.Id;
                var unit = new CurriculumUnit { Id = Guid.NewGuid(), CurriculumVersionId = curriculumId, SkillId = skillId, UnitType = "CHAPTER", Title = "Chương 1", SortOrder = 1, IsActive = true };
                exam.CurriculumUnits.Add(unit); await exam.SaveChangesAsync(); unitId = unit.Id;
                await exam.SaveChangesAsync();

                // CK_material_scope: both scope ids null must be rejected by SQL Server.
                var bad = new LearningMaterial { Id = Guid.NewGuid(), UploadedBy = userId, Title = "bad", MaterialType = "PDF", StorageUri = "local-staging://x", ApprovalStatus = "DRAFT", CreatedAt = DateTime.UtcNow };
                exam.LearningMaterials.Add(bad);
                await Assert.ThrowsAsync<DbUpdateException>(async () => await exam.SaveChangesAsync());
                exam.ChangeTracker.Clear();

                var material = new LearningMaterial { Id = Guid.NewGuid(), SkillId = skillId, UploadedBy = userId, Title = "SGK Toán 9 (test)", MaterialType = "PDF", StorageUri = "local-staging://test/file.pdf", ApprovalStatus = "DRAFT", CreatedAt = DateTime.UtcNow };
                exam.LearningMaterials.Add(material); await exam.SaveChangesAsync(); materialId = material.Id;
                var question = new Question { Id = Guid.NewGuid(), SkillId = skillId, SourceMaterialId = materialId, QuestionCode = $"Q{suffix}", OriginType = "HUMAN", QuestionType = "SHORT_ANSWER", Difficulty = 2, PromptLatex = "2x+1=5", AnswerKeyJson = "{\"value\":2}", VersionNo = 1, ApprovalStatus = "DRAFT", CreatedBy = userId, IsActive = true, CreatedAt = DateTime.UtcNow };
                exam.Questions.Add(question);
                exam.QuestionSteps.Add(new QuestionStep { Id = Guid.NewGuid(), QuestionId = question.Id, StepNo = 1, PromptLatex = "2x=4", AnswerKeyJson = "{\"value\":2}", MaxPoints = 1m });
                await exam.SaveChangesAsync(); questionId = question.Id;
                Assert.Equal(1, await exam.Questions.CountAsync(q => q.Id == questionId && q.ApprovalStatus == "DRAFT"));
                Assert.Equal(1, await exam.QuestionSteps.CountAsync(s => s.QuestionId == questionId));
            }
        }
        finally
        {
            // Cleanup ONLY rows created by this test (FK order), preserving all pre-existing data.
            await using var exam = new ExamReadinessDbContext(optsE);
            if (questionId != Guid.Empty) { await exam.QuestionSteps.Where(s => s.QuestionId == questionId).ExecuteDeleteAsync(); await exam.Questions.Where(q => q.Id == questionId).ExecuteDeleteAsync(); }
            if (materialId != Guid.Empty) await exam.LearningMaterials.Where(m => m.Id == materialId).ExecuteDeleteAsync();
            if (componentId != Guid.Empty) await exam.ExamComponents.Where(c => c.Id == componentId).ExecuteDeleteAsync();
            if (trackId != Guid.Empty) await exam.SchoolExamOfferings.Where(o => o.ExamTrackId == trackId).ExecuteDeleteAsync();
            if (unitId != Guid.Empty) await exam.CurriculumUnits.Where(u => u.Id == unitId).ExecuteDeleteAsync();
            if (curriculumId != Guid.Empty) await exam.CurriculumVersions.Where(c => c.Id == curriculumId).ExecuteDeleteAsync();
            if (trackId != Guid.Empty) await exam.ExamTracks.Where(t => t.Id == trackId).ExecuteDeleteAsync();
            if (ruleSetId != Guid.Empty) await exam.AdmissionRuleSets.Where(r => r.Id == ruleSetId).ExecuteDeleteAsync();
            if (schoolId != Guid.Empty) await exam.Schools.Where(s => s.Id == schoolId).ExecuteDeleteAsync();
            await using var learning = new LearningDbContext(optsL);
            if (skillId != Guid.Empty) await learning.Skills.Where(s => s.Id == skillId).ExecuteDeleteAsync();
            if (topicId != Guid.Empty) await learning.KnowledgeTopics.Where(t => t.Id == topicId).ExecuteDeleteAsync();
            if (domainId != Guid.Empty) await learning.KnowledgeDomains.Where(d => d.Id == domainId).ExecuteDeleteAsync();
            if (subjectId != Guid.Empty) await learning.Subjects.Where(s => s.Id == subjectId).ExecuteDeleteAsync();
            if (userId != Guid.Empty) { await using var platform = new PlatformWorkspacesDbContext(optsP); await platform.Users.Where(u => u.Id == userId).ExecuteDeleteAsync(); }
        }
    }

    private sealed class SqlServerCrudFactAttribute : FactAttribute
    {
        public SqlServerCrudFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_CRUD") != "1")
            {
                Skip = "Destructive SQL CRUD is opt-in through scripts/test-local.ps1 -RunSqlServerCrudSmoke.";
                return;
            }

            var configured = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING");
            if (string.IsNullOrWhiteSpace(configured))
            {
                Skip = "Set a disposable LocalDB CRUD connection string.";
                return;
            }

            var builder = new SqlConnectionStringBuilder(configured);
            if (!builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
                || !builder.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
                || builder.ApplicationIntent == ApplicationIntent.ReadOnly)
                Skip = "Destructive SQL CRUD only runs against LocalDB catalogs ending _Test.";
        }
    }
    [Fact]
    public async Task ReplayIsScopedToActorAndTarget()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var owner = Guid.NewGuid();
            var id = Guid.NewGuid();
            var job = await staging.CreateJobAsync(id, owner, "retry", default);
            Assert.NotEqual(job.Id, (await staging.CreateJobAsync(id, Guid.NewGuid(), "retry", default)).Id);
            Assert.NotEqual(job.Id, (await staging.CreateJobAsync(Guid.NewGuid(), owner, "retry", default)).Id);
            Assert.Equal(job.Id, (await staging.CreateJobAsync(id, owner, "retry", default)).Id);
            var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
                staging.CreateJobAsync(id, owner, "race", default)));
            Assert.Single(concurrent.Select(j => j.Id).Distinct());
        }
        finally { root.Delete(true); }
    }
}
