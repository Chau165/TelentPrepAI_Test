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

    [Fact]
    public void Candidate_anchors_stay_traceable_without_becoming_citations_and_legacy_is_preserved()
    {
        var page = Json("""
        {"id":"pg_1","blocks":[{"id":"b1","type":"text","status":"ready",
          "payload":{"body":"A lesson about functions.","citation":"An explicit cited reference"},
          "source_anchors":[
            {"kind":"kb","item_id":"wrong-topic","pdf_page":6,"snippet":"A ticket exercise","evidence_role":"CANDIDATE_V1"},
            {"kind":"kb","item_id":"cross-topic","pdf_page":5,"snippet":"Cross-topic context","evidence_role":"SUPPORT"},
            {"kind":"kb","item_id":"legacy","snippet":"Legacy source reference"}
          ]}]}
        """);
        var lesson = Assert.Single(BookContentExtractor.ExtractLessons(page));
        var block = Assert.Single(lesson.Blocks);
        Assert.Equal(3, block.SourceAnchors.Length);
        Assert.Contains(block.SourceAnchors, a => LessonBlock.Field(a, "item_id") == "wrong-topic");
        Assert.Contains(lesson.Citations, c => c == "An explicit cited reference");
        Assert.Contains(lesson.Citations, c => c == "Legacy source reference");
        Assert.DoesNotContain(lesson.Citations, c => c is "A ticket exercise" or "Cross-topic context");
    }

    private static JsonElement Json(string value)
    {
        using var document = JsonDocument.Parse(value);
        return document.RootElement.Clone();
    }
}
