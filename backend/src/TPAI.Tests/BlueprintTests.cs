using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintTests
{
    [Fact]
    public void Directory_matches_Vietnamese_and_one_typo_without_guessing_ward()
    {
        Assert.True(SchoolDirectory.Matches("Trường Trung học phổ thông Nguyễn Huệ", "thpt nguyen hue"));
        Assert.True(SchoolDirectory.Matches("Đặng Thái Mai", "dang thaii"));
        Assert.False(SchoolDirectory.Matches("Nguyễn Huệ", "dang thai"));
        Assert.Equal(34, SchoolDirectory.Wards.DistinctBy(w => w.Province).Count());
        Assert.Equal(3321, SchoolDirectory.Wards.DistinctBy(w => w.Code).Count());
        Assert.DoesNotContain(SchoolDirectory.Wards, w => w.Code == "00004" && w.Province != "01");
        Assert.NotEmpty(SchoolDirectory.Schools);
        Assert.All(SchoolDirectory.Schools, s => Assert.Equal("UNVERIFIED", s.Status));
    }

    private static BlueprintLesson Lesson(string name) => new(Guid.NewGuid(), "Đại số", "Phương trình", name, "Giải phương trình", [],
        "Chương 1", name, new string('a', 350), false, Guid.NewGuid(), "test.pdf", "abc", "bk", "pg", "ref");

    [Fact]
    public void Two_rounds_keep_locks_and_server_provenance()
    {
        var locked = Lesson("A") with { Locked = true };
        var editable = Lesson("B");
        BlueprintLesson[] rows = [locked, editable];
        foreach (var title in new[] { "Lần một", "Lần hai" })
        {
            rows = BlueprintBook.Merge(rows, [locked with { Body = "tampered", Locked = false }, editable with { Title = title, SourceId = Guid.NewGuid(), Page = "other" }]);
            Assert.Equal(locked, rows[0]);
            Assert.Equal(title, rows[1].Title);
            Assert.Equal(editable.SourceId, rows[1].SourceId);
            Assert.Equal(editable.Page, rows[1].Page);
        }
    }

    [Fact]
    public void Invalid_lesson_or_prerequisite_graph_cannot_be_applied()
    {
        var a = Lesson("A");
        var b = Lesson("B") with { Requires = [a.Id] };
        BlueprintBook.Validate([a, b]);
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Validate([a with { Requires = [b.Id] }, b]));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Validate([b]));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Validate([a, a]));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Validate([a with { Body = "Chỉ tiêu đề" }]));
    }

    [Fact]
    public void Coverage_review_is_audited_and_only_passes_when_all_three_dimensions_pass()
    {
        var text = "Bài học trình bày cách tìm tọa độ đỉnh của đồ thị hàm số bậc hai. " +
            string.Join(" ", Enumerable.Repeat("Phương pháp được giải thích bằng ví dụ và từng bước tính toán.", 3));
        var anchor = JsonSerializer.SerializeToElement(new { kind = "kb", kb_name = "kb", snippet = text });
        var lesson = Lesson("A") with
        {
            SchemaVersion = 1,
            Page = "page-1",
            Kb = "kb",
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [anchor], text, null)],
            Matches = [new SourceMatch("block-1", 1, text)],
            Coverage = [new CoverageItem(1, "Hàm số bậc hai", text, "NEEDS_REVIEW", ["page-1/block-1"])]
        };
        var review = lesson with
        {
            ReviewNote = "Đã đối chiếu nguồn, nội dung dạy và phép tính.",
            Coverage = [lesson.Coverage[0] with
            {
                SourceAlignment = "SUPPORTED",
                InstructionalCoverage = "COVERED",
                AcademicCorrectness = "CORRECT"
            }]
        };

        var merged = BlueprintBook.Merge([lesson], [review], Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"));

        var assessment = Assert.Single(merged[0].Coverage);
        Assert.Equal("COVERED", assessment.State);
        Assert.Equal("SUPPORTED", assessment.SourceAlignment);
        Assert.Equal("COVERED", assessment.InstructionalCoverage);
        Assert.Equal("CORRECT", assessment.AcademicCorrectness);
        Assert.Equal(Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"), assessment.ReviewedBy);
        Assert.NotNull(assessment.ReviewedAt);
    }
}
