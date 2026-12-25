using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class InteractiveBuilderPhase1Tests
{
    private static ApprovedLessonSqlRecord CreateApprovedRecord(
        string subjectCode = "MATH",
        string subjectName = "Toán học",
        string domain = "Hàm số và đồ thị",
        string topic = "Hàm số bậc hai y = ax^2 + bx + c",
        string skillName = "Vẽ và khảo sát đồ thị hàm số bậc hai",
        string objective = "Xác định đỉnh, trục đối xứng và chiều bề lõm của parabol",
        string body = "Hàm số bậc hai có dạng y = ax^2 + bx + c với a khác 0. Đỉnh parabol I(-b/2a; -Δ/4a). Khi a > 0 đồ thị mở lên trên, khi a < 0 đồ thị mở xuống dưới. Ví dụ xét y = x^2 - 2x - 3 có đỉnh I(1; -4) và đi qua (0; -3), (3; 0).",
        bool objectiveFallback = false,
        string citationStatus = "VERIFIED",
        bool flowApproved = true)
    {
        var skillId = Guid.NewGuid();
        var contentJson = JsonSerializer.Serialize(new
        {
            title = $"Bài học {subjectName}",
            body,
            schemaVersion = 1,
            domain,
            topic,
            objective,
            originalTaxonomy = objectiveFallback
                ? null
                : new
                {
                    domain,
                    topic,
                    skills = new[] { new { name = skillName, objectives = new[] { objective } } },
                    objectives = new[] { objective }
                },
            skillProposals = new[]
            {
                new
                {
                    id = skillId,
                    name = objectiveFallback ? objective : skillName,
                    objectives = new[] { objective }
                }
            },
            citations = new[]
            {
                new
                {
                    value = $"SGK {subjectName} lớp 9, trang 42",
                    status = citationStatus,
                    evidence = citationStatus == "VERIFIED" ? "Đối chiếu trang 42 SGK chuẩn" : null
                }
            },
            provenance = new
            {
                deepTutorBookId = "book-phase1-01",
                pageId = "page-01",
                generationJobId = Guid.NewGuid(),
                sourceId = Guid.NewGuid(),
                sha256 = new string('a', 64)
            }
        });

        return new ApprovedLessonSqlRecord(
            FlowId: Guid.NewGuid(),
            FlowRevision: 2,
            FlowApprovedAt: flowApproved ? DateTime.UtcNow.AddMinutes(-5) : null,
            FlowPublishedAt: null,
            AcademicOwnerId: Guid.NewGuid(),
            SchoolId: Guid.NewGuid(),
            ExamTrackId: Guid.NewGuid(),
            CurriculumVersionId: Guid.NewGuid(),
            CurriculumUnitId: Guid.NewGuid(),
            LessonContentId: Guid.NewGuid(),
            LessonVersion: 1,
            LessonTitle: $"Bài học {subjectName}",
            LessonApprovalStatus: "DRAFT",
            ContentJson: contentJson,
            SubjectId: Guid.NewGuid(),
            SubjectCode: subjectCode,
            SubjectName: subjectName,
            Grade: 9,
            DomainId: Guid.NewGuid(),
            DomainName: domain,
            TopicId: Guid.NewGuid(),
            TopicName: topic,
            Skills: [new CanonicalSkillRef(skillId, $"{subjectCode}_01", objectiveFallback ? objective : skillName, objective)]);
    }

    [Fact]
    public void CanonicalLessonAdapter_PreservesProvenanceHashAndFlagsObjectiveFallback()
    {
        var explicitRecord = CreateApprovedRecord(objectiveFallback: false);
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(explicitRecord);

        Assert.Equal(explicitRecord.LessonContentId, snapshot.LessonContentId);
        Assert.Equal(explicitRecord.CurriculumVersionId, snapshot.CurriculumVersionId);
        Assert.Equal(explicitRecord.FlowId, snapshot.FlowId);
        Assert.Equal(explicitRecord.FlowRevision, snapshot.FlowRevision);
        Assert.Equal(64, snapshot.LessonContentHash.Length);
        Assert.Equal("EXPLICIT_VERIFIED", snapshot.TaxonomyConfidence);
        Assert.False(snapshot.RequiresSkillConfirmation);
        Assert.Single(snapshot.Skills);
        Assert.Equal("book-phase1-01", snapshot.Provenance.DeepTutorBookId);
        Assert.Equal(new string('a', 64), snapshot.SourceFileHash);

        var fallbackRecord = CreateApprovedRecord(objectiveFallback: true);
        var fallbackSnapshot = CanonicalLessonAdapter.CreateSnapshot(fallbackRecord);
        Assert.Equal("OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION", fallbackSnapshot.TaxonomyConfidence);
        Assert.True(fallbackSnapshot.RequiresSkillConfirmation);
    }

    [Fact]
    public void CanonicalLessonAdapter_RejectsUnapprovedFlowOrMissingProvenance()
    {
        var unapproved = CreateApprovedRecord(flowApproved: false);
        Assert.Throws<InteractiveDomainException>(() => CanonicalLessonAdapter.CreateSnapshot(unapproved));

        var noSkills = CreateApprovedRecord() with { Skills = [] };
        Assert.Throws<InteractiveDomainException>(() => CanonicalLessonAdapter.CreateSnapshot(noSkills));
    }

    [Fact]
    public void CanonicalLessonAdapter_reads_objectives_separately_when_skill_has_no_learning_objective()
    {
        const string objective = "Sau bài, học sinh giải đúng ít nhất 4/5 phương trình bậc hai.";
        var record = CreateApprovedRecord(objective: "");
        var content = JsonNode.Parse(record.ContentJson!)!.AsObject();
        content["learningObjectives"] = JsonSerializer.SerializeToNode(new[]
        {
            new
            {
                id = Guid.NewGuid(),
                text = objective,
                skillIds = new[] { record.Skills[0].SkillId },
                assessmentCriteria = "Ít nhất 4/5 câu đúng.",
                lessonId = record.CurriculumUnitId,
                revision = record.FlowRevision,
                sourceEvidence = Array.Empty<string>()
            }
        });
        var detachedSkill = record.Skills[0] with { LearningObjective = null };
        var updated = record with { ContentJson = content.ToJsonString(), Skills = [detachedSkill] };

        var snapshot = CanonicalLessonAdapter.CreateSnapshot(updated);

        Assert.Equal([objective], snapshot.LearningObjectives);
        Assert.Null(Assert.Single(snapshot.Skills).LearningObjective);
    }

    [Theory]
    [InlineData("MATH", "Toán học", "Hàm số và đồ thị", "Hàm số bậc hai", "quadratic_explorer")]
    [InlineData("ENGLISH", "Tiếng Anh", "Grammar & Syntax", "Conditional Sentences", "sentence_builder")]
    [InlineData("LITERATURE", "Ngữ văn", "Đọc hiểu văn bản", "Biện pháp tu từ trong thơ", "text_annotation")]
    [InlineData("PHYSICS", "Vật lý", "Cơ học", "Định luật II Newton và chuyển động", "motion_explorer")]
    [InlineData("CHEMISTRY", "Hóa học", "Phản ứng hóa học", "Cân bằng phương trình hóa học", "equation_balancer")]
    [InlineData("BIOLOGY", "Sinh học", "Tế bào học", "Cấu tạo tế bào thực vật", "anatomy_labeler")]
    [InlineData("HISTORY", "Lịch sử", "Lịch sử Việt Nam hiện đại", "Các mốc cách mạng 1930-1945", "timeline_reconstruction")]
    [InlineData("GEOGRAPHY", "Địa lý", "Địa lý tự nhiên Việt Nam", "Các miền khí hậu Việt Nam", "map_region_explorer")]
    public void ActivityPlanner_AndDeterministicTemplate_ProduceValidSpecsForAllEightSubjects(
        string subjectCode, string subjectName, string domain, string topic, string expectedActivityType)
    {
        var record = CreateApprovedRecord(
            subjectCode: subjectCode,
            subjectName: subjectName,
            domain: domain,
            topic: topic,
            skillName: $"Kỹ năng {topic}",
            objective: $"Vận dụng kiến thức về {topic} để giải quyết tình huống thực hành",
            body: $"Nội dung bài học chuẩn về {topic} thuộc mạch {domain} môn {subjectName}. Học sinh thực hành phân tích, đối chiếu số liệu, giải thích cơ chế và kiểm chứng kết quả theo SGK chuẩn đã phê duyệt.");

        var snapshot = CanonicalLessonAdapter.CreateSnapshot(record);
        var plan = ActivityPlanner.Plan(snapshot);

        Assert.True(plan.Supported, $"Môn {subjectCode} phải được hỗ trợ lập kế hoạch: {plan.Reason}");
        Assert.Equal(expectedActivityType, plan.ActivityType);

        var spec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(snapshot, plan, "1.0.0");
        var validation = ActivitySpecValidator.Validate(spec, snapshot);

        Assert.NotEqual(ActivityValidationStates.Blocked, validation.State);
        Assert.NotEqual(ActivityValidationStates.Unsupported, validation.State);
        Assert.Empty(validation.Errors);

        // Đảm bảo StripHiddenAnswers loại sạch đáp án bí mật trước khi gửi học sinh
        var publicSpecJson = ActivitySpecValidator.StripHiddenAnswers(spec);
        Assert.DoesNotContain("answerKey", publicSpecJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("acceptedSentences", publicSpecJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expectedAnnotations", publicSpecJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ActivityPlanner_ReturnsUnsupportedForTooShortOrUnsupportedContent()
    {
        var weak = CreateApprovedRecord(
            subjectCode: "UNKNOWN_ELECTIVE",
            subjectName: "Môn thử nghiệm không rõ",
            domain: "Khác",
            topic: "Ghi chú ngắn",
            body: "Nội dung rất ngắn.");
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(weak);
        var plan = ActivityPlanner.Plan(snapshot);

        Assert.False(plan.Supported);
        Assert.Equal(ActivityValidationStates.Unsupported, plan.ValidationState);
    }

    [Fact]
    public void ActivitySpecValidator_RejectsMaliciousPayloadsPrototypePollutionAndUnknownFields()
    {
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord());
        var plan = ActivityPlanner.Plan(snapshot);
        var validSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(snapshot, plan, "1.0.0");

        // 1. Tiêm thẻ script / javascript: vào hướng dẫn
        var xssSpec = validSpec with
        {
            Instructions = validSpec.Instructions with { Goal = "<script>alert(1)</script> Khảo sát parabol" }
        };
        var xssResult = ActivitySpecValidator.Validate(xssSpec, snapshot);
        Assert.Equal(ActivityValidationStates.Blocked, xssResult.State);
        Assert.Contains(xssResult.Errors, e => e.Code == "UNSAFE_CONTENT");

        // 2. Prototype pollution & unknown executable field trong configuration
        var pollutedConfig = JsonDocument.Parse("""
        {
          "__proto__": { "admin": true },
          "onClick": "window.location='https://evil.example'",
          "initial": { "a": 1, "b": 0, "c": 0 }
        }
        """).RootElement.Clone();
        var pollutedSpec = validSpec with { Configuration = pollutedConfig };
        var pollutedResult = ActivitySpecValidator.Validate(pollutedSpec, snapshot);
        Assert.Equal(ActivityValidationStates.Blocked, pollutedResult.State);
        Assert.Contains(pollutedResult.Errors, e => e.Code is "FORBIDDEN_KEY" or "UNKNOWN_FIELD");

        // 3. Asset không có giấy phép hợp lệ
        var unlicensedSpec = validSpec with
        {
            Assets = [new ActivityAssetRef("img-1", "EXTERNAL_IMAGE", "COPYRIGHTED_UNLICENSED", "Unknown", "https://pirate.example/a.png")]
        };
        var assetResult = ActivitySpecValidator.Validate(unlicensedSpec, snapshot);
        Assert.Equal(ActivityValidationStates.Blocked, assetResult.State);
        Assert.Contains(assetResult.Errors, e => e.Code == "UNLICENSED_OR_UNSAFE_ASSET");
    }

    [Fact]
    public void ActivitySpecValidator_EnforcesSubjectSpecificPedagogicalConstraints()
    {
        // Toán: phát hiện đỉnh parabol bị cắt khỏi miền yDomain (cropped vertex)
        var mathSnap = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord());
        var mathSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(mathSnap, ActivityPlanner.Plan(mathSnap), "1.0.0");
        var croppedMathConfig = JsonDocument.Parse("""
        {
          "aRange": { "min": -3, "max": 3, "step": 0.5 },
          "bRange": { "min": -6, "max": 6, "step": 1 },
          "cRange": { "min": -6, "max": 6, "step": 1 },
          "initial": { "a": 1, "b": -2, "c": -10 },
          "xDomain": { "min": -5, "max": 5 },
          "yDomain": { "min": -5, "max": 5 },
          "predictionPrompt": "Tìm đỉnh parabol",
          "answerKey": { "vertexX": 1, "vertexY": -11, "opensUp": true, "sampleX": 2, "sampleY": -10 }
        }
        """).RootElement.Clone();
        var mathValidation = ActivitySpecValidator.Validate(mathSpec with { Configuration = croppedMathConfig }, mathSnap);
        Assert.Equal(ActivityValidationStates.Blocked, mathValidation.State);
        Assert.Contains(mathValidation.Errors, e => e.Code == "MATH_CROPPED_VERTEX");

        // Hóa: từ chối phương trình mất cân bằng nguyên tử
        var chemSnap = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord(
            subjectCode: "CHEMISTRY", subjectName: "Hóa học", domain: "Phản ứng hóa học", topic: "Cân bằng phương trình"));
        var chemSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(chemSnap, ActivityPlanner.Plan(chemSnap), "1.0.0");
        var unbalancedConfig = JsonDocument.Parse("""
        {
          "equationDisplay": "Fe + O2 -> Fe3O4",
          "reactants": [{ "formula": "Fe", "label": "Sắt" }, { "formula": "O2", "label": "Oxi" }],
          "products": [{ "formula": "Fe3O4", "label": "Oxit sắt từ" }],
          "maxCoefficient": 12,
          "answerKey": { "coefficients": [2, 2, 1] }
        }
        """).RootElement.Clone();
        var chemValidation = ActivitySpecValidator.Validate(chemSpec with { Configuration = unbalancedConfig }, chemSnap);
        Assert.Equal(ActivityValidationStates.Blocked, chemValidation.State);
        Assert.Contains(chemValidation.Errors, e => e.Code == "CHEMISTRY_ATOMS_UNBALANCED");

        // Vật lý: từ chối khối lượng <= 0 hoặc sai định luật II Newton
        var physSnap = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord(
            subjectCode: "PHYSICS", subjectName: "Vật lý", domain: "Cơ học", topic: "Định luật II Newton"));
        var physSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(physSnap, ActivityPlanner.Plan(physSnap), "1.0.0");
        var badPhysConfig = JsonDocument.Parse("""
        {
          "scenario": "Đẩy xe trên mặt phẳng ngang không ma sát",
          "massRangeKg": { "min": 1, "max": 20, "step": 1, "initial": 4 },
          "forceRangeN": { "min": 0, "max": 40, "step": 2, "initial": 12 },
          "timeRangeS": { "min": 0, "max": 10, "step": 1, "initial": 5 },
          "initialVelocityMs": 0,
          "units": { "mass": "kg", "force": "N", "time": "s", "acceleration": "m/s^2", "velocity": "m/s", "distance": "m" },
          "predictionPrompt": "Tính gia tốc và quãng đường",
          "answerKey": { "acceleration": 99, "finalVelocity": 15, "distance": 37.5, "tolerance": 0.1 }
        }
        """).RootElement.Clone();
        var physValidation = ActivitySpecValidator.Validate(physSpec with { Configuration = badPhysConfig }, physSnap);
        Assert.Equal(ActivityValidationStates.Blocked, physValidation.State);
        Assert.Contains(physValidation.Errors, e => e.Code == "PHYSICS_EQUATION_MISMATCH");

        // Ngữ văn: cấm tự động chấm bài luận mở bằng một LLM assertion duy nhất
        var litSnap = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord(
            subjectCode: "LITERATURE", subjectName: "Ngữ văn", domain: "Đọc hiểu", topic: "Biện pháp tu từ"));
        var litSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(litSnap, ActivityPlanner.Plan(litSnap), "1.0.0");
        var unsafeLitSpec = litSpec with
        {
            Assessment = litSpec.Assessment with { GradingMode = "SINGLE_LLM_AUTO_ESSAY" }
        };
        var litValidation = ActivitySpecValidator.Validate(unsafeLitSpec, litSnap);
        Assert.Equal(ActivityValidationStates.Blocked, litValidation.State);
        Assert.Contains(litValidation.Errors, e => e.Code == "LITERATURE_UNSAFE_AUTO_GRADING");

        // Lịch sử: cấm sự kiện thiếu nguồn trích dẫn
        var histSnap = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord(
            subjectCode: "HISTORY", subjectName: "Lịch sử", domain: "Lịch sử Việt Nam", topic: "Cách mạng tháng Tám"));
        var histSpec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(histSnap, ActivityPlanner.Plan(histSnap), "1.0.0");
        var uncitedHistConfig = JsonDocument.Parse("""
        {
          "eraTitle": "Giai đoạn 1930-1945",
          "events": [
            { "id": "e1", "year": 1930, "title": "Thành lập Đảng", "summary": "Hội nghị hợp nhất", "citation": "" },
            { "id": "e2", "year": 1945, "title": "Cách mạng tháng Tám", "summary": "Giành chính quyền", "citation": "SGK Lịch sử 9" }
          ],
          "causalPrompt": "Chọn ý nghĩa chính",
          "causalOptions": [{ "id": "c1", "label": "Mở ra kỷ nguyên độc lập" }],
          "answerKey": { "orderedEventIds": ["e1", "e2"], "correctCausalOptionId": "c1" }
        }
        """).RootElement.Clone();
        var histValidation = ActivitySpecValidator.Validate(histSpec with { Configuration = uncitedHistConfig }, histSnap);
        Assert.Equal(ActivityValidationStates.Blocked, histValidation.State);
        Assert.Contains(histValidation.Errors, e => e.Code == "HISTORY_MISSING_CITATION");
    }

    [Fact]
    public async Task OutboxLifecycle_DeduplicatesRetriesHonestBlockedAndNeverAutoPublishes()
    {
        var repo = new InMemoryInteractiveActivityRepository();
        var snapshot = CanonicalLessonAdapter.CreateSnapshot(CreateApprovedRecord());
        var failingProvider = new StubInteractiveProvider(failTimes: 99);
        var options = new InteractiveBuilderOptions
        {
            GeneratorVersion = "1.0.0",
            MaxRetryAttempts = 2,
            MaxConcurrentJobs = 2,
            FallbackToDeterministicTemplate = false
        };
        var outbox = new InteractiveOutboxService(repo, failingProvider, options);

        // Enqueue 2 lần cùng snapshot -> deduplication key giống hệt, chỉ tạo 1 job duy nhất
        var job1 = await outbox.EnqueueAfterApprovalAsync(snapshot, snapshot.AcademicOwnerId, CancellationToken.None);
        var job2 = await outbox.EnqueueAfterApprovalAsync(snapshot, snapshot.AcademicOwnerId, CancellationToken.None);
        Assert.Equal(job1.Id, job2.Id);
        Assert.Equal(job1.DeduplicationKey, job2.DeduplicationKey);

        // Chạy xử lý khi provider sập & fallback tắt -> phải trả về BLOCKED trung thực, không giả thành công
        var processedBlocked = await outbox.ProcessJobAsync(job1.Id, CancellationToken.None);
        Assert.Equal("BLOCKED", processedBlocked.Status);
        Assert.Empty(await repo.ListActivitiesAsync(null, CancellationToken.None));

        // Bật fallback an toàn + tạo job regenerate thủ công -> sinh DRAFT (không bao giờ auto-publish)
        var fallbackOutbox = new InteractiveOutboxService(repo, failingProvider, options with { FallbackToDeterministicTemplate = true });
        var regenJob = await fallbackOutbox.EnqueueManualRegenerateAsync(snapshot, snapshot.AcademicOwnerId, CancellationToken.None);
        Assert.NotEqual(job1.Id, regenJob.Id);

        var processedOk = await fallbackOutbox.ProcessJobAsync(regenJob.Id, CancellationToken.None);
        Assert.Equal("COMPLETED", processedOk.Status);
        Assert.True(processedOk.UsedFallbackTemplate);

        var activities = await repo.ListActivitiesAsync(null, CancellationToken.None);
        var created = Assert.Single(activities);
        Assert.Equal("DRAFT", created.Status);
        Assert.Equal(ActivityValidationStates.RequiresManualReview, created.ValidationState);
        Assert.Null(created.PublishedAt);

        // Khi nguồn bài học hoặc trích dẫn thay đổi -> đánh dấu STALE
        var staleCount = await outbox.MarkActivitiesStaleForLessonAsync(snapshot.LessonContentId, "Trích dẫn nguồn đã thay đổi", CancellationToken.None);
        Assert.Equal(1, staleCount);
        var reloaded = await repo.GetActivityAsync(created.Id, CancellationToken.None);
        Assert.True(reloaded!.IsStale);
        Assert.Equal("STALE", reloaded.Status);
    }

    [Fact]
    public void InteractiveDbContext_MapsAllSixInteractiveTablesWithKeysAndIndexes()
    {
        const string modelOnlyConnectionString = "Server=(localdb)\\MSSQLLocalDB;Database=InteractiveModelOnly_Test;Trusted_Connection=True;TrustServerCertificate=True";
        using var db = new InteractiveDbContext(
            new DbContextOptionsBuilder<InteractiveDbContext>().UseSqlServer(modelOnlyConnectionString).Options);

        var tables = db.Model.GetEntityTypes()
            .Select(e => e.GetTableName())
            .Where(n => n is not null)
            .Select(n => n!)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(
            [
                "canonical_lesson_snapshots",
                "interactive_activities",
                "interactive_activity_attempts",
                "interactive_activity_reviews",
                "interactive_activity_versions",
                "interactive_generation_jobs"
            ],
            tables);

        foreach (var entity in db.Model.GetEntityTypes())
        {
            Assert.NotNull(entity.FindPrimaryKey());
        }
    }

    private sealed class StubInteractiveProvider(int failTimes) : IInteractiveSpecProvider
    {
        private int calls;
        public string ProviderName => "stub-llm";

        public Task<InteractiveProviderResult> GenerateSpecAsync(
            CanonicalLessonSnapshot snapshot,
            ActivityPlanDecision plan,
            InteractiveBuilderOptions options,
            CancellationToken ct)
        {
            calls++;
            if (calls <= failTimes)
                return Task.FromResult(InteractiveProviderResult.Unavailable("Nhà cung cấp LLM tạm thời không khả dụng (mô phỏng)."));
            var spec = DeterministicActivityTemplateGenerator.BuildTemplateSpec(snapshot, plan, options.GeneratorVersion);
            return Task.FromResult(InteractiveProviderResult.Succeeded(spec, ProviderName, 320, 480, 0.004m));
        }
    }
}
