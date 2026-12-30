using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class SourceCoverageTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public sealed record CoverageFixture(string Subject, string Requirement, string LessonText, string ExpectedState);

    public static IEnumerable<object[]> EducationalDocumentFixtures =>
        JsonSerializer.Deserialize<CoverageFixture[]>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "source-coverage-cases.json")),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!
        .Select(fixture => new object[] { fixture });

    [Fact]
    public void Heading_only_answer_section_is_not_sent_as_an_instructional_target()
    {
        var targets = new SourceCoverage([
            "04 / Đáp án và đối chiếu kiến thức\nĐáp án",
            "04 / Định luật Ôm\nCường độ dòng điện tỉ lệ thuận với hiệu điện thế.\nVí dụ 1: U = 6 V, R = 3 Ω."
        ]).Targets();

        Assert.DoesNotContain(targets, target => target.Label == "04 / Đáp án và đối chiếu kiến thức");
        Assert.Contains(targets, target => target.Label == "04 / Định luật Ôm" && target.Excerpt.Contains("Cường độ dòng điện", StringComparison.Ordinal));
        Assert.True(SourceCoverage.IsHeadingOnlyTarget(new CoverageItem(5, "04 / Đáp án và đối chiếu kiến thức", "04 / Đáp án và đối chiếu kiến thức", "NEEDS_REVIEW", [])));
    }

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

        using var assessment = JsonDocument.Parse(JsonSerializer.Serialize(coverage, WebJson));
        var expectedTextMatch = fixture.ExpectedState switch
        {
            "COVERED" => "EXACT",
            "PARTIAL" => "PARTIAL",
            _ => "NONE"
        };
        Assert.Equal(expectedTextMatch, assessment.RootElement.GetProperty("textMatch").GetString());
        Assert.Equal(fixture.Requirement.Length == 0 ? "NOT_VERIFIABLE" : "NEEDS_REVIEW", coverage.State);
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
        using var assessment = JsonDocument.Parse(JsonSerializer.Serialize(coverage, WebJson));
        Assert.Equal("EXACT", assessment.RootElement.GetProperty("textMatch").GetString());
        Assert.Equal("UNASSESSED", assessment.RootElement.GetProperty("sourceAlignment").GetString());
        Assert.Equal("UNASSESSED", assessment.RootElement.GetProperty("instructionalCoverage").GetString());
        Assert.Equal("UNASSESSED", assessment.RootElement.GetProperty("academicCorrectness").GetString());
    }

    [Fact]
    public void Reworded_content_is_held_for_review_instead_of_being_declared_missing()
    {
        var target = new CoverageItem(1, "Hàm số bậc hai", "Tìm tọa độ đỉnh của đồ thị y = ax² + bx + c", "MISSING", []);
        const string lessonText = "Xác định đỉnh parabol bằng cách lấy x = -b chia cho 2a, rồi thay vào hàm số để tìm tung độ.";
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Hàm số", "Tìm đỉnh", "Xác định tọa độ đỉnh", [],
            "Chương 1", "Bài 1", lessonText, false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [], lessonText, null)]
        };

        var coverage = SourceCoverage.Evaluate([target], [lesson]).Single();

        Assert.Equal("NEEDS_REVIEW", coverage.State);
        using var assessment = JsonDocument.Parse(JsonSerializer.Serialize(coverage, WebJson));
        Assert.Equal("NONE", assessment.RootElement.GetProperty("textMatch").GetString());
    }

    [Fact]
    public void Academic_correctness_must_be_verified_before_text_match_can_be_covered()
    {
        const string sourceExcerpt = "Giải phương trình x² - 5x + 6 = 0. Nghiệm là x = 2 và x = 3.";
        var target = JsonSerializer.Deserialize<CoverageItem>(JsonSerializer.Serialize(new
        {
            PdfPage = 1,
            Label = "Phương trình bậc hai",
            Excerpt = sourceExcerpt,
            State = "NEEDS_REVIEW",
            Blocks = new[] { "1/block-1" },
            SourceAlignment = "SUPPORTED",
            InstructionalCoverage = "COVERED",
            AcademicCorrectness = "INCORRECT",
            ReviewedBy = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"),
            ReviewedAt = new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc),
            ReviewNote = "Lời giải ghi sai một nghiệm."
        }), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var lessonText = sourceExcerpt + " Lời giải: x = 2 và x = 4.";
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Phương trình", "Giải phương trình bậc hai", "Tìm nghiệm", [],
            "Chương 1", "Bài 1", lessonText, false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [], lessonText, null)]
        };

        var coverage = SourceCoverage.Evaluate([target], [lesson]).Single();

        Assert.Equal("BLOCKED", coverage.State);
    }

    [Fact]
    public void Coverage_requires_audited_source_instructional_and_correctness_assessments()
    {
        const string sourceExcerpt = "Xác định đỉnh của đồ thị y = x² - 4x + 1 bằng công thức x = -b/(2a).";
        var target = JsonSerializer.Deserialize<CoverageItem>(JsonSerializer.Serialize(new
        {
            PdfPage = 1,
            Label = "Hàm số bậc hai",
            Excerpt = sourceExcerpt,
            State = "NEEDS_REVIEW",
            Blocks = new[] { "1/block-1" },
            SourceAlignment = "SUPPORTED",
            InstructionalCoverage = "COVERED",
            AcademicCorrectness = "CORRECT",
            ReviewedBy = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"),
            ReviewedAt = new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc),
            ReviewNote = "Đã đối chiếu nội dung, cách dạy và phép tính."
        }), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var lesson = new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Hàm số", "Tìm tọa độ đỉnh", "Xác định tọa độ đỉnh", [],
            "Chương 1", "Bài 1", sourceExcerpt, false, Guid.NewGuid(), "source.pdf", "hash", "book", "1", "source")
        {
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [], sourceExcerpt, null)]
        };

        var coverage = SourceCoverage.Evaluate([target], [lesson]).Single();

        Assert.Equal("COVERED", coverage.State);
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

        Assert.Equal("NEEDS_REVIEW", coverage.State);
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

        Assert.Equal("NEEDS_REVIEW", coverage.State);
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

        Assert.Equal("NEEDS_REVIEW", coverage.State);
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

        Assert.Equal("NEEDS_REVIEW", coverage.State);
        using var assessment = JsonDocument.Parse(JsonSerializer.Serialize(coverage, WebJson));
        Assert.Equal("EXACT", assessment.RootElement.GetProperty("textMatch").GetString());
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

        Assert.Equal("NEEDS_REVIEW", coverage.State);
        Assert.Empty(coverage.Blocks);
    }
}
