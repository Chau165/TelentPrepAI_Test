using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class DeepTutorObjectivesContractTests
{
    [Theory]
    [InlineData("{}", DeepTutorFieldState.Missing)]
    [InlineData("{\"learning_objectives\":null}", DeepTutorFieldState.Null)]
    [InlineData("{\"learning_objectives\":[]}", DeepTutorFieldState.Empty)]
    [InlineData("{\"learning_objectives\":\"mục tiêu\"}", DeepTutorFieldState.Malformed)]
    [InlineData("{\"learning_objectives\":[\"Mô tả parabol\"]}", DeepTutorFieldState.Populated)]
    [InlineData("{\"learning_objectives\":[{\"id\":\"lo-1\",\"text\":\"Mô tả parabol\"}]}", DeepTutorFieldState.Populated)]
    public void Objectives_preserve_provider_field_state(string json, DeepTutorFieldState expected)
    {
        using var document = JsonDocument.Parse(json);
        var chapter = DeepTutorContractNormalizer.NormalizeChapter(document.RootElement);

        Assert.Equal(expected, chapter.LearningObjectives.State);
    }

    [Fact]
    public void Missing_page_objectives_are_not_copied_from_chapter_or_skill_objectives()
    {
        using var chapterDocument = JsonDocument.Parse("""{"id":"ch-1","title":"Parabol","learning_objectives":["Mô tả parabol"],"page_ids":["pg-1"]}""");
        using var pageDocument = JsonDocument.Parse("""{"data":{"page":{"id":"pg-1","book_id":"bk-1","chapter_id":"ch-1","title":"Bài học","learning_objectives":[],"domain":"Toán","topic":"Đại số","skills":[{"name":"Vẽ đồ thị","objectives":["Vẽ đồ thị parabol"]}],"source_anchors":[{"kind":"kb","kb_name":"tpai-source","snippet":"Đồ thị có dạng parabol."}]}}}""");
        var chapter = DeepTutorContractNormalizer.NormalizeChapter(chapterDocument.RootElement);
        var page = DeepTutorContractNormalizer.NormalizePage(pageDocument.RootElement, chapter, "pg-1", "bk-1", "tpai-source");

        Assert.Equal(DeepTutorFieldState.Empty, page.LearningObjectives.State);
        Assert.Equal("Vẽ đồ thị parabol", Assert.Single(Assert.Single(page.Taxonomy.Skills).Objectives));
        Assert.Contains(page.Issues, issue => issue.Code == "PAGE_OBJECTIVES_MISSING");
        Assert.DoesNotContain(page.Issues, issue => issue.Code == "CHAPTER_OBJECTIVES_MISSING");
    }

    [Fact]
    public void Objective_alignment_uses_identical_text_or_stable_id_only()
    {
        using var chapterDocument = JsonDocument.Parse("""{"id":"ch-1","title":"Parabol","learning_objectives":[{"id":"lo-1","text":"Mô tả parabol"}],"page_ids":["pg-1"]}""");
        using var alignedDocument = JsonDocument.Parse("""{"page":{"id":"pg-1","book_id":"bk-1","chapter_id":"ch-1","title":"Bài học","learning_objectives":[{"id":"lo-1","text":"Diễn đạt khác"}],"domain":"Toán","topic":"Đại số","skills":[{"name":"Mô tả","objective":"Mô tả parabol"}],"source_anchors":[{"kind":"kb","kb_name":"tpai-source","snippet":"Đồ thị có dạng parabol."}]}}""");
        using var mismatchedDocument = JsonDocument.Parse("""{"page":{"id":"pg-1","book_id":"bk-1","chapter_id":"ch-1","title":"Bài học","learning_objectives":["Giải phương trình bậc hai"],"domain":"Toán","topic":"Đại số","skills":[{"name":"Mô tả","objective":"Mô tả parabol"}],"source_anchors":[{"kind":"kb","kb_name":"tpai-source","snippet":"Đồ thị có dạng parabol."}]}}""");
        var chapter = DeepTutorContractNormalizer.NormalizeChapter(chapterDocument.RootElement);

        var aligned = DeepTutorContractNormalizer.NormalizePage(alignedDocument.RootElement, chapter, "pg-1", "bk-1", "tpai-source");
        var mismatched = DeepTutorContractNormalizer.NormalizePage(mismatchedDocument.RootElement, chapter, "pg-1", "bk-1", "tpai-source");

        Assert.DoesNotContain(aligned.Issues, issue => issue.Code == "OBJECTIVE_ALIGNMENT_UNRESOLVED");
        Assert.Contains(mismatched.Issues, issue => issue.Code == "OBJECTIVE_ALIGNMENT_UNRESOLVED");
    }

    [Fact]
    public void Captured_incident_fixture_records_empty_objectives_and_valid_anchor_without_payload_text()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "deeptutor-objectives-incident-20261223.json")));
        var root = fixture.RootElement;

        Assert.Equal("ae7d0067-7eca-4c44-a5cc-d15ed37ba439", root.GetProperty("job").GetProperty("id").GetString());
        Assert.Equal("empty", root.GetProperty("spine").GetProperty("learningObjectivesState").GetString());
        Assert.Equal("3ef825f2876bf250724fc7971060977c3ca7be2cecd3a90ed6ac2f38ddff9850", root.GetProperty("spine").GetProperty("rawSha256").GetString());
        Assert.Equal(4, root.GetProperty("spine").GetProperty("substantiveChapterCount").GetInt32());
        Assert.Equal("empty", root.GetProperty("failedPage").GetProperty("learningObjectivesState").GetString());
        Assert.Equal("1a3dbbab30268eeb0d324e0fee1923896397fc4c9e03d332c927456dfb437bb9", root.GetProperty("failedPage").GetProperty("rawSha256").GetString());
        Assert.True(root.GetProperty("failedPage").GetProperty("validSourceAnchorForSelectedKnowledgeBase").GetBoolean());
        Assert.DoesNotContain("Đồ thị", fixture.RootElement.GetProperty("redaction").GetString(), StringComparison.OrdinalIgnoreCase);
    }
}
