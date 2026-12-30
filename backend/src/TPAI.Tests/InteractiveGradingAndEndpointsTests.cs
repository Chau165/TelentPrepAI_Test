using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;
using Xunit;

namespace TPAI.Tests;

public sealed class InteractiveGradingAndEndpointsTests
{
    private static readonly Guid ManagerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid StudentAId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid StudentBId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid TrackAId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid TrackBId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private static ApprovedLessonSqlRecord BuildLesson(string subjectCode, string subjectName, string domain, string topic, Guid? trackId = null, bool objectiveFallback = false, string citationStatus = "VERIFIED")
    {
        var skillId = Guid.NewGuid();
        var contentJson = JsonSerializer.Serialize(new
        {
            title = $"Bài {subjectName}",
            body = $"Nội dung chuẩn cho môn {subjectName}, mạch {domain}, chủ đề {topic}. Bao gồm định nghĩa, phân tích dẫn chứng, ví dụ mẫu và bài tập tương tác theo chương trình chuẩn đã được phê duyệt.",
            schemaVersion = 1,
            domain,
            topic,
            objective = $"Vận dụng kiến thức {topic}",
            originalTaxonomy = objectiveFallback
                ? null
                : new { domain, topic, skills = new[] { new { name = $"Kỹ năng {topic}", objectives = new[] { $"Vận dụng kiến thức {topic}" } } }, objectives = new[] { $"Vận dụng kiến thức {topic}" } },
            citations = new[] { new { value = $"SGK {subjectName} 9", status = citationStatus, evidence = "Đối chiếu trang 12" } },
            provenance = new { deepTutorBookId = "bk-1", pageId = "pg-1", generationJobId = Guid.NewGuid(), sourceId = Guid.NewGuid(), sha256 = new string('b', 64) }
        });

        return new ApprovedLessonSqlRecord(
            FlowId: Guid.NewGuid(),
            FlowRevision: 1,
            FlowApprovedAt: DateTime.UtcNow.AddMinutes(-10),
            FlowPublishedAt: DateTime.UtcNow.AddMinutes(-2),
            AcademicOwnerId: ManagerId,
            SchoolId: Guid.NewGuid(),
            ExamTrackId: trackId ?? TrackAId,
            CurriculumVersionId: Guid.NewGuid(),
            CurriculumUnitId: Guid.NewGuid(),
            LessonContentId: Guid.NewGuid(),
            LessonVersion: 1,
            LessonTitle: $"Bài {subjectName}",
            LessonApprovalStatus: "APPROVED",
            ContentJson: contentJson,
            SubjectId: Guid.NewGuid(),
            SubjectCode: subjectCode,
            SubjectName: subjectName,
            Grade: 9,
            DomainId: Guid.NewGuid(),
            DomainName: domain,
            TopicId: Guid.NewGuid(),
            TopicName: topic,
            Skills: [new CanonicalSkillRef(skillId, $"{subjectCode}_SKILL", $"Kỹ năng {topic}", $"Vận dụng kiến thức {topic}")]);
    }

