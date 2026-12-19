using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class LessonQualityTests
{
    [Theory]
    [InlineData("figure", "{\"type\":\"line\",\"data\":{\"datasets\":[]}}")]
    [InlineData("interactive", "<script>alert(1)</script>")]
    public void NoArtifactProse(string type, string content)
    {
        var page = JsonSerializer.SerializeToElement(new { blocks = new[] { new {
            id = "b", type, status = "ready", payload = new { render_type = "chartjs", code = new { content } }
        } } });
        var lesson = BookContentExtractor.ExtractLessons(page).Single();
        Assert.DoesNotContain(content, lesson.BodyText);
        Assert.Contains("render_type", JsonSerializer.Serialize(lesson));
        Assert.False(BookContentExtractor.IsSubstantive([lesson]));
    }

    [Theory]
    [InlineData("5x+3y=51; 2x+4y=30. x=9,y=3", "SYSTEM")]
    [InlineData("3x + 2y = 55; 2x + 3y = 45. x = 15, y = 5", null)]
    [InlineData("x² - 5x + 6 = 0 có hai nghiệm 2,3", null)]
    [InlineData("x² - 5x + 6 = 0 có hai nghiệm 1,3", "ROOTS")]
    [InlineData("x² - 5x + 6 = 0 vô nghiệm", "ROOT_COUNT")]
    [InlineData("Δ = b² + 4ac", "DELTA")]
    [InlineData("y = 0.5x². M(2,2) thuộc, N(2,3) không thuộc", null)]
    [InlineData("y=0,5x². N(2;3) thuộc đồ thị", "POINT")]
    [InlineData("y=0.5x². x = [-2,-1,0,1,2], y = [2,0.5,0,0.5,2]", null)]
    [InlineData("y=0.5x². x = [-2,-1,0,1,2], y = [2,0.5,0,0.5,4]", "TABLE")]
    [InlineData("3 × 15 + 2 × 5 = 54", "ARITHMETIC")]
    [InlineData(@"Ta có $\frac{2}{3$", "LATEX")]
    [InlineData("This is the solution of the equation.", "LANGUAGE")]
    [InlineData("Theo PDF trang 99", "PAGE_UNVERIFIED")]
    public void GradeNine(string prose, string? code)
    {
        var report = LessonQuality.Check(prose, [], true);
        if (code == null) Assert.DoesNotContain(report.Issues, i => i.Severity == "BLOCKER");
        else Assert.Contains(report.Issues, i => i.Code == code);
        if (code == "SYSTEM") Assert.Equal("BLOCKED", report.State);
    }

    [Fact]
    public void Audit()
    {
        var page = JsonSerializer.SerializeToElement(new { blocks = new object[] {
            new { id = "a", type = "text", payload = new { body = "Đây là phát biểu khác với nguồn." },
                source_anchors = new[] { new { kind = "kb", kb_name = "wrong", snippet = "Nội dung trích từ sách", @ref = "doc" } } },
            new { id = "b", type = "unknown", payload = new { html = "<script/>" } }
        } });
        var blocks = BookContentExtractor.ExtractLessons(page).Single().Blocks;
        var report = LessonQuality.Check("", blocks, true, "kb", ["Chỉ ghi metadata khi tài liệu cung cấp đủ căn cứ"]);
        Assert.Contains(report.Issues, i => i.Code == "SKILL");
        Assert.Contains(report.Issues, i => i.Code == "KB" && i.BlockId == "a");
        Assert.Contains(report.Issues, i => i.Code == "UNKNOWN" && i.BlockId == "b");
        Assert.Contains(report.Issues, i => i.Code == "NO_EVIDENCE");
        Assert.Equal("doc", blocks[0].SourceAnchors[0].GetProperty("ref").GetString());
    }
}
