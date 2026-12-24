using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicProvenanceTests
{
    [Fact]
    public void Unrelated_anchor_snippet_does_not_establish_source_derived_provenance()
    {
        var sourceId = Guid.Parse("e80f27b7-7792-4864-b927-c684e292008e");
        var anchor = Json("""{"kind":"kb","kb_name":"math-kb","snippet":"U = I × R = 8 V"}""");
        var block = new LessonBlock("block-1", "text", "ready", "", Json("{}"), [anchor],
            "A different statement claims that the answer is 17.", null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Vật lý", "Điện học", "Định luật Ôm", "Tính điện áp",
            [], "Mạch điện", "Ví dụ", block.Text, false, sourceId, "physics.pdf", new string('a', 64),
            "book-1", "page-1", "physics.pdf")
        {
            Kb = "math-kb",
            Blocks = [block]
        };

        var origin = BlueprintBook.ClassifyProvenanceOrigin(lesson, block.Text, block, false, []);

        Assert.Equal("UNVERIFIED", origin);
        Assert.Equal("UNVERIFIED", BlueprintBook.ClassifyProvenanceOrigin(lesson,
            "U = I × R = 8 V nhưng kết quả là 17 V", block, false, []));
    }

    [Fact]
    public void Page_and_block_aliases_keep_their_scope()
    {
        var page = Json("""{"params":{"anchors":[{"ref":"page"}]},"blocks":[{"id":"b","type":"text","sourceAnchors":[{"ref":"one"}],"params":{"anchors":[{"ref":"two"}]},"payload":{"text":"Nội dung"}}]}""");
        var lesson = Assert.Single(BookContentExtractor.ExtractLessons(page));
        Assert.Equal("page", LessonBlock.Field(Assert.Single(lesson.SourceAnchors), "ref"));
        Assert.Equal(["one","two"], Assert.Single(lesson.Blocks).SourceAnchors.Select(a => LessonBlock.Field(a,"ref")));
    }

    private static JsonElement Json(string value)
    {
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
