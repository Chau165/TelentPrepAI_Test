using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BookContentAnchorTests
{
    [Fact]
    public void ExtractLessons_preserves_page_alias_and_keeps_block_anchors_at_block_level()
    {
        var page = Json("""
        {
          "id": "pg_1",
          "sourceAnchors": [{"kind":"kb","kb_name":"math-kb","snippet":"page evidence"}],
          "blocks": [{
            "id": "block-1",
            "type": "text",
            "payload": {"text":"Lesson body"},
            "params": {"anchors":[{"kind":"kb","kb_name":"math-kb","snippet":"block evidence"}]}
          }]
        }
        """);

        var lesson = Assert.Single(BookContentExtractor.ExtractLessons(page));

        Assert.Contains(lesson.SourceAnchors, anchor => LessonBlock.Field(anchor, "snippet") == "page evidence");
        var block = Assert.Single(lesson.Blocks);
        Assert.Contains(block.SourceAnchors, anchor => LessonBlock.Field(anchor, "snippet") == "block evidence");
        Assert.DoesNotContain(lesson.SourceAnchors, anchor => LessonBlock.Field(anchor, "snippet") == "block evidence");
    }

    private static JsonElement Json(string value)
    {
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
