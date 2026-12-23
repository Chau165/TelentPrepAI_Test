using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class SourceCoverageTests
{
    public sealed record CoverageFixture(string Subject, string Requirement, string LessonText, string ExpectedState);

    public static IEnumerable<object[]> EducationalDocumentFixtures =>
        JsonSerializer.Deserialize<CoverageFixture[]>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "source-coverage-cases.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!
        .Select(fixture => new object[] { fixture });

    [Theory]
    [MemberData(nameof(EducationalDocumentFixtures))]
    public void Educational_document_coverage_fixture_matches_expected_state(CoverageFixture fixture)
    {
        var target = new CoverageItem(1, fixture.Subject, fixture.Requirement, "MISSING", []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), fixture.Subject, "Chủ đề", "Kỹ năng", fixture.Requirement, [],
            "Chương", "Bài", fixture.LessonText, false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks = [new LessonBlock("fixture-block", "text", "ready", "", default, [], fixture.LessonText, null)]
        };

        var coverage = SourceCoverage.Evaluate([target], [lesson]).Single();

        Assert.Equal(fixture.ExpectedState, coverage.State);
    }

    [Fact]
    public void Copying_the_source_answer_does_not_cover_a_lesson_with_a_conflicting_solution()
    {
        const string sourceExcerpt = "Giải phương trình x² - 5x + 6 = 0. Nghiệm là x = 2 và x = 3.";
        var target = new CoverageItem(1, "Phương trình bậc hai", sourceExcerpt, "MISSING", []);
        var lessonText = sourceExcerpt + " Lời giải: x = 2 và x = 4.";
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Phương trình", "Giải phương trình bậc hai", "Tìm nghiệm", [],
            "Chương 1", "Bài 1", lessonText, false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [], lessonText, null)]
        };

        var coverage = SourceCoverage.Evaluate([target], [lesson]).Single();

        Assert.Equal("NEEDS_REVIEW", coverage.State);
    }

    [Fact]
    public void Explicitly_negated_exact_requirement_is_not_reported_as_covered()
    {
        var sourceRequirement = new CoverageItem(
            1,
            "Điều kiện cần và đủ",
            "Học sinh phân biệt điều kiện cần và điều kiện đủ",
            "MISSING",
            []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Logic", "Mệnh đề", "Phân biệt điều kiện", "Nêu sự khác nhau", [],
            "Chương 1", "Điều kiện cần và đủ", "Lưu ý: không cần học sinh phân biệt điều kiện cần và điều kiện đủ trong bài học này.",
            false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks =
            [
                new LessonBlock(
                    "block-1", "text", "ready", "", default, [],
                    "Lưu ý: không cần học sinh phân biệt điều kiện cần và điều kiện đủ trong bài học này.", null)
            ]
        };

        var coverage = SourceCoverage.Evaluate([sourceRequirement], [lesson]).Single();

        Assert.Equal("MISSING", coverage.State);
        Assert.Empty(coverage.Blocks);
    }

    [Fact]
    public void Exact_requirement_followed_by_explicit_negation_is_not_reported_as_covered()
    {
        var sourceRequirement = new CoverageItem(
            1,
            "Điều kiện cần và đủ",
            "Học sinh phân biệt điều kiện cần và điều kiện đủ",
            "MISSING",
            []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Logic", "Mệnh đề", "Phân biệt điều kiện", "Nêu sự khác nhau", [],
            "Chương 1", "Điều kiện cần và đủ", "Yêu cầu “Học sinh phân biệt điều kiện cần và điều kiện đủ” không áp dụng trong bài này.",
            false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks =
            [
                new LessonBlock(
                    "block-1", "text", "ready", "", default, [],
                    "Yêu cầu “Học sinh phân biệt điều kiện cần và điều kiện đủ” không áp dụng trong bài này.", null)
            ]
        };

        var coverage = SourceCoverage.Evaluate([sourceRequirement], [lesson]).Single();

        Assert.Equal("MISSING", coverage.State);
        Assert.Empty(coverage.Blocks);
    }

    [Fact]
    public void English_explicit_negation_is_not_reported_as_covered()
    {
        var sourceRequirement = new CoverageItem(1, "Learning objective", "Students identify the author's claim.", "MISSING", []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Language", "Reading", "Identify a claim", "Identify the claim", [],
            "Chapter 1", "Reading", "Not required: students identify the author's claim.",
            false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks =
            [new LessonBlock("block-1", "text", "ready", "", default, [], "Not required: students identify the author's claim.", null)]
        };

        var coverage = SourceCoverage.Evaluate([sourceRequirement], [lesson]).Single();

        Assert.Equal("MISSING", coverage.State);
        Assert.Empty(coverage.Blocks);
    }

    [Fact]
    public void Non_negating_khong_chi_context_remains_covered()
    {
        var sourceRequirement = new CoverageItem(1, "Điều kiện cần và đủ", "Học sinh phân biệt điều kiện cần và điều kiện đủ", "MISSING", []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Logic", "Mệnh đề", "Phân biệt điều kiện", "Nêu sự khác nhau", [],
            "Chương 1", "Điều kiện cần và đủ", "Không chỉ học sinh phân biệt điều kiện cần và điều kiện đủ, mà còn giải thích được ví dụ.",
            false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks =
            [new LessonBlock("block-1", "text", "ready", "", default, [], "Không chỉ học sinh phân biệt điều kiện cần và điều kiện đủ, mà còn giải thích được ví dụ.", null)]
        };

        var coverage = SourceCoverage.Evaluate([sourceRequirement], [lesson]).Single();

        Assert.Equal("COVERED", coverage.State);
        Assert.Equal(["1/block-1"], coverage.Blocks);
    }

    [Fact]
    public void Explicitly_negated_requirement_is_not_reported_as_partial_coverage()
    {
        var sourceRequirement = new CoverageItem(
            1,
            "Điều kiện cần và đủ",
            "Học sinh phân biệt điều kiện cần và điều kiện đủ.",
            "MISSING",
            []);
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Logic", "Mệnh đề", "Phân biệt điều kiện", "Nêu sự khác nhau", [],
            "Chương 1", "Điều kiện cần và đủ", "Lưu ý: không cần học sinh phân biệt điều kiện cần và điều kiện đủ trong bài học này.",
            false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks =
            [
                new LessonBlock(
                    "block-1", "text", "ready", "", default, [],
                    "Lưu ý: không cần học sinh phân biệt điều kiện cần và điều kiện đủ trong bài học này.", null)
            ]
        };

        var coverage = SourceCoverage.Evaluate([sourceRequirement], [lesson]).Single();

        Assert.Equal("MISSING", coverage.State);
        Assert.Empty(coverage.Blocks);
    }
}
