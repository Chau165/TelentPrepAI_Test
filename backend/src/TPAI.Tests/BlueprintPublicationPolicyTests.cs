using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintPublicationPolicyTests
{
    private static readonly Guid Manager = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122");
    private static readonly DateTime ReviewedAt = new(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc);

    private static BlueprintRuleSourceEvidence RuleSource() => new(
        "OFFICIAL_DOCUMENT", "SCHOOL", 2027, "Trường A", "01", "Quyết định 123/QĐ-SGDĐT",
        "https://example.gov.vn/quyet-dinh-123", "VERIFIED", Manager, ReviewedAt, "Đã đối chiếu văn bản của Sở.");

    private static BlueprintLesson Lesson() => new(
        Guid.NewGuid(), "Đại số", "Phương trình", "Giải phương trình", "Giải phương trình bậc nhất", [],
        "Chương 1", "Bài 1", new string('a', 200), false, Guid.NewGuid(), "toan.pdf", new string('a', 64),
        "book-1", "page-1", "trang 12 • trang 13");

    [Fact]
    public void Legacy_citations_start_unverified_until_a_manager_reviews_them()
    {
        var citations = BlueprintBook.CitationsForReview(Lesson());

        Assert.Equal(["trang 12", "trang 13"], citations.Select(x => x.Text));
        Assert.All(citations, citation => Assert.Equal("UNVERIFIED", citation.Status));
        Assert.All(citations, citation => Assert.Null(citation.ReviewedBy));
    }

    [Fact]
    public void Editing_lesson_content_clears_previous_citation_decisions()
    {
        var reviewed = Lesson() with
        {
            CitationReviews =
            [new BlueprintCitationEvidence("trang 12", "VERIFIED", "https://example.edu.vn/book", Manager, ReviewedAt, "Đã đối chiếu.")]
        };

        var edited = BlueprintBook.Merge([reviewed], [reviewed with { Body = new string('b', 200) }]);

        Assert.Equal("UNVERIFIED", Assert.Single(edited[0].CitationReviews!).Status);
        Assert.Null(edited[0].CitationReviews![0].ReviewedBy);
        Assert.Null(edited[0].CitationReviews[0].Evidence);
    }

    [Fact]
    public void Rule_source_must_match_scope_school_province_and_year_and_have_evidence()
    {
        var source = RuleSource();
        BlueprintPublicationPolicy.ValidateRuleSource(source, "Trường A", "01", 2027);

        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { SourceType = "WIKIDATA" }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { ScopeType = "NATIONAL" }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { TargetSchoolName = "Trường B" }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { ProvinceCode = "79" }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { AcademicYear = 2026 }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { Evidence = " " }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.ValidateRuleSource(source with { ReviewedBy = null }, "Trường A", "01", 2027));
    }

    [Fact]
    public void Unresolved_rule_source_requires_a_manager_decision_and_documented_reason()
    {
        var unresolved = RuleSource() with
        {
            SourceType = "UNSPECIFIED",
            Evidence = null,
            Decision = "ACCEPTED_UNRESOLVED",
            Note = "Đã ghi nhận đây là nguồn chưa được xác minh độc lập."
        };
        BlueprintPublicationPolicy.ValidateRuleSource(unresolved, "Trường A", "01", 2027);

        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateRuleSource(
            unresolved with { Note = " " }, "Trường A", "01", 2027));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateRuleSource(
            unresolved with { ReviewedAt = null }, "Trường A", "01", 2027));
    }

    [Fact]
    public void Citation_requires_an_explicit_audited_decision_and_verified_evidence()
    {
        var citation = new BlueprintCitationEvidence(
            "Tài liệu gốc, trang 12", "VERIFIED", "https://example.edu.vn/book#page=12", Manager, ReviewedAt,
            "Đã đối chiếu nội dung với trang 12.");
        BlueprintPublicationPolicy.ValidateCitation(citation);

        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(
            citation with { Status = "UNVERIFIED" }));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(
            citation with { Evidence = null }));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(
            citation with { ReviewedBy = null }));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(
            citation with { Note = " " }));

        BlueprintPublicationPolicy.ValidateCitation(citation with
        {
            Status = "ACCEPTED_UNRESOLVED",
            Evidence = null,
            Note = "Không truy xuất được bản in, người duyệt chấp nhận có ghi nhận."
        });
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitation(
            citation with { Status = "ACCEPTED_UNRESOLVED", Evidence = null, Note = null }));
    }

    [Fact]
    public void Publication_rejects_partial_subject_approval_and_any_unreviewed_citation()
    {
        BlueprintCitationEvidence[] citations =
        [
            new("Trang 12", "VERIFIED", "https://example.edu.vn/book#page=12", Manager, ReviewedAt, "Đã đối chiếu."),
            new("Trang 20", "ACCEPTED_UNRESOLVED", null, Manager, ReviewedAt, "Đã ghi nhận thiếu bản in.")
        ];

        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidatePublication(
            RuleSource(), "Trường A", "01", 2027, citations, flowCount: 3, approvedFlowCount: 2));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidatePublication(
            RuleSource(), "Trường A", "01", 2027,
            [.. citations, new BlueprintCitationEvidence("Trang chưa rà", "UNVERIFIED", null, null, null, null)],
            flowCount: 3, approvedFlowCount: 3));

        BlueprintPublicationPolicy.ValidatePublication(
            RuleSource(), "Trường A", "01", 2027, citations, flowCount: 3, approvedFlowCount: 3);
    }
}
