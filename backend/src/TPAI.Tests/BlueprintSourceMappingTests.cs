using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintSourceMappingTests
{
    [Fact]
    public void Rule_source_review_fields_map_to_additive_sql_server_columns()
    {
        using var db = new ExamReadinessDbContext(
            new DbContextOptionsBuilder<ExamReadinessDbContext>()
                .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True")
                .Options);
        var entity = db.Model.FindEntityType(typeof(AdmissionRuleSet))!;

        Assert.Equal("blueprint_source_type", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceType))!.GetColumnName());
        Assert.Equal("blueprint_source_evidence", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceEvidence))!.GetColumnName());
        Assert.Equal("blueprint_source_decision", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceDecision))!.GetColumnName());
        Assert.Equal("blueprint_source_reviewed_by", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceReviewedBy))!.GetColumnName());
        Assert.Equal("blueprint_source_reviewed_at", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceReviewedAt))!.GetColumnName());
        Assert.Equal("blueprint_source_review_note", entity.FindProperty(nameof(AdmissionRuleSet.BlueprintSourceReviewNote))!.GetColumnName());
    }
}
