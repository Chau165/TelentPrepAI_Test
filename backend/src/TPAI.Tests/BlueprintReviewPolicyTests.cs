using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class BlueprintReviewPolicyTests
{
    private static readonly Guid ManagerId = Guid.Parse("b11b8a4a-d3ab-4e63-bb3a-67ab987c1122");
    private static readonly DateTime ReviewedAt = new(2026, 12, 18, 8, 30, 0, DateTimeKind.Utc);

    private static LessonBlock TextBlock(string id, string text) =>
        new(id, "text", "ready", "", JsonSerializer.SerializeToElement(new { body = text }), [], text, null);

    private static BlueprintLesson Lesson(
        LessonBlock[] blocks,
        BlueprintClaimEvidence[]? claims = null,
        SourceMatch[]? matches = null,
        string citation = "Trích dẫn nguồn",
        string page = "pg_3f35a435b0",
        BlueprintCitationEvidence[]? reviews = null)
    {
        var sourceId = Guid.NewGuid();
        return new BlueprintLesson(
            Guid.NewGuid(), "Đại số", "Hàm số", "Xác định chiều mở", "Xác định chiều mở của parabol", [],
            "Chương I", "Bài parabol", LessonBlock.Body(blocks), false, sourceId,
            "toan9.pdf", new string('a', 64), "book-1", page, citation)
        {
            Blocks = blocks,
            ClaimEvidence = claims ?? [],
            Matches = matches ?? [],
            CitationReviews = reviews,
            SkillProposals = [new BlueprintSkillProposal("Xác định chiều mở", ["Xác định chiều mở của parabol"])]
        };
    }

    private static BlueprintRuleSourceEvidence NoRegulation() => new(
        "UNSPECIFIED", "SCHOOL", 2027, "Trường A", "01", null, null, "", null, null, null);

    private static BlueprintClaimEvidence ClaimFor(string blockId, string text, Guid sourceId,
        string machine = "NOT_RUN", string decision = "UNREVIEWED", string origin = "SOURCE_DERIVED") =>
        new(blockId, text, machine, decision, sourceId, null, null, null, null, null, null)
        { Origin = origin };

    [Fact]
    public void FormulaAndGeneratedPageIdAreNotSourceReferences()
    {
        var text = "Hàm số bậc hai có dạng y = ax² với a ≠ 0.";
        var lesson = Lesson([TextBlock("b1", text)], page: "pg_3f35a435b0",
            citation: "y = ax² • pg_3f35a435b0");
        var categories = BlueprintBook.CitationsForReview(lesson)
            .Select(c => BlueprintReviewPolicy.ClassifyCitation(lesson, c).Category).ToArray();
        Assert.Equal([BlueprintReviewCategories.NonSource, BlueprintReviewCategories.NonSource], categories);
        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.Equal(0, summary.CitationTotal);
        Assert.Equal(2, summary.NonSourceCount);
        Assert.False(summary.RegulationApplicable);
    }

    [Fact]
    public void ExactSourceTextIsAutomaticallyCheckedWithoutHumanRecord()
    {
        var text = "Hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ.";
        var lesson = Lesson([TextBlock("b1", text)],
            matches: [new SourceMatch("b1", 42, text)]);
        // Claim text is rebuilt from the block; the verbatim snippet pointer applies.
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.Equal("SOURCE_EXACT", claim.Origin);
        Assert.True(BlueprintReviewPolicy.IsAutoCheckedClaim(claim));
        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.Equal(1, summary.ClaimAutoChecked);
        Assert.Equal(0, summary.ClaimNeedsReview);
    }

    [Fact]
    public void ParaphraseWithoutVerbatimEvidenceNeedsReviewAndIncorrectBlocks()
    {
        var text = "Nội dung paraphrase hoàn toàn khác đoạn nguồn đã lưu trong tài liệu.";
        var lesson = Lesson([TextBlock("b1", text)],
            matches: [new SourceMatch("b1", 3, "Đoạn nguồn hoàn toàn khác với nội dung paraphrase này.")]);
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.Equal(BlueprintReviewCategories.NeedsReview, BlueprintReviewPolicy.ClassifyClaim(claim).Category);

        var badLesson = Lesson([TextBlock("b1", text)],
            claims: [ClaimFor("b1", text, Guid.Empty, machine: "INCORRECT")]);
        // Rebuild with matching source id so the preset claim is preserved.
        badLesson = badLesson with
        {
            ClaimEvidence = [ClaimFor("b1", text, badLesson.SourceId, machine: "INCORRECT")]
        };
        var badClaim = BlueprintBook.ClaimsForReview(badLesson).Single();
        Assert.Equal(BlueprintReviewCategories.Blocking, BlueprintReviewPolicy.ClassifyClaim(badClaim).Category);
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintReviewPolicy.RequireReady([badLesson], NoRegulation(), "Trường A", "01", 2027, publish: false));
    }

    [Fact]
    public void HumanExceptionClaimIsResolvedButNoteAloneCannotBypassUnverifiedOrigin()
    {
        var text = "Nội dung paraphrase được quản lý đối chiếu trực tiếp với tài liệu gốc.";
        var sourceId = Guid.NewGuid();
        var lesson = Lesson([TextBlock("b1", text)]);
        lesson = lesson with
        {
            SourceId = sourceId,
            ClaimEvidence =
            [
                new BlueprintClaimEvidence("b1", text, "NOT_RUN", "SUPPORTED", sourceId,
                    "Sách Toán 9", "42", "Đoạn nguồn đối chiếu.", ManagerId, ReviewedAt, "Đã đối chiếu.")
                    { Origin = "SOURCE_DERIVED" }.WithException()
            ]
        };
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.Equal(BlueprintReviewCategories.Resolved, BlueprintReviewPolicy.ClassifyClaim(claim).Category);

        var unverified = lesson with
        {
            ClaimEvidence =
            [
                new BlueprintClaimEvidence("b1", text, "NOT_RUN", "SUPPORTED", sourceId,
                    "Sách", "1", "Đoạn.", ManagerId, ReviewedAt, "Ghi chú.")
                    { Origin = "UNVERIFIED", VerificationStatus = "HUMAN_EXCEPTION" }
            ]
        };
        var unverifiedClaim = BlueprintBook.ClaimsForReview(unverified).Single();
        Assert.NotEqual(BlueprintReviewCategories.Resolved, BlueprintReviewPolicy.ClassifyClaim(unverifiedClaim).Category);
    }

    [Fact]
    public void CitationResolvableToPersistedSnippetIsAutomaticallyChecked()
    {
        var snippet = "Đoạn nguồn đối chiếu dùng để kiểm tra trích dẫn một cách tự động.";
        var lesson = Lesson([TextBlock("b1", snippet)],
            matches: [new SourceMatch("b1", 9, snippet)], citation: snippet);
        var citation = BlueprintBook.CitationsForReview(lesson).Single();
        Assert.Equal(BlueprintReviewCategories.AutoChecked, BlueprintReviewPolicy.ClassifyCitation(lesson, citation).Category);
    }

    [Fact]
    public void SharedSourceAcrossLessonsCountsReferencesOnceButChecksRemainDistinct()
    {
        var snippet = "Đoạn nguồn chung dùng cho hai bài học khác nhau trong kiểm thử.";
        var lesson1 = Lesson([TextBlock("b1", snippet)], matches: [new SourceMatch("b1", 5, snippet)], citation: snippet);
        var lesson2 = Lesson([TextBlock("b1", snippet)], matches: [new SourceMatch("b1", 5, snippet)], citation: snippet);
        var summary = BlueprintReviewPolicy.Build([lesson1, lesson2], NoRegulation(), "Trường A", "01", 2027);
        Assert.Equal(1, summary.UniqueReferenceCount);
        Assert.Equal(2, summary.CitationTotal);
        Assert.Equal(2, summary.CitationAutoChecked);
        Assert.Equal(2, summary.ClaimAutoChecked);
        BlueprintReviewPolicy.RequireReady([lesson1, lesson2], NoRegulation(), "Trường A", "01", 2027, publish: true);
    }

    [Fact]
    public void RegulationGateAppliesOnlyWhenDeclaredOrClaimed()
    {
        var text = "Nội dung học tập thông thường về parabol và đồ thị hàm số.";
        var lesson = Lesson([TextBlock("b1", text)]);
        Assert.False(BlueprintReviewPolicy.RegulationApplicable(null, [lesson]));
        Assert.True(BlueprintReviewPolicy.RegulationApplicable("Quyết định 123", [lesson]));
        Assert.True(BlueprintReviewPolicy.RegulationApplicable(null, []));
        var regulationLesson = Lesson([TextBlock("b1", "Điểm chuẩn của kỳ thi năm nay là 20 điểm.")]);
        Assert.True(BlueprintReviewPolicy.RegulationApplicable(null, [regulationLesson]));

        var declared = new BlueprintRuleSourceEvidence(
            "UNSPECIFIED", "SCHOOL", 2027, "Trường A", "01", "Quyết định 123", null, "", null, null, null);
        var summary = BlueprintReviewPolicy.Build([lesson], declared, "Trường A", "01", 2027);
        Assert.True(summary.RegulationApplicable);
        Assert.False(summary.RegulationSatisfied);
        Assert.Contains(summary.Exceptions, e => e.Kind == "REGULATION" && e.Category == BlueprintReviewCategories.Blocking);
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintReviewPolicy.RequireReady([lesson], declared, "Trường A", "01", 2027, publish: false));
    }

    [Fact]
    public void AcceptedCitationBlocksPublishButNotApproval()
    {
        var text = "Nội dung học tập thông thường về parabol và đồ thị hàm số.";
        var lesson = Lesson([TextBlock("b1", text)],
            reviews:
            [
                new BlueprintCitationEvidence("Tài liệu nội bộ", "ACCEPTED_UNRESOLVED", null,
                    ManagerId, ReviewedAt, "Không có bản gốc để đối chiếu.")
            ],
            citation: "Tài liệu nội bộ",
            matches: [new SourceMatch("b1", 4, text)]);
        BlueprintReviewPolicy.RequireReady([lesson], NoRegulation(), "Trường A", "01", 2027, publish: false);
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintReviewPolicy.RequireReady([lesson], NoRegulation(), "Trường A", "01", 2027, publish: true));
    }
}
