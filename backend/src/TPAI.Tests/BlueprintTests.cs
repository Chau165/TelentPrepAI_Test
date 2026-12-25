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
        var sourceId = Guid.NewGuid();
        var lesson = Lesson("A") with
        {
            SourceId = sourceId,
            SchemaVersion = 1,
            TaxonomyStatus = "APPROVED",
            TaxonomyReviewedBy = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122"),
            TaxonomyReviewedAt = DateTime.UtcNow,
            TaxonomyReviewNote = "Đã xác nhận Domain, Topic và Skill.",
            Page = "page-1",
            Kb = "kb",
            Blocks = [new LessonBlock("block-1", "text", "ready", "", default, [anchor], text, null)],
            ClaimEvidence = [new BlueprintClaimEvidence("block-1", text, "NOT_RUN", "SUPPORTED", sourceId,
                "Sách Toán 9", "Trang 42", text, Guid.NewGuid(), DateTime.UtcNow, "Đã kiểm tra." )],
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

    [Fact]
    public void Coverage_review_accepts_source_wide_block_evidence_and_content_edits_reopen_all_rows()
    {
        var reviewer = Guid.NewGuid();
        var sourceId = Guid.NewGuid();
        var excerpt = string.Join(" ", Enumerable.Repeat(
            "Bài học trình bày cách tìm tọa độ đỉnh của đồ thị hàm số bậc hai bằng cách hoàn thành bình phương và đối chiếu các hệ số.", 2));
        BlueprintLesson MakeLesson(string title, string page, string blockId) => Lesson(title) with
        {
            SourceId = sourceId,
            Page = page,
            SchemaVersion = 1,
            TaxonomyStatus = "APPROVED",
            TaxonomyReviewedBy = reviewer,
            TaxonomyReviewedAt = DateTime.UtcNow,
            TaxonomyReviewNote = "Đã xác nhận taxonomy.",
            Blocks = [new LessonBlock(blockId, "text", "ready", "", default, [], excerpt, null)],
            Matches = [new SourceMatch(blockId, 1, excerpt)],
            ClaimEvidence = [new BlueprintClaimEvidence(blockId, excerpt, "NOT_RUN", "SUPPORTED", sourceId,
                "Sách Toán 9", "Trang 42", excerpt, reviewer, DateTime.UtcNow, "Đã kiểm tra.")],
            Coverage = [new CoverageItem(42, "Tọa độ đỉnh", excerpt, "NEEDS_REVIEW", [])]
        };
        var first = MakeLesson("A", "page-a", "block-a");
        var second = MakeLesson("B", "page-b", "block-b");
        var reviewed = first with
        {
            ReviewNote = "Đã đối chiếu cả hai bài với yêu cầu nguồn.",
            Coverage = [first.Coverage[0] with
            {
                SourceAlignment = "SUPPORTED",
                InstructionalCoverage = "COVERED",
                AcademicCorrectness = "CORRECT",
                Blocks = ["page-a/block-a", "page-b/block-b"]
            }]
        };

        var merged = BlueprintBook.Merge([first, second], [reviewed, second], reviewer);

        Assert.All(merged, lesson => Assert.Equal("COVERED", Assert.Single(lesson.Coverage).State));
        Assert.Equal(["page-a/block-a", "page-b/block-b"], Assert.Single(merged[0].Coverage).Blocks);

        var editedSecond = merged[1] with
        {
            Blocks = [merged[1].Blocks[0] with { EditedText = excerpt + " Phần giải thích được mở rộng." }]
        };
        var revised = BlueprintBook.Merge(merged, [merged[0], editedSecond], reviewer);

        Assert.All(revised, lesson =>
        {
            var assessment = Assert.Single(lesson.Coverage);
            Assert.Equal("NEEDS_REVIEW", assessment.State);
            Assert.Equal("UNASSESSED", assessment.SourceAlignment);
            Assert.Equal("UNASSESSED", assessment.InstructionalCoverage);
            Assert.Equal("UNASSESSED", assessment.AcademicCorrectness);
            Assert.Null(assessment.ReviewedBy);
        });
    }

    [Fact]
    public void Learning_objectives_are_a_separate_revisioned_contract_with_many_to_many_skill_links()
    {
        var common = "Giải thích được ý nghĩa của đồ thị.";
        var row = Lesson("A") with
        {
            Objective = common,
            SkillProposals =
            [
                new("Phân tích đỉnh", [common, "Xác định tọa độ đỉnh."]),
                new("Phân tích chiều mở", [common, "Xác định chiều bề lõm."])
            ],
            SourceAnchors = [JsonSerializer.SerializeToElement(new { sourceId = "source-1", snippet = "Đồ thị hàm số." })]
        };
        var skillIds = new[] { Guid.NewGuid(), Guid.NewGuid() };

        var objectives = BlueprintBook.LearningObjectivesForLesson(row, skillIds, revision: 3);
        var commonObjective = Assert.Single(objectives, objective => objective.Text == common);
        var repeated = BlueprintBook.LearningObjectivesForLesson(row, skillIds, revision: 3);

        Assert.Equal(skillIds, commonObjective.SkillIds);
        Assert.Null(commonObjective.AssessmentCriteria);
        Assert.Equal(row.Id, commonObjective.LessonId);
        Assert.Equal(3, commonObjective.Revision);
        Assert.NotEmpty(commonObjective.SourceEvidence);
        Assert.Equal(objectives.Select(objective => objective.Id), repeated.Select(objective => objective.Id));
    }
}
