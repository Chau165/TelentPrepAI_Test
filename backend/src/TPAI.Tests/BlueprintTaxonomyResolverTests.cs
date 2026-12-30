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
        using var spine = JsonDocument.Parse("{}");
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Toán", "kb-1", spine.RootElement])!;

        Assert.Equal("", proposal.Domain);
        Assert.Equal("", proposal.Topic);
        Assert.Empty(proposal.Skills);
        Assert.Equal([objective], proposal.Objectives);
    }

    [Fact]
    public void Skills_are_derived_from_spine_covers_without_inventing_domain_or_topic()
    {
        using var page = JsonDocument.Parse("""
        {
          "id":"pg_3f35a435b0",
          "book_id":"bk_1",
          "chapter_id":"ch_2aeff61373",
          "title":"Hàm số y = ax² và bảng giá trị",
          "learning_objectives":["Nhận dạng hàm số y = ax² và tính giá trị hàm số tại các giá trị x đã cho."],
          "blocks":[{"id":"b1","type":"text","status":"ready","source_anchors":[{"kind":"kb","kb_name":"kb-1","snippet":"Hàm số bậc hai"}]}]
        }
        """);
        using var chapter = JsonDocument.Parse("""
        {
          "id":"ch_2aeff61373",
          "title":"Hàm số y = ax² và bảng giá trị",
          "learning_objectives":["Nhận dạng hàm số y = ax² và tính giá trị hàm số tại các giá trị x đã cho."],
          "covers":["ham_so_bac_hai"]
        }
        """);
        using var spine = JsonDocument.Parse("""
        {
          "dependency_evidence": {
            "nodes": [
              {"id":"ham_so_bac_hai","label":"Hàm số y = ax²","chapter_id":"ch_2aeff61373","description":"Nhận biết hàm số dạng y = ax² và thay giá trị x vào công thức để tính y."},
              {"id":"kham_pha_khac","label":"Khái niệm khác","chapter_id":"ch_other","description":"Không thuộc chương này."}
            ]
          }
        }
        """);
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Toán", "kb-1", spine.RootElement])!;

        var skill = Assert.Single(proposal.Skills);
        Assert.Equal("Hàm số y = ax²", skill.Name);
        Assert.Equal("Nhận biết hàm số dạng y = ax² và thay giá trị x vào công thức để tính y.", Assert.Single(skill.Objectives));
        // Domain/Topic are not present upstream and must not be invented.
        Assert.Equal("", proposal.Domain);
        Assert.Equal("", proposal.Topic);
        Assert.Equal("UNRESOLVED", proposal.ResolutionStatus);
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

    [Fact]
    public void Explicit_producer_taxonomy_on_chapter_is_read_and_keeps_legacy_spine_skill_fallback()
    {
        using var page = JsonDocument.Parse("""
        {"id":"p1","book_id":"b1","chapter_id":"c1","title":"Mạch điện","learning_objectives":["Phân tích sơ đồ mạch điện"],"blocks":[]}
        """);
        using var chapter = JsonDocument.Parse("""
        {"id":"c1","title":"Mạch điện","learning_objectives":["Phân tích sơ đồ mạch điện"],"taxonomy":{"domain":"Vật lý","topic":"Mạch điện","skills":[{"name":"Đọc sơ đồ mạch","objectives":["Nhận biết ký hiệu linh kiện"]}]}}
        """);
        using var spine = JsonDocument.Parse("{}");
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Khoa học tự nhiên", "kb-physics", spine.RootElement])!;

        Assert.Equal("Vật lý", proposal.Domain);
        Assert.Equal("Mạch điện", proposal.Topic);
        Assert.Equal("Đọc sơ đồ mạch", Assert.Single(proposal.Skills).Name);
        Assert.Equal("Phân tích sơ đồ mạch điện", Assert.Single(proposal.Objectives));
        Assert.Equal("PROPOSED", proposal.ResolutionStatus);
    }

    [Fact]
    public void Explicit_taxonomy_from_updated_page_contract_is_valid_but_legacy_taxonomy_is_not_fabricated()
    {
        using var chapter = JsonDocument.Parse("""
        {"id":"c1","title":"Mạch điện","learning_objectives":["Phân tích sơ đồ mạch điện"]}
        """);
        using var page = JsonDocument.Parse("""
        {"id":"p1","book_id":"b1","chapter_id":"c1","title":"Mạch điện","learning_objectives":["Phân tích sơ đồ mạch điện"],"taxonomy":{"domain":"Vật lý","topic":"Mạch điện","skills":[{"name":"Đọc sơ đồ mạch","objectives":["Nhận biết ký hiệu linh kiện"]}]},"blocks":[]}
        """);
        using var legacy = JsonDocument.Parse("""
        {"id":"p1","book_id":"b1","chapter_id":"c1","title":"Mạch điện","learning_objectives":["Phân tích sơ đồ mạch điện"],"blocks":[]}
        """);
        using var spine = JsonDocument.Parse("""
        {"chapters":[{"id":"c1","title":"Mạch điện","page_ids":["p1"],"learning_objectives":["Phân tích sơ đồ mạch điện"]}]}
        """);

        var normalizedSpine = DeepTutorContractNormalizer.NormalizeSpine(spine.RootElement, "b1");
        var taxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;
        var valid = (BlueprintTaxonomyProposal)taxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Khoa học tự nhiên", "kb", spine.RootElement])!;
        var old = (BlueprintTaxonomyProposal)taxonomy.Invoke(null,
            [legacy.RootElement, chapter.RootElement, "Khoa học tự nhiên", "kb", spine.RootElement])!;

        DeepTutorContractNormalizer.ValidateProposedSpine(normalizedSpine);
        DeepTutorContractNormalizer.ValidateSpineForConfirmation(normalizedSpine);
        Assert.Equal("Vật lý", valid.Domain);
        Assert.Equal("PROPOSED", valid.ResolutionStatus);
        Assert.Equal("UNRESOLVED", old.ResolutionStatus);
        Assert.Equal("", old.Domain);
        Assert.Equal("", old.Topic);
    }

    [Fact]
    public void Explicit_taxonomy_deduplicates_spine_skill_fallback_and_invalid_taxonomy_stays_unresolved()
    {
        using var page = JsonDocument.Parse("""
        {"id":"p1","book_id":"b1","chapter_id":"c1","title":"Hàm số","learning_objectives":["Tính giá trị hàm số"],"taxonomy":{"domain":"Đại số","topic":"Hàm số bậc hai","skills":[{"name":"Tính giá trị","objectives":["Thay số vào biểu thức"]}]},"blocks":[]}
        """);
        using var chapter = JsonDocument.Parse("""
        {"id":"c1","title":"Hàm số","learning_objectives":["Tính giá trị hàm số"],"covers":["value"],"taxonomy":{"domain":"Đại số","topic":"Hàm số bậc hai","skills":[{"name":"Tính giá trị","objectives":["Thay số vào biểu thức"]}]}}
        """);
        using var spine = JsonDocument.Parse("""
        {"dependency_evidence":{"nodes":[{"id":"value","label":"Tính giá trị","description":"Thay số vào biểu thức."}]}}
        """);
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Toán", "kb-math", spine.RootElement])!;

        Assert.Equal("Tính giá trị", Assert.Single(proposal.Skills).Name);
        Assert.Equal("Đại số", proposal.Domain);

        using var invalid = JsonDocument.Parse("""
        {"id":"p2","book_id":"b1","chapter_id":"c1","title":"Hàm số","learning_objectives":["Tính giá trị hàm số"],"taxonomy":{"domain":"","topic":"","skills":[]},"blocks":[]}
        """);
        using var emptySpine = JsonDocument.Parse("{}");
        var unresolved = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [invalid.RootElement, chapter.RootElement, "Toán", "kb-math", emptySpine.RootElement])!;
        Assert.Equal("UNRESOLVED", unresolved.ResolutionStatus);
        Assert.Equal("", unresolved.Domain);
        Assert.Equal("", unresolved.Topic);
    }

    [Fact]
    public void Skills_with_same_name_merge_objectives_and_preserve_both_provenance_sources()
    {
        using var page = JsonDocument.Parse("""
        {"id":"p1","book_id":"b1","chapter_id":"c1","title":"Hàm số","learning_objectives":["Tính giá trị hàm số"],"taxonomy":{"domain":"Đại số","topic":"Hàm số bậc hai","skills":[{"name":"Tính giá trị","objectives":["Thay số vào biểu thức"]}]},"blocks":[]}
        """);
        using var chapter = JsonDocument.Parse("""
        {"id":"c1","title":"Hàm số","learning_objectives":["Tính giá trị hàm số"],"covers":["value"]}
        """);
        using var spine = JsonDocument.Parse("""
        {"dependency_evidence":{"nodes":[{"id":"value","label":"Tính giá trị","description":"Thay số vào biểu thức.","chapter_id":"c1"}]}}
        """);
        var pageTaxonomy = typeof(BlueprintBook).GetMethod("PageTaxonomy", BindingFlags.NonPublic | BindingFlags.Static)!;

        var proposal = (BlueprintTaxonomyProposal)pageTaxonomy.Invoke(null,
            [page.RootElement, chapter.RootElement, "Toán", "kb-math", spine.RootElement])!;
        var skill = Assert.Single(proposal.Skills);

        Assert.Equal("EXPLICIT+SPINE_COVERS", skill.Provenance);
        Assert.Equal(2, skill.Objectives.Length);
    }
}
