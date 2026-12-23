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
    }

    private static JsonElement Json(string value)
    {
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
