using System.Reflection;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.Learning.Domain;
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
          "book_id":"book-1",
          "chapter_id":"chapter-1",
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

    [Fact]
    public void Taxonomy_resolution_uses_one_existing_canonical_item_in_the_requested_scope()
    {
        var subjectId = Guid.NewGuid();
        var domainId = Guid.NewGuid();
        var domain = new KnowledgeDomain { Id = domainId, SubjectId = subjectId, Code = "ALG", Name = "Đại số" };
        var duplicate = new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = subjectId, Code = "ALG2", Name = "Đại số" };
        var topic = new KnowledgeTopic { Id = Guid.NewGuid(), DomainId = domainId, Code = "QEQ", Name = "Phương trình" };

        Assert.Same(domain, TaxonomyResolver.ResolveDomain(subjectId, " Đại số ",
            [domain, new KnowledgeDomain { Id = Guid.NewGuid(), SubjectId = Guid.NewGuid(), Code = "ALG", Name = "Đại số" }]));
        Assert.Same(topic, TaxonomyResolver.ResolveTopic(domainId, "Phương trình", [topic]));
        Assert.Throws<AcademicValidationException>(() => TaxonomyResolver.ResolveDomain(subjectId, "Toán", [domain]));
        Assert.Throws<AcademicValidationException>(() => TaxonomyResolver.ResolveDomain(subjectId, "Đại số", [domain, duplicate]));
        Assert.Throws<AcademicValidationException>(() => TaxonomyResolver.ResolveTopic(Guid.NewGuid(), "Phương trình", [topic]));
    }
}