    public static IEnumerable<object[]> EightSubjectSubmissions()
    {
        yield return ["MATH", "Toán học", "Hàm số và đồ thị", "Hàm số bậc hai",
            """{"a":1,"b":-2,"c":-3,"vertexX":1,"vertexY":-4,"opensUp":true,"sampleY":0}""",
            """{"a":1,"b":-2,"c":-3,"vertexX":-2,"vertexY":5,"opensUp":false,"sampleY":7}"""];
        yield return ["ENGLISH", "Tiếng Anh", "Grammar & Syntax", "First Conditional",
            """{"orderedTokenIds":["t1","t2","t3","t4","t5","t6","t7","t8","t9"]}""",
            """{"orderedTokenIds":["t1","t2","d1","t4","t5","t6","t7","t8","t9"]}"""];
        yield return ["LITERATURE", "Ngữ văn", "Đọc hiểu văn bản", "Biện pháp tu từ",
            """{"annotations":[{"segmentId":"seg-1","deviceId":"so_sanh"},{"segmentId":"seg-2","deviceId":"nhan_hoa"}],"reflection":"Hình ảnh so sánh và nhân hóa làm nổi bật vẻ đẹp thiên nhiên kỳ vĩ gắn bó với con người."}""",
            """{"annotations":[{"segmentId":"seg-1","deviceId":"diep_ngu"}],"reflection":""}"""];
        yield return ["PHYSICS", "Vật lý", "Cơ học", "Định luật II Newton",
            """{"massKg":4,"forceN":12,"timeS":5,"acceleration":3,"finalVelocity":15,"distance":37.5}""",
            """{"massKg":4,"forceN":12,"timeS":5,"acceleration":48,"finalVelocity":20,"distance":5}"""];
        yield return ["CHEMISTRY", "Hóa học", "Phản ứng hóa học", "Cân bằng phương trình",
            """{"coefficients":[3,2,1]}""",
            """{"coefficients":[2,2,1]}"""];
        yield return ["BIOLOGY", "Sinh học", "Tế bào học", "Cấu tạo tế bào thực vật",
            """{"mapping":{"h1":"nucleus","h2":"chloroplast","h3":"vacuole","h4":"cell_wall"}}""",
            """{"mapping":{"h1":"cell_wall","h2":"nucleus","h3":"chloroplast","h4":"vacuole"}}"""];
        yield return ["HISTORY", "Lịch sử", "Lịch sử Việt Nam", "Cách mạng tháng Tám",
            """{"orderedEventIds":["ev-1930","ev-1941","ev-1945-08","ev-1945-09"],"causalOptionId":"cause-a"}""",
            """{"orderedEventIds":["ev-1945-09","ev-1945-08","ev-1941","ev-1930"],"causalOptionId":"cause-b"}"""];
        yield return ["GEOGRAPHY", "Địa lý", "Địa lý tự nhiên Việt Nam", "Các miền khí hậu",
            """{"largestAmplitudeRegionId":"north","highestRainfallRegionId":"central"}""",
            """{"largestAmplitudeRegionId":"south","highestRainfallRegionId":"north"}"""];
    }

    [Theory]
    [MemberData(nameof(EightSubjectSubmissions))]
    public void GradingEngine_GradesPassAndFailDeterministicallyForAllEightSubjects(
        string code, string name, string domain, string topic, string passJson, string failJson)
    {
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(BuildLesson(code, name, domain, topic));
        var plan = ActivityPlanner.Plan(snapshot);
        var spec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(snapshot, plan, "1.0.0");

        var passResult = InteractiveGradingEngine.Grade(spec, JsonDocument.Parse(passJson).RootElement);
        Assert.True(passResult.IsPassed, $"Môn {code} phải PASS với đáp án chuẩn: {passResult.Summary}");
        Assert.True(passResult.Score >= spec.Assessment.PassingScore);
        Assert.NotEmpty(passResult.FeedbackItems);

        var failResult = InteractiveGradingEngine.Grade(spec, JsonDocument.Parse(failJson).RootElement);
        Assert.False(failResult.IsPassed, $"Môn {code} không được PASS với đáp án sai.");
        Assert.True(failResult.Score < spec.Assessment.PassingScore);
        Assert.NotEmpty(failResult.FeedbackItems);
    }

    [Fact]
    public void GradingEngine_ChemistryNonMinimalCoefficientsIsFlaggedAndNotPassed()
    {
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(BuildLesson("CHEMISTRY", "Hóa học", "Phản ứng hóa học", "Cân bằng phương trình"));
        var spec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(snapshot, ActivityPlanner.Plan(snapshot), "1.0.0");

        var nonMinimal = InteractiveGradingEngine.Grade(spec, JsonDocument.Parse("""{"coefficients":[6,4,2]}""").RootElement);
        Assert.False(nonMinimal.IsPassed);
        Assert.Contains(nonMinimal.FeedbackItems, f => f.Code == "CHEMISTRY_NOT_MINIMAL_RATIO");
    }

