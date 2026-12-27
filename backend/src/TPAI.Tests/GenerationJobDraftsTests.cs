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
            job.AcademicValidationCheckpointLessons = [lesson];
            await staging.SaveJobAsync(job, CancellationToken.None);

            var restored = await staging.GetJobAsync(job.Id, CancellationToken.None);
            Assert.NotNull(restored);
            Assert.Equal(3, restored!.AcademicValidationBaseRevision);
            Assert.Equal("history-hash", restored.AcademicValidationHistoryHash);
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
