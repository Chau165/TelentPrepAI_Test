using System.Reflection;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintTaxonomyResolverTests
{
    [Fact]
    public void Native_deeptutor_objectives_do_not_become_domain_topic_or_skill()
    {
        const string objective = "Tính giá trị của hàm số y = ax² + bx + c";
        using var page = JsonDocument.Parse("""
        {
          "id":"page-1",
          "title":"Tính giá trị hàm số",
          "learning_objectives":["Tính giá trị của hàm số y = ax² + bx + c"],
          "blocks":[{"source_anchors":[{"kind":"kb","kb_name":"kb-1","snippet":"Tính giá trị hàm số bậc hai"}]}]
        }
        """);
        using var chapter = JsonDocument.Parse("""
        {
          "id":"chapter-1",
          "title":"Chương 2 - Hàm số bậc hai",
          "learning_objectives":["Tính giá trị của hàm số y = ax² + bx + c"]
        }
        """);
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Toán", "kb-1"])!;

        Assert.Equal("", proposal.Domain);
        Assert.Equal("", proposal.Topic);
        Assert.Empty(proposal.Skills);
        Assert.Equal([objective], proposal.Objectives);
    }
}
