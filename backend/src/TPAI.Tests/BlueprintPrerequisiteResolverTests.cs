using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintPrerequisiteResolverTests
{
    [Fact]
    public void Lesson_prerequisites_do_not_create_first_skill_edges_implicitly()
    {
        var prerequisite = Lesson("Prerequisite", [new("Prerequisite A", ["Objective A"]), new("Prerequisite B", ["Objective B"])]);
        var lesson = Lesson("Lesson", [new("Skill A", ["Objective A"]), new("Skill B", ["Objective B"])]) with
        {
            Requires = [prerequisite.Id]
        };
        var skillIds = SkillIds((prerequisite, [Guid.NewGuid(), Guid.NewGuid()]), (lesson, [Guid.NewGuid(), Guid.NewGuid()]));

        var edges = BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges([prerequisite, lesson], skillIds, []);

        Assert.Empty(edges);
    }

    [Fact]
    public void Only_the_explicitly_reviewed_skill_pair_is_saved()
    {
        var prerequisite = Lesson("Prerequisite", [new("Prerequisite A", ["Objective A"]), new("Prerequisite B", ["Objective B"])]);
        var lesson = Lesson("Lesson", [new("Skill A", ["Objective A"]), new("Skill B", ["Objective B"])]) with
        {
            Requires = [prerequisite.Id],
            SkillPrerequisiteProposals =
            [
                new("Skill B", prerequisite.Id, "Prerequisite A", "Nguồn nêu năng lực B cần A.")
                {
                    Status = "APPROVED", ReviewedBy = Guid.NewGuid(), ReviewedAt = DateTime.UtcNow, Note = "Đã đối chiếu."
                }
            ]
        };
        var prerequisiteA = Guid.NewGuid();
        var prerequisiteB = Guid.NewGuid();
        var skillA = Guid.NewGuid();
        var skillB = Guid.NewGuid();
        var skillIds = SkillIds((prerequisite, [prerequisiteA, prerequisiteB]), (lesson, [skillA, skillB]));

        var edges = BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges([prerequisite, lesson], skillIds, []);

        Assert.Equal([(skillB, prerequisiteA)], edges);
    }

    [Fact]
    public void A_reviewed_skill_edge_that_creates_a_cycle_is_rejected()
    {
        var prerequisite = Lesson("Prerequisite", [new("Prerequisite skill", ["Objective"])]);
        var lesson = Lesson("Lesson", [new("Lesson skill", ["Objective"])]) with
        {
            Requires = [prerequisite.Id],
            SkillPrerequisiteProposals =
            [
                new("Lesson skill", prerequisite.Id, "Prerequisite skill", "Nguồn xác nhận tiên quyết.")
                {
                    Status = "APPROVED", ReviewedBy = Guid.NewGuid(), ReviewedAt = DateTime.UtcNow, Note = "Đã đối chiếu."
                }
            ]
        };
        var prerequisiteSkill = Guid.NewGuid();
        var lessonSkill = Guid.NewGuid();
        var skillIds = SkillIds((prerequisite, [prerequisiteSkill]), (lesson, [lessonSkill]));

        Assert.Throws<AcademicValidationException>(() => BlueprintSkillPrerequisiteResolver.ResolveApprovedEdges(
            [prerequisite, lesson], skillIds, [(prerequisiteSkill, lessonSkill)]));
    }

    [Fact]
    public void Manager_approval_stamps_the_skill_edge_in_revision_history()
    {
        var prerequisite = Lesson("Prerequisite", [new("Prerequisite skill", ["Objective"])]);
        var lesson = Lesson("Lesson", [new("Lesson skill", ["Objective"])]) with { Requires = [prerequisite.Id] };
        var proposal = new BlueprintSkillPrerequisiteProposal(
            "Lesson skill", prerequisite.Id, "Prerequisite skill", "Nguồn nêu quan hệ tiên quyết.") { Status = "APPROVED" };
        var manager = Guid.NewGuid();

        var merged = BlueprintBook.Merge([prerequisite, lesson],
            [prerequisite, lesson with { SkillPrerequisiteProposals = [proposal], ReviewNote = "Đã đối chiếu nguồn." }], manager);

        var approved = Assert.Single(merged[1].SkillPrerequisiteProposals);
        Assert.Equal("APPROVED", approved.Status);
        Assert.Equal(manager, approved.ReviewedBy);
        Assert.NotNull(approved.ReviewedAt);
        Assert.Equal("Đã đối chiếu nguồn.", approved.Note);
    }

    private static BlueprintLesson Lesson(string title, BlueprintSkillProposal[] skills) => new(
        Guid.NewGuid(), "Đại số", "Hàm số", skills[0].Name, skills[0].Objectives[0], [], "Chương 1", title,
        new string('x', 200), false, Guid.NewGuid(), "book.pdf", "hash", "book", "1", "citation")
    {
        SkillProposals = skills
    };

    private static Dictionary<Guid, Guid[]> SkillIds(params (BlueprintLesson Lesson, Guid[] Ids)[] rows) =>
        rows.ToDictionary(row => row.Lesson.Id, row => row.Ids);
}