    [Fact]
    public async Task EndToEndHttp_EnforcesGatesDryRunPreviewRbacIsolationIdempotencyAndEvidence()
    {
        await using var host = await InteractiveTestHost.StartAsync();

        // 1. Sinh hoạt động Toán (Track A) và Hóa (Track B) từ snapshot đã phê duyệt
        var mathLesson = BuildLesson("MATH", "Toán học", "Hàm số và đồ thị", "Hàm số bậc hai", TrackAId, objectiveFallback: true, citationStatus: "VERIFIED");
        var mathSnap = CanonicalLessonAdapter.CreateSnapshot(mathLesson);
        host.SourceGate.SetSourceState(mathSnap.CurriculumVersionId, mathSnap.LessonContentId, curriculumPublished: false, lessonApproved: false, citationsVerified: true);

        var job = await host.Outbox.EnqueueAfterApprovalAsync(mathSnap, ManagerId, CancellationToken.None);
        var doneJob = await host.Outbox.ProcessJobAsync(job.Id, CancellationToken.None);
        Assert.Equal("COMPLETED", doneJob.Status);
        var activityId = doneJob.ResultActivityId!.Value;

        // 2. Student KHÔNG được gọi API Academic (403) và KHÔNG thấy hoạt động chưa xuất bản
        var studentAClient = host.ClientAs(StudentAId, ["STUDENT"]);
        var academicForbidden = await studentAClient.GetAsync("/api/academic/interactive/activities");
        Assert.Equal(HttpStatusCode.Forbidden, academicForbidden.StatusCode);

        var draftHidden = await studentAClient.GetAsync($"/api/student/activities/{activityId}");
        Assert.Equal(HttpStatusCode.NotFound, draftHidden.StatusCode);

        // 3. Manager không có role STUDENT bị từ chối ở API Student (403)
        var managerClient = host.ClientAs(ManagerId, ["ACADEMIC_MANAGER"]);
        var managerOnStudent = await managerClient.GetAsync("/api/student/activities");
        Assert.Equal(HttpStatusCode.Forbidden, managerOnStudent.StatusCode);

        // 4. Academic Dry-Run Preview chấm thử thành công nhưng KHÔNG làm ô nhiễm attempt/mastery/evidence của học sinh
        var dryRunRes = await managerClient.PostAsJsonAsync($"/api/academic/interactive/activities/{activityId}/preview-grade", new
        {
            payload = JsonDocument.Parse("""{"a":1,"b":-2,"c":-3,"vertexX":1,"vertexY":-4,"opensUp":true,"sampleY":0}""").RootElement
        });
        Assert.Equal(HttpStatusCode.OK, dryRunRes.StatusCode);
        var dryRunBody = await dryRunRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(dryRunBody.GetProperty("dryRun").GetBoolean());
        Assert.True(dryRunBody.GetProperty("isPassed").GetBoolean());
        Assert.Empty(host.EvidenceRecorder.Sessions);
        Assert.Empty(host.EvidenceRecorder.Evidences);
        Assert.Empty(await host.Repo.ListAttemptsAsync(ManagerId, null, CancellationToken.None));

        // 5. Cổng kiểm duyệt: bắt buộc xác nhận skill mapping vì objectiveFallback=true
        var approveWithoutSkillConfirm = await managerClient.PostAsJsonAsync($"/api/academic/interactive/activities/{activityId}/approve", new
        {
            note = "Đã kiểm tra nội dung",
            confirmSkillMapping = false
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, approveWithoutSkillConfirm.StatusCode);

        var approveOk = await managerClient.PostAsJsonAsync($"/api/academic/interactive/activities/{activityId}/approve", new
        {
            note = "Đã xác minh kỹ năng chuẩn và công thức parabol.",
            confirmSkillMapping = true
        });
        Assert.Equal(HttpStatusCode.OK, approveOk.StatusCode);

        // 6. Cổng xuất bản: chặn xuất bản khi bài học/chương trình nguồn chưa PUBLISHED!
        var publishBlockedByDraftSource = await managerClient.PostAsJsonAsync($"/api/academic/interactive/activities/{activityId}/publish", new
        {
            note = "Thử xuất bản khi bài học nguồn vẫn DRAFT"
        });
        Assert.Equal(HttpStatusCode.Conflict, publishBlockedByDraftSource.StatusCode);

        // Khi bài học & chương trình nguồn đã PUBLISHED -> xuất bản thành công
        host.SourceGate.SetSourceState(mathSnap.CurriculumVersionId, mathSnap.LessonContentId, curriculumPublished: true, lessonApproved: true, citationsVerified: true);
        var publishOk = await managerClient.PostAsJsonAsync($"/api/academic/interactive/activities/{activityId}/publish", new
        {
            note = "Nguồn đã xuất bản và trích dẫn đã xác minh."
        });
        Assert.Equal(HttpStatusCode.OK, publishOk.StatusCode);

        // 7. Student A (thuộc Track A) xem chi tiết -> KHÔNG lộ answerKey!
        host.SourceGate.SetStudentTracks(StudentAId, [TrackAId]);
        host.SourceGate.SetStudentTracks(StudentBId, [TrackBId]);

        var detailRes = await studentAClient.GetAsync($"/api/student/activities/{activityId}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detailRaw = await detailRes.Content.ReadAsStringAsync();
        Assert.DoesNotContain("answerKey", detailRaw, StringComparison.OrdinalIgnoreCase);

        // Student B (chỉ thuộc Track B) bị chặn cross-school/cross-track!
        var studentBClient = host.ClientAs(StudentBId, ["STUDENT"]);
        var crossTrackDenied = await studentBClient.GetAsync($"/api/student/activities/{activityId}");
        Assert.Equal(HttpStatusCode.Forbidden, crossTrackDenied.StatusCode);

        // 8. Student A mở phiên học + nộp bài với IdempotencyKey -> ghi session, attempt, evidence, mastery!
        var sessionRes = await studentAClient.PostAsync($"/api/student/activities/{activityId}/sessions", null);
        Assert.Equal(HttpStatusCode.Created, sessionRes.StatusCode);
        var sessionId = (await sessionRes.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid();

        var attemptPayload = new
        {
            idempotencyKey = "idem-math-attempt-001",
            learningSessionId = sessionId,
            payload = JsonDocument.Parse("""{"a":1,"b":-2,"c":-3,"vertexX":1,"vertexY":-4,"opensUp":true,"sampleY":0}""").RootElement
        };
        var attempt1 = await studentAClient.PostAsJsonAsync($"/api/student/activities/{activityId}/attempts", attemptPayload);
        Assert.Equal(HttpStatusCode.OK, attempt1.StatusCode);
        var attempt1Body = await attempt1.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(attempt1Body.GetProperty("isPassed").GetBoolean());
        var attemptId = attempt1Body.GetProperty("attemptId").GetGuid();

        // Anti-replay: gửi trùng IdempotencyKey phải trả về đúng attemptId cũ và KHÔNG tăng số lần thử / evidence!
        var attemptReplay = await studentAClient.PostAsJsonAsync($"/api/student/activities/{activityId}/attempts", attemptPayload);
        Assert.Equal(HttpStatusCode.OK, attemptReplay.StatusCode);
        var replayBody = await attemptReplay.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(attemptId, replayBody.GetProperty("attemptId").GetGuid());
        Assert.True(replayBody.GetProperty("idempotentReplay").GetBoolean());
        Assert.Single(await host.Repo.ListAttemptsAsync(StudentAId, activityId, CancellationToken.None));
        Assert.Single(host.EvidenceRecorder.Evidences);
        Assert.Single(host.EvidenceRecorder.Masteries);

        // Cross-student ownership: Student B không thể đọc attempt của Student A
        var crossAttemptDenied = await studentBClient.GetAsync($"/api/student/attempts/{attemptId}");
        Assert.Equal(HttpStatusCode.NotFound, crossAttemptDenied.StatusCode);

        // Tiến độ của Student A có đủ bản ghi mastery & evidence
        var progressRes = await studentAClient.GetAsync("/api/student/progress");
        Assert.Equal(HttpStatusCode.OK, progressRes.StatusCode);
        var progressBody = await progressRes.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(progressBody.GetProperty("totalAttempts").GetInt32() == 1);
        Assert.True(progressBody.GetProperty("masteryRecords").GetArrayLength() == 1);
    }

    [Fact]
    public void RateLimiter_EnforcesPerStudentActivityCeiling()
    {
        var limiter = new InteractiveRateLimiter();
        var s1 = Guid.NewGuid();
        var s2 = Guid.NewGuid();
        var act = Guid.NewGuid();

        Assert.True(limiter.TryAcquire(s1, act, maxPerMinute: 2));
        Assert.True(limiter.TryAcquire(s1, act, maxPerMinute: 2));
        Assert.False(limiter.TryAcquire(s1, act, maxPerMinute: 2));
        // Học sinh khác không bị chặn chung cửa sổ
        Assert.True(limiter.TryAcquire(s2, act, maxPerMinute: 2));
    }

    internal sealed class InteractiveTestHost : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly SignedTokenService tokens;
        private readonly Uri baseUri;
        public InMemoryInteractiveActivityRepository Repo { get; }
        public InteractiveOutboxService Outbox { get; }
        public InMemorySourcePublicationGate SourceGate { get; }
        public InMemoryLearningEvidenceRecorder EvidenceRecorder { get; }

        private InteractiveTestHost(
            WebApplication app,
            SignedTokenService tokens,
            Uri baseUri,
            InMemoryInteractiveActivityRepository repo,
            InteractiveOutboxService outbox,
            InMemorySourcePublicationGate sourceGate,
            InMemoryLearningEvidenceRecorder evidenceRecorder)
        {
            this.app = app;
            this.tokens = tokens;
            this.baseUri = baseUri;
            Repo = repo;
            Outbox = outbox;
            SourceGate = sourceGate;
            EvidenceRecorder = evidenceRecorder;
        }

        public static async Task<InteractiveTestHost> StartAsync(DbContextOptions<ExamReadinessDbContext>? examOptions = null)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");

            var tokens = new SignedTokenService("interactive-phase2-3-test-signing-key-0123456789-abcdef");
            var repo = new InMemoryInteractiveActivityRepository();
            var options = new InteractiveBuilderOptions { FallbackToDeterministicTemplate = true, RateLimitAttemptsPerMinute = 20 };
            var provider = new UnavailableProvider();
            var outbox = new InteractiveOutboxService(repo, provider, options);
            var sourceGate = new InMemorySourcePublicationGate();
            var evidenceRecorder = new InMemoryLearningEvidenceRecorder();
            var identityLookup = new StubPrincipalResolver(new Dictionary<Guid, AcademicPrincipal>
            {
                [ManagerId] = new(ManagerId, "manager@example.test", "Quản lý học thuật", ["ACADEMIC_MANAGER"]),
                [StudentAId] = new(StudentAId, "student-a@example.test", "Nguyễn Minh An", ["STUDENT"]),
                [StudentBId] = new(StudentBId, "student-b@example.test", "Trần Bảo Bình", ["STUDENT"])
            });

            builder.Services.AddSingleton(tokens);
            builder.Services.AddSingleton(options);
            builder.Services.AddSingleton<IInteractiveActivityRepository>(repo);
            builder.Services.AddSingleton<IInteractiveSpecProvider>(provider);
            builder.Services.AddSingleton(outbox);
            if (examOptions == null) builder.Services.AddSingleton<ISourcePublicationGate>(sourceGate);
            else
            {
                builder.Services.AddScoped(_ => new ExamReadinessDbContext(examOptions));
                builder.Services.AddScoped<ISourcePublicationGate, SqlSourcePublicationGate>();
            }
            builder.Services.AddSingleton<ILearningEvidenceRecorder>(evidenceRecorder);
            builder.Services.AddSingleton<IInteractivePrincipalResolver>(identityLookup);
            builder.Services.AddSingleton<InteractiveRateLimiter>();

            var app = builder.Build();
            app.MapAcademicInteractiveEndpoints();
            app.MapStudentInteractiveEndpoints();
            await app.StartAsync();

            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            return new InteractiveTestHost(app, tokens, new Uri(address), repo, outbox, sourceGate, evidenceRecorder);
        }

        public HttpClient StudentClient() => ClientAs(StudentAId, ["STUDENT"]);
        public HttpClient ManagerClient() => ClientAs(ManagerId, ["ACADEMIC_MANAGER"]);

        public HttpClient ClientAs(Guid userId, IReadOnlyList<string> roles)
        {
            var (jwt, _) = tokens.Issue(userId, $"{userId:N}@example.test", roles, TimeSpan.FromMinutes(15));
            var client = new HttpClient { BaseAddress = baseUri };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    private sealed class UnavailableProvider : IInteractiveSpecProvider
    {
        public string ProviderName => "test-offline";
        public Task<InteractiveProviderResult> GenerateSpecAsync(CanonicalLessonSnapshot snapshot, ActivityPlanDecision plan, InteractiveBuilderOptions options, CancellationToken ct) =>
            Task.FromResult(InteractiveProviderResult.Unavailable("Offline test provider", transient: false));
    }

    private sealed class StubPrincipalResolver(IReadOnlyDictionary<Guid, AcademicPrincipal> map) : IInteractivePrincipalResolver
    {
        public Task<AcademicPrincipal?> AuthenticateStudentAsync(string email, string password, CancellationToken ct) =>
            Task.FromResult<AcademicPrincipal?>(null);
        public Task<AcademicPrincipal?> GetPrincipalAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult(map.TryGetValue(userId, out var p) ? p : null);
        public Task AuditQuietlyAsync(Guid actorId, string action, string entityType, Guid? entityId, object metadata, CancellationToken ct) =>
            Task.CompletedTask;
    }
}
