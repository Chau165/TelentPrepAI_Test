using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class GenerationJobDraftsTests
{
    [Fact]
    public void Legacy_job_without_validation_status_is_unknown_not_assumed_not_run()
    {
        var job = System.Text.Json.JsonSerializer.Deserialize<GenerationJobManifest>("{}")!;
        Assert.Equal("UNKNOWN", job.AcademicValidationStatus);
    }

    [Fact]
    public void Academic_validation_resume_key_and_checkpoint_matching_are_revision_bound()
    {
        var flowId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var supplied = BlueprintFlow.AcademicValidationResumeKey(flowId, ownerId, 3, " manager-action-1 ", "history-a");
        Assert.Equal(supplied, BlueprintFlow.AcademicValidationResumeKey(flowId, ownerId, 3, "manager-action-1", "history-b"));
        Assert.NotEqual(
            BlueprintFlow.AcademicValidationResumeKey(flowId, ownerId, 3, null, "history-a"),
            BlueprintFlow.AcademicValidationResumeKey(flowId, ownerId, 3, null, "history-b"));

        var block = new LessonBlock("b1", "text", "ready", "", JsonSerializer.SerializeToElement(new { body = "Base" }), [], "Base", null);
        var current = MakeLesson("pg_1", "Bài kiểm định lại") with { Blocks = [block] };
        var checkpoint = current with { AutomaticValidationDiagnostics = ["b1: pending"] };
        Assert.True(BlueprintFlow.AcademicValidationCheckpointMatches([current], [checkpoint]));
        var changed = current with { Blocks = [block with { EditedText = "Changed" }] };
        Assert.False(BlueprintFlow.AcademicValidationCheckpointMatches([current], [changed]));
    }

    [Fact]
    public void Resume_helpers_recognize_persisted_checkpoint_and_augment_unpersisted_diagnostics()
    {
        var flowId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var block = new LessonBlock("b1", "text", "ready", "", JsonSerializer.SerializeToElement(new { body = "Base" }), [], "Base", null);
        var current = MakeLesson("pg_1", "Bài tiếp tục kiểm định") with { Blocks = [block] };
        var checkpoint = current with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] };
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [current])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flowId,
            CreatedBy = ownerId,
            Blueprint = true,
            Status = "RUNNING",
            AcademicValidationStatus = "RUNNING",
            AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history),
            AcademicValidationCheckpointLessons = [checkpoint]
        };

        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, [current]));
        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 1, [current]));
        var changedCurrent = current with { Blocks = [block with { EditedText = "Changed" }] };
        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, [changedCurrent]));

        var summary = BlueprintReviewPolicy.Build([current], null, "", null, 2027);
        Assert.Empty(summary.TechnicalFailures);
        var rows = BlueprintFlow.IncludePendingValidationDiagnostics([current], [job], flowId, ownerId, 1, history);
        var augmented = BlueprintReviewPolicy.Build(rows, null, "", null, 2027);
        Assert.Contains("b1: verifier timed out", augmented.TechnicalFailures);
        Assert.False(augmented.CanApprove);
        Assert.False(augmented.CanPublish);
        var appendedHistory = BlueprintHistory.Write([
            new BlueprintRevision("base", [current]), new BlueprintRevision("validated", [checkpoint])
        ]);
        var appendedRows = BlueprintHistory.Read(appendedHistory, 2)[1].Lessons;
        var augmentedAfterAppend = BlueprintReviewPolicy.Build(
            BlueprintFlow.IncludePendingValidationDiagnostics(appendedRows, [job], flowId, ownerId, 2, appendedHistory),
            null, "", null, 2027);
        Assert.Contains("b1: verifier timed out", augmentedAfterAppend.TechnicalFailures);
    }

    [Fact]
    public void Resume_does_not_treat_an_unproven_revision_as_a_persisted_checkpoint()
    {
        var block = new LessonBlock("b1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Base" }), [], "Base", null);
        var current = MakeLesson("pg_1", "Current") with { Blocks = [block] };
        var checkpoint = current with { Title = "Different revision", AutomaticValidationDiagnostics = ["b1: verifier timed out"] };
        var job = new GenerationJobManifest
        {
            AcademicValidationBaseRevision = 1,
            AcademicValidationCheckpointLessons = [checkpoint]
        };

        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, [current]));
    }

    [Fact]
    public void Resume_recognizes_only_the_exact_persisted_result_and_checkpoint()
    {
        var block = new LessonBlock("b1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Base" }), [], "Base", null);
        var before = MakeLesson("pg_1", "Before") with { Blocks = [block] };
        var checkpoint = before with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] };
        var history = BlueprintHistory.Write([
            new BlueprintRevision("base", [before]),
            new BlueprintRevision("Kiểm định học thuật tự động (tiếp tục)", [checkpoint])
        ]);
        var current = BlueprintHistory.Read(history, 2)[1].Lessons;
        var job = new GenerationJobManifest
        {
            AcademicValidationBaseRevision = 1,
            AcademicValidationCheckpointLessons = [checkpoint],
            AcademicValidationResultHistoryHash = AcademicAutoValidator.Hash(history)
        };

        Assert.True(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, current, history));
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var restored = JsonSerializer.Deserialize<GenerationJobManifest>(JsonSerializer.Serialize(job, options), options)!;
        Assert.True(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(restored, 1, 2, current, history));
        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, current, history + " "));
        var changedCheckpoint = checkpoint with { AutomaticValidationDiagnostics = [] };
        job.AcademicValidationCheckpointLessons = [changedCheckpoint];
        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, current, history));
        job.AcademicValidationCheckpointLessons = [checkpoint];
        job.AcademicValidationResultHistoryHash = null;
        Assert.False(BlueprintFlow.TryRecognizePersistedAcademicValidationResume(job, 1, 2, current, history));
    }

    [Fact]
    public void Stale_generation_status_reconciles_only_for_completed_current_revision_without_technical_diagnostics()
    {
        var flowId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var lesson = MakeLesson("pg_1", "Current") with
        {
            AutomaticValidationDiagnostics =
            ["b1: localized candidate invalidated a dependent source-coverage record; original block remains authoritative"]
        };
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flowId,
            CreatedBy = ownerId,
            Blueprint = true,
            Status = "COMPLETED",
            Stage = "CONTENT_RETRIEVED",
            AcademicValidationStatus = "TECHNICAL_PENDING",
            BlueprintRevision = 1,
            ExternalBookId = lesson.Book
        };

        Assert.True(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(job, flowId, ownerId, 1, [lesson]));
        Assert.False(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(job, flowId, ownerId, 2, [lesson]));
        Assert.False(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(
            job, flowId, Guid.NewGuid(), 1, [lesson]));
        job.ExternalBookId = "bk_other";
        Assert.False(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(job, flowId, ownerId, 1, [lesson]));
        job.ExternalBookId = lesson.Book;

        var technical = lesson with
        {
            AutomaticValidationDiagnostics = ["b1: verifier unavailable or invalid result (verifier timed out)"]
        };
        Assert.False(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(job, flowId, ownerId, 1, [technical]));

        job.AcademicValidationBaseRevision = 0;
        job.AcademicValidationResultRevision = 1;
        Assert.False(BlueprintFlow.IsReconcilableStaleGenerationValidationStatus(job, flowId, ownerId, 1, [lesson]));
    }

    [Fact]
    public void Checkpoint_technical_failure_does_not_create_a_human_claim_decision()
    {
        var flowId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        const string text = "A statement whose academic verification was interrupted.";
        var block = new LessonBlock("b1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = text }), [], text, null);
        var current = MakeLesson("pg_1", "Current") with { Blocks = [block] };
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [current])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flowId,
            CreatedBy = ownerId,
            Blueprint = true,
            Status = "FAILED",
            AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history),
            AcademicValidationCheckpointLessons = [current with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] }]
        };
        var summary = BlueprintReviewPolicy.Build([current], null, "", null, 2027);
        Assert.Contains(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1");

        var rows = BlueprintFlow.IncludePendingValidationDiagnostics([current], [job], flowId, ownerId, 1, history);
        var effective = BlueprintReviewPolicy.Build(rows, null, "", null, 2027);

        Assert.Contains("b1: verifier timed out", effective.TechnicalFailures);
        Assert.DoesNotContain(effective.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1");
        Assert.DoesNotContain(effective.Exceptions, e => e.Kind == "QUALITY" && e.BlockId == "b1" && e.Category == BlueprintReviewCategories.NeedsReview);
        Assert.Empty(current.AutomaticValidationDiagnostics);
        var stale = BlueprintFlow.IncludePendingValidationDiagnostics([current], [job], flowId, ownerId, 1, history + " ");
        Assert.Empty(Assert.Single(stale).AutomaticValidationDiagnostics);
        var otherOwner = BlueprintFlow.IncludePendingValidationDiagnostics([current], [job], flowId, Guid.NewGuid(), 1, history);
        Assert.Empty(Assert.Single(otherOwner).AutomaticValidationDiagnostics);
        job.Status = "COMPLETED";
        var completed = BlueprintFlow.IncludePendingValidationDiagnostics([current], [job], flowId, ownerId, 1, history);
        Assert.Empty(Assert.Single(completed).AutomaticValidationDiagnostics);
    }

    [Theory]
    [InlineData("RUNNING", "RUNNING")]
    [InlineData("FAILED", "INTERRUPTED")]
    public void Unfinished_validation_without_a_checkpoint_remains_system_pending(string jobStatus, string validationStatus)
    {
        var flow = Guid.NewGuid();
        var owner = Guid.NewGuid();
        const string text = "A claim awaiting the independent verifier.";
        var block = new LessonBlock("b1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = text }), [], text, null);
        var lesson = MakeLesson("pg_1", "Current") with { Blocks = [block] };
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [lesson])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flow, CreatedBy = owner, Blueprint = true, Status = jobStatus,
            AcademicValidationStatus = validationStatus, AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history)
        };

        var effective = BlueprintReviewPolicy.Build(
            BlueprintFlow.IncludePendingValidationDiagnostics([lesson], [job], flow, owner, 1, history),
            null, "", null, 2027);

        Assert.NotEmpty(effective.TechnicalFailures);
        Assert.DoesNotContain(effective.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1");
        Assert.False(effective.CanApprove);
        Assert.False(effective.CanPublish);
        Assert.Empty(lesson.AutomaticValidationDiagnostics);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void System_pending_does_not_hide_a_confirmed_incorrect_claim(bool machineIncorrect)
    {
        var flow = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var block = new LessonBlock("b1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Incorrect statement." }), [], "Incorrect statement.", null);
        var lesson = MakeLesson("pg_1", "Current") with { Blocks = [block] };
        var incorrect = Assert.Single(BlueprintBook.ClaimsForReview(lesson)) with
        {
            MachineResult = machineIncorrect ? "INCORRECT" : "NOT_RUN",
            ReviewerDecision = machineIncorrect ? "UNREVIEWED" : "CONTRADICTED"
        };
        lesson = lesson with { ClaimEvidence = [incorrect] };
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [lesson])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flow, CreatedBy = owner, Blueprint = true, Status = "RUNNING",
            AcademicValidationStatus = "RUNNING", AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history),
            AcademicValidationCheckpointLessons = [lesson with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] }]
        };

        var effective = BlueprintReviewPolicy.Build(
            BlueprintFlow.IncludePendingValidationDiagnostics([lesson], [job], flow, owner, 1, history),
            null, "", null, 2027);

        Assert.NotEmpty(effective.TechnicalFailures);
        Assert.Contains(effective.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1" &&
            e.Category == BlueprintReviewCategories.Blocking);
    }

    [Fact]
    public void Approval_and_validation_share_a_nonblocking_flow_gate()
    {
        var first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        using var held = BlueprintFlow.AcquireAcademicValidationGates([second], CancellationToken.None);

        Assert.Throws<AcademicValidationException>(() =>
            BlueprintFlow.AcquireAcademicValidationGates([first, second], CancellationToken.None));
        using (BlueprintFlow.AcquireAcademicValidationGates([first], CancellationToken.None)) { }
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintFlow.AcquireAcademicValidationGates([second], CancellationToken.None));

        held.Dispose();
        using (BlueprintFlow.AcquireAcademicValidationGates([first, second], CancellationToken.None)) { }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() =>
            BlueprintFlow.AcquireAcademicValidationGates([first], cancelled.Token));
    }

    [Fact]
    public async Task Corrupt_job_manifest_cannot_make_readiness_appear_complete()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var job = await staging.CreateJobAsync(Guid.NewGuid(), Guid.NewGuid(), "pending", default, blueprint: true);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "generation-jobs", $"{job.Id:N}.json"), "{");

            Assert.Empty(await staging.ListJobsAsync(default));
            await Assert.ThrowsAsync<AcademicValidationException>(() => staging.ListJobsAsync(default, requireComplete: true));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task Academic_validation_checkpoint_lessons_survive_job_manifest_reload()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var staging = new SourceStagingService(new AcademicStagingOptions { RootPath = root.FullName });
            var flowId = Guid.NewGuid();
            var ownerId = Guid.NewGuid();
            var lesson = MakeLesson("pg_1", "Checkpoint") with
            {
                AutomaticValidationDiagnostics = ["b1: verifier timed out"]
            };
            var job = await staging.CreateJobAsync(flowId, ownerId, "academic-validation:test", CancellationToken.None, blueprint: true);
            job.Status = "RUNNING";
            job.Stage = "VALIDATING_ACADEMIC";
            job.AcademicValidationStatus = "RUNNING";
            job.AcademicValidationBaseRevision = 3;
            job.AcademicValidationHistoryHash = "history-hash";
            job.AcademicValidationResultHistoryHash = "result-history-hash";
            job.AcademicValidationCheckpointLessons = [lesson];
            await staging.SaveJobAsync(job, CancellationToken.None);

            var restored = await staging.GetJobAsync(job.Id, CancellationToken.None);
            Assert.NotNull(restored);
            Assert.Equal(3, restored!.AcademicValidationBaseRevision);
            Assert.Equal("history-hash", restored.AcademicValidationHistoryHash);
            Assert.Equal("result-history-hash", restored.AcademicValidationResultHistoryHash);
            Assert.Equal(["b1: verifier timed out"], Assert.Single(restored.AcademicValidationCheckpointLessons!).AutomaticValidationDiagnostics);
        }
        finally { root.Delete(true); }
    }

    private static BlueprintLesson MakeLesson(string page, string title, string book = "bk_1", string citationStatus = "UNVERIFIED") =>
        new(
            Guid.NewGuid(),
            "Đại số",
            "Hàm số",
            $"Kỹ năng {title}",
            $"Mục tiêu {title}",
            [],
            $"Chương {title}",
            title,
            $"Nội dung chi tiết của {title} với công thức $y = ax^2$. " + new string('x', 180),
            false,
            Guid.NewGuid(),
            "Toan9.pdf",
            "deadbeef",
            book,
            page,
            "SGK Toán 9 trang 12")
        {
            CitationReviews =
            [
                new BlueprintCitationEvidence(
                    "SGK Toán 9 trang 12",
                    citationStatus,
                    citationStatus == "VERIFIED" ? "https://example.edu.vn/toan9" : null,
                    citationStatus == "VERIFIED" ? Guid.NewGuid() : null,
                    citationStatus == "VERIFIED" ? DateTime.UtcNow : null,
                    citationStatus == "VERIFIED" ? "Khớp SGK" : null)
            ]
        };

    [Fact]
    public void Selects_and_projects_unapproved_blueprint_lessons_in_job_page_order()
    {
        var flowId = Guid.NewGuid();
        var lessonB = MakeLesson("pg_2", "Phương trình bậc hai", "bk_a38af64f1b");
        var lessonA = MakeLesson("pg_1", "Hàm số bậc hai", "bk_a38af64f1b");
        var otherBook = MakeLesson("pg_x", "Bài từ sách khác", "bk_other");

        var historyJson = JsonSerializer.Serialize(new[]
        {
            new BlueprintRevision("Sinh từ tài liệu", [otherBook, lessonB, lessonA])
        });
        var flow = new FlowRow(flowId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Toán", 9, 2026, 1, historyJson, DateTime.UtcNow, null, null);
        var job = new GenerationJobManifest
        {
            Id = Guid.NewGuid(),
            CurriculumVersionId = flowId,
            Status = "COMPLETED",
            Stage = "CONTENT_RETRIEVED",
            KnowledgeBaseName = "tpai-testkb",
            ExternalBookId = "bk_a38af64f1b",
            PageIds = ["pg_1", "pg_2"],
            CreatedDraftUnits = 2
        };

        var selected = GenerationJobDrafts.SelectBlueprintLessons(flow, job);
        Assert.Equal([lessonA.Id, lessonB.Id], selected.Select(l => l.Id).ToArray());

        var drafts = GenerationJobDrafts.ProjectBlueprintDrafts(selected, flow, job);
        Assert.Equal(2, drafts.Length);
        Assert.Equal("DRAFT", drafts[0].ApprovalStatus);
        Assert.Equal(lessonA.Title, drafts[0].LessonTitle);
        Assert.Equal(lessonA.Chapter, drafts[0].UnitTitle);

        using var doc = JsonDocument.Parse(drafts[0].ContentJson!);
        Assert.Contains("$y = ax^2$", doc.RootElement.GetProperty("body").GetString());
        Assert.Equal("bk_a38af64f1b", doc.RootElement.GetProperty("provenance").GetProperty("deepTutorBookId").GetString());
        Assert.Equal(flowId.ToString(), doc.RootElement.GetProperty("provenance").GetProperty("flowId").GetString());
        Assert.Equal("UNVERIFIED", doc.RootElement.GetProperty("citations")[0].GetProperty("status").GetString());
    }

    [Fact]
    public void Falls_back_to_earlier_revision_when_newer_revision_replaced_book()
    {
        var flowId = Guid.NewGuid();
        var rev1Lesson = MakeLesson("pg_old", "Bài bản cũ", "bk_old");
        var rev2Lesson = MakeLesson("pg_new", "Bài bản mới", "bk_new");

        var historyJson = JsonSerializer.Serialize(new[]
        {
            new BlueprintRevision("Lần 1", [rev1Lesson]),
            new BlueprintRevision("Lần 2", [rev2Lesson])
        });
        var flow = new FlowRow(flowId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Toán", 9, 2026, 2, historyJson, DateTime.UtcNow, null, null);
        var oldJob = new GenerationJobManifest
        {
            Id = Guid.NewGuid(),
            CurriculumVersionId = flowId,
            Status = "COMPLETED", ExternalBookId = "bk_old",
            PageIds = ["pg_old"]
        };

        var selected = GenerationJobDrafts.SelectBlueprintLessons(flow, oldJob);
        var only = Assert.Single(selected);
        Assert.Equal("Bài bản cũ", only.Title);
    }

    [Fact]
    public void SnapshotIsNeverProofOfApproval()
    {
        var (flow, job) = Snapshot();
        var draft = Assert.Single(GenerationJobDrafts.ProjectBlueprintDrafts(GenerationJobDrafts.SelectBlueprintLessons(flow, job), flow, job));
        Assert.Equal("DRAFT", draft.ApprovalStatus);
        using var doc = JsonDocument.Parse(draft.ContentJson!);
        Assert.Equal("VERIFIED_SOURCE_MATCH", doc.RootElement.GetProperty("citations")[0].GetProperty("status").GetString());
        Assert.Equal("original", doc.RootElement.GetProperty("blocks")[0].GetProperty("editedText").GetString());
        Assert.Equal("hash", doc.RootElement.GetProperty("provenance").GetProperty("sha256").GetString());
    }

    static (FlowRow, GenerationJobManifest) Snapshot()
    {
        var block = new LessonBlock("b","text","ready","",JsonSerializer.SerializeToElement(new { body="base" }),
            [JsonSerializer.SerializeToElement(new { snippet="proof" })],"base",null,"original");
        var lesson = MakeLesson("p","same","A","VERIFIED") with { Hash="hash", Blocks=[block] };
        var other = MakeLesson("p2","same","B") with { Blocks=[block] };
        var history = BlueprintHistory.Write([new("1",[lesson]),new("2",[lesson,other]),
            new("3",[lesson with { Blocks=[block with { EditedText="later" }] },other])]);
        var now = DateTime.UtcNow;
        var flow = new FlowRow(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"Toán",9,2026,3,history,now,now,now);
        return (flow,new() { Id=Guid.NewGuid(), CurriculumVersionId=flow.Id, CreatedBy=flow.OwnerId,
            ExternalBookId="A", PageIds=["p"], Status="COMPLETED" });
    }

    [Fact]
    public void CompactHistoryRestoresOrderedBlocksAndOriginalRevision()
    {
        var (flow, job) = Snapshot();
        var rows = BlueprintHistory.Read(flow.History);
        Assert.Same(rows[0].Lessons[0].Blocks[0], rows[1].Lessons[1].Blocks[0]);
        Assert.Equal("later", rows[2].Lessons[0].Blocks[0].EditedText);
        Assert.Equal("original", Assert.Single(GenerationJobDrafts.SelectBlueprintLessons(flow,job)).Blocks[0].EditedText);
        job.ExternalBookId="B";
        job.PageIds=["p2"];
        var selected = Assert.Single(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
        Assert.Equal(JsonSerializer.Serialize(rows[1].Lessons[1]), JsonSerializer.Serialize(selected));
        Assert.Equal("proof",selected.Blocks[0].SourceAnchors[0].GetProperty("snippet").GetString());
    }

    [Theory]
    [InlineData("X","p")]
    [InlineData("A","p2")]
    [InlineData("A","")]
    public void NeverSubstituteAnotherBookOrPage(string book,string page)
    {
        var (flow,job) = Snapshot();
        job.ExternalBookId=book;
        job.PageIds=page=="" ? [] : [page];
        Assert.Empty(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
    }

    [Fact]
    public void RequireExactClassicIdentityAndPreserveProvenance()
    {
        var job = new GenerationJobManifest { Id=Guid.NewGuid(), ExternalBookId="A", PageIds=["p"] };
        string Content(Guid id,string book,string page) => JsonSerializer.Serialize(new {
            provenance=new { generationJobId=id,deepTutorBookId=book,pageId=page } });
        var valid = Content(job.Id,"A","p");
        Assert.True(GenerationJobDrafts.MatchesClassic(valid,job));
        Assert.True(GenerationJobDrafts.PreservesProvenance(valid,valid));
        foreach (var invalid in new[] { "{}", "null", "bad", Content(job.Id,"B","p"), Content(job.Id,"A","q"), Content(Guid.NewGuid(),"A","p") })
        {
            Assert.False(GenerationJobDrafts.MatchesClassic(invalid,job));
            Assert.False(GenerationJobDrafts.PreservesProvenance(valid,invalid));
        }
    }

    [Fact]
    public void PartialAndFailedJobsRespectPersistedRevision()
    {
        var (flow,job) = Snapshot();
        job.Status="PARTIAL";
        Assert.Single(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
        job.Status="FAILED";
        Assert.Empty(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
        job.Status="COMPLETED";
        job.BlueprintRevision=1;
        Assert.Empty(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
        var row = BlueprintHistory.Read(flow.History)[0].Lessons[0] with { GenerationJobId=job.Id };
        flow=flow with { Revision=1, History=BlueprintHistory.Write([new("1",[row])]) };
        Assert.Single(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
        job.SourceHash="different";
        Assert.Empty(GenerationJobDrafts.SelectBlueprintLessons(flow,job));
    }

    [Fact]
    public void ExplicitHistoryFailure()
    {
        var (flow,job) = Snapshot();
        foreach (var invalid in new[] { "not-json", flow.History.Replace("SnapshotIndex\":0","SnapshotIndex\":99") })
            Assert.Throws<AcademicValidationException>(() => GenerationJobDrafts.SelectBlueprintLessons(flow with { History=invalid }, job));
        Assert.Throws<AcademicValidationException>(() => GenerationJobDrafts.SelectBlueprintLessons(flow with { Revision=4 }, job));
    }
}
