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
}
