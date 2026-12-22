using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class SourceCoverageTests
{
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
