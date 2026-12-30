using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class AdmissionArchitectureV3Tests
{
    [Fact]
    public void Exam_component_is_intrinsic_and_track_specific_values_live_on_the_association()
    {
        using var db = new ExamReadinessDbContext(
            new DbContextOptionsBuilder<ExamReadinessDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True")
                .Options);

        var component = db.Model.FindEntityType(typeof(ExamComponent))!;
        var association = db.Model.FindEntityType(typeof(ExamTrackComponent))!;

        Assert.Equal("exam_components", component.GetTableName());
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.AuthorityScope)));
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.ExamType)));
        Assert.NotNull(component.FindProperty(nameof(ExamComponent.ExamVersion)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.ExamTrackId)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.Weight)));
        Assert.Null(component.FindProperty(nameof(ExamComponent.DisplayOrder)));

        Assert.Equal("exam_track_components", association.GetTableName());
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.ExamTrackId)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.ExamComponentId)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.Weight)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.DisplayOrder)));
        Assert.NotNull(association.FindProperty(nameof(ExamTrackComponent.IsRequired)));
    }

    [Fact]
    public void Same_subject_components_are_distinct_and_track_coefficients_are_independent()
    {
        var subjectId = Guid.NewGuid();
        var common = new ExamComponent
        {
            Id = Guid.NewGuid(),
            SubjectId = subjectId,
            Code = "MATH-COMMON",
            Name = "Toán chung",
            AuthorityScope = "PROVINCE",
            AuthorityName = "SỞ GDĐT",
            ExamType = "COMMON",
            ExamVersion = "2026",
            MaxScore = 10
        };
        var specialized = new ExamComponent
        {
            Id = Guid.NewGuid(),
            SubjectId = subjectId,
            Code = "MATH-SPECIALIZED",
            Name = "Toán chuyên",
            AuthorityScope = "PROVINCE",
            AuthorityName = "SỞ GDĐT",
            ExamType = "SPECIALIZED",
            ExamVersion = "2026",
            MaxScore = 10
        };
        var regular = new ExamTrackComponent
        {
            ExamTrackId = Guid.NewGuid(),
            ExamComponentId = common.Id,
            Weight = 1,
            DisplayOrder = 1,
            IsRequired = true,
            IsActive = true
        };
        var specializedTrack = new ExamTrackComponent
        {
            ExamTrackId = Guid.NewGuid(),
            ExamComponentId = common.Id,
            Weight = 2,
            DisplayOrder = 1,
            IsRequired = true,
            IsActive = true
        };

        Assert.Equal(subjectId, specialized.SubjectId);
        Assert.NotEqual(common.Id, specialized.Id);
        Assert.NotEqual(common.Code, specialized.Code);
        Assert.Equal(1, regular.Weight);
        Assert.Equal(2, specializedTrack.Weight);
    }

    [Fact]
    public void Historical_paper_and_curriculum_are_component_scoped()
    {
        using var db = new ExamReadinessDbContext(
            new DbContextOptionsBuilder<ExamReadinessDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True")
                .Options);

        var curriculumLink = db.Model.FindEntityType(typeof(ExamComponentCurriculum))!;
        var paper = db.Model.FindEntityType(typeof(PastExamPaper))!;

        Assert.Equal("exam_component_curricula", curriculumLink.GetTableName());
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.ExamComponentId)));
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.CurriculumVersionId)));
        Assert.NotNull(curriculumLink.FindProperty(nameof(ExamComponentCurriculum.IsPrimary)));

        Assert.Equal("past_exam_papers", paper.GetTableName());
        Assert.NotNull(paper.FindProperty(nameof(PastExamPaper.ComponentId)));
        Assert.NotNull(paper.FindProperty(nameof(PastExamPaper.ExamYear)));
        Assert.Null(paper.FindProperty(nameof(PastExamPaper.OfferingId)));
    }
}
