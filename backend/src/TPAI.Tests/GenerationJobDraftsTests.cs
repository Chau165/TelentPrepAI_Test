using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class GenerationJobDraftsTests
{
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
            ExternalBookId = "bk_old",
            PageIds = ["pg_old"]
        };

        var selected = GenerationJobDrafts.SelectBlueprintLessons(flow, oldJob);
        var only = Assert.Single(selected);
        Assert.Equal("Bài bản cũ", only.Title);
    }

    [Fact]
    public void Maps_published_flow_to_approved_and_verified_citation_status()
    {
        var flowId = Guid.NewGuid();
        var lesson = MakeLesson("pg_1", "Bài đã xuất bản", "bk_pub", citationStatus: "VERIFIED");
        var historyJson = JsonSerializer.Serialize(new[] { new BlueprintRevision("Bản cuối", [lesson]) });
        var now = DateTime.UtcNow;
        var flow = new FlowRow(flowId, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Toán", 9, 2026, 1, historyJson, now, now, now);
        var job = new GenerationJobManifest { Id = Guid.NewGuid(), CurriculumVersionId = flowId, ExternalBookId = "bk_pub", PageIds = ["pg_1"] };

        var drafts = GenerationJobDrafts.ProjectBlueprintDrafts(GenerationJobDrafts.SelectBlueprintLessons(flow, job), flow, job);
        var draft = Assert.Single(drafts);
        Assert.Equal("APPROVED", draft.ApprovalStatus);
        using var doc = JsonDocument.Parse(draft.ContentJson!);
        Assert.Equal("VERIFIED_SOURCE_MATCH", doc.RootElement.GetProperty("citations")[0].GetProperty("status").GetString());
    }

    [Fact]
    public void Handles_empty_or_invalid_history_without_throwing()
    {
        var flow = new FlowRow(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, "Toán", 9, 2026, 0, "not-json", DateTime.UtcNow, null, null);
        var job = new GenerationJobManifest { Id = Guid.NewGuid(), CurriculumVersionId = flow.Id, ExternalBookId = "bk_1" };

        Assert.Empty(GenerationJobDrafts.SelectBlueprintLessons(flow, job));
    }
}
