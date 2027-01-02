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

    [Theory]
    [InlineData("Bài tập A: Giải phương trình x + 2 = 5.", "Lời giải: x = 9.")]
    [InlineData("Bài tập E: Tính điện năng 100 W trong 3 giờ.", "Đáp án: 3 kWh.")]
    public void Verbatim_source_plus_unchecked_solution_is_not_verified_teaching_coverage(string source, string addition)
    {
        var lesson = Lesson();
        var manifest = SourceCoverageManifest.BuildFromPages([source], lesson.Hash,
            sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        var text = source + " " + addition;
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new { body = text });
        var block = new LessonBlock("b", "text", "ready", "", payload, [], text, null);
        var row = lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash, Blocks = [block] };

        Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(manifest.Evaluate([row]).Items).State);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage([row]));
        Assert.Contains(BlueprintReviewPolicy.Build([row], null, "", null, 2027).Exceptions,
            e => e.Kind == "SOURCE_COVERAGE");
    }

    [Fact]
    public void Quiz_without_prose_cannot_bypass_review()
    {
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new { questions = new[] { new { question = "[Generation failed]" } } });
        var row = Lesson() with { Blocks = [new LessonBlock("q", "quiz", "ready", "", payload, [], "", null)] };
        Assert.Contains(LessonQuality.Review(row, false).Issues, i => i.Code == "QUIZ_UNVERIFIED");
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage([row]));
    }

    [Fact]
    public void Required_coverage_is_recomputed_from_current_blocks()
    {
        var lesson = Lesson();
        const string text = "Bài tập E: Tính điện năng 100 W trong 3 giờ theo kWh và J.";
        var manifest = SourceCoverageManifest.BuildFromPages([text], lesson.Hash,
            sourceId: lesson.SourceId.ToString(), bookId: lesson.Book);
        var row = WithVerifiedCoverage(lesson, manifest, text);
        var block = row.Blocks[0];
        BlueprintPublicationPolicy.RequireCoverage([row]);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage(
            [row with { Blocks = [block with { EditedText = text.Replace("100 W","10 W") }] }]));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage(
            [row with { SourceId = Guid.NewGuid() }]));
    }

    [Fact]
    public void Legacy_manifest_remains_subject_to_coverage_and_unknown_versions_fail_closed()
    {
        var lesson = Lesson();
        const string text = "Bài tập E: Tính điện năng 100 W trong 3 giờ theo kWh và J.";
        var manifest = SourceCoverageManifest.BuildFromPages([text], lesson.Hash,
            sourceId: lesson.SourceId.ToString(), bookId: lesson.Book);
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new { body = text });
        var block = new LessonBlock("b", "text", "ready", "", payload, [], text, null);
        var originalItems = manifest.Items;
        manifest.Items = originalItems.Select((item, index) => index == 0
            ? item with { ProtectedTokens = [.. item.ProtectedTokens, "EQ:x=999"] } : item).ToArray();
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage(
            [lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash, Blocks = [block] }]));
        manifest.Items = originalItems;
        manifest.ManifestVersion = SourceCoverageManifest.LegacyVersion;
        manifest.Seal();
        var row = WithVerifiedCoverage(lesson, manifest, text);
        BlueprintPublicationPolicy.RequireCoverage([row]);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage(
            [row with { Blocks = [block with { EditedText = text.Replace("100 W", "10 W") }] }]));
        manifest.ManifestVersion = "99.0";
        manifest.Seal();
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.RequireCoverage(
            [row with { SourceCoverageManifestHash = manifest.ManifestHash }]));
    }

    [Fact]
    public void DeepTutor_academic_blocked_book_cannot_enter_talentprep()
    {
        BlueprintPublicationPolicy.RequireBookGateNotBlocked("NEEDS_REVIEW", "NEEDS_REVIEW");
        BlueprintPublicationPolicy.RequireBookGateNotBlocked(null, null);
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.RequireBookGateNotBlocked("BLOCKED", "ACADEMIC_BLOCKED"));
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintPublicationPolicy.RequireBookGateNotBlocked("NEEDS_REVIEW", "ACADEMIC_BLOCKED"));

        using var blocked = System.Text.Json.JsonDocument.Parse(
            """{"id":"bk_a","status":"ready","metadata":{"academic_status":"BLOCKED","academic_gate":"ACADEMIC_BLOCKED","academic_blockers":["source_coverage:partial:WORKED_EXAMPLE-2"]}}""");
        var error = Assert.Throws<AcademicValidationException>(() =>
            BlueprintBook.RequireBookGateNotBlocked(blocked.RootElement));
        Assert.Contains("source_coverage:partial:WORKED_EXAMPLE-2", error.Message);
        using var svgBlocked = System.Text.Json.JsonDocument.Parse(
            """{"id":"bk_a","status":"ready","metadata":{"academic_status":"BLOCKED","academic_gate":"ACADEMIC_BLOCKED","academic_blockers":["invalid_quadratic_svg:pg_48d4f97258#blocks/2 (blk_b2604ac723)"]}}""");
        var svgError = Assert.Throws<AcademicValidationException>(() =>
            BlueprintBook.RequireBookGateNotBlocked(svgBlocked.RootElement));
        Assert.Contains("invalid_quadratic_svg:pg_48d4f97258#blocks/2 (blk_b2604ac723)", svgError.Message);
        using var unsafeBlocked = System.Text.Json.JsonDocument.Parse(
            """{"id":"bk_a","status":"ready","metadata":{"academic_status":"BLOCKED","academic_gate":"ACADEMIC_BLOCKED","academic_blockers":["bad<script>alert(1)</script>"]}}""");
        var unsafeError = Assert.Throws<AcademicValidationException>(() =>
            BlueprintBook.RequireBookGateNotBlocked(unsafeBlocked.RootElement));
        Assert.DoesNotContain("<script>", unsafeError.Message);
        using var open = System.Text.Json.JsonDocument.Parse(
            """{"id":"bk_a","status":"ready","metadata":{"academic_status":"NEEDS_REVIEW"}}""");
        BlueprintBook.RequireBookGateNotBlocked(open.RootElement);
    }

    private static BlueprintLesson Lesson() => new(
        Guid.NewGuid(), "Đại số", "Phương trình", "Giải phương trình", "Giải phương trình bậc nhất", [],
        "Chương 1", "Bài 1", new string('a', 200), false, Guid.NewGuid(), "toan.pdf", new string('a', 64),
        "book-1", "page-1", "trang 12 • trang 13");

    private static BlueprintLesson WithVerifiedCoverage(BlueprintLesson lesson, SourceCoverageManifest manifest, string text)
    {
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(new { body = text });
        var block = new LessonBlock("b", "text", "ready", "", payload, [], text, null);
        var row = lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash, Blocks = [block] };
        var item = Assert.Single(manifest.Items);
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_EXACT",
            "The whole claim was independently checked.", [new(item.ItemId, item.PdfPage, text)]);
        var claim = AcademicAutoValidator.Apply(row, Assert.Single(BlueprintBook.ClaimsForReview(row)), block, verdict, "fixture");
        row = row with { ClaimEvidence = [claim] };
        string[] blockIds = [row.Page + "/" + block.Id];
        var coverage = new MachineCoverageVerification(row.SourceId, row.Hash,
            MachineCoverageVerification.Bind(item.RawText, [row], blockIds), blockIds,
            AcademicAutoValidator.Version + "/fixture", "The complete obligation is taught correctly.", DateTime.UtcNow);
        manifest.Items = [item with { MachineVerification = coverage }];
        return row;
    }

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
        Assert.Null(edited[0].CitationReviews![0].Evidence);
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

        var unresolved = citation with
        {
            Status = "ACCEPTED_UNRESOLVED",
            Evidence = null,
            Note = "Không truy xuất được bản in, người duyệt chấp nhận có ghi nhận."
        };
        BlueprintPublicationPolicy.ValidateCitation(unresolved);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateCitationForPublication(unresolved));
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

        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidatePublication(
            RuleSource(), "Trường A", "01", 2027, citations, flowCount: 3, approvedFlowCount: 3));
    }

    [Fact]
    public void Claim_evidence_is_separate_from_automated_result_and_requires_source_details_to_publish()
    {
        var claim = new BlueprintClaimEvidence("block-1", "Giải phương trình có hai nghiệm.", "NOT_RUN", "SUPPORTED",
            Guid.NewGuid(), "Sách giáo khoa Toán 9", "Trang in 42", "Phần hướng dẫn giải và kết quả x=2, x=3.",
            Manager, ReviewedAt, "Đã đối chiếu từng bước giải với nguồn.");

        BlueprintPublicationPolicy.ValidateClaimReview(claim);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(claim));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(claim with { VerificationStatus = "VERIFIED" }));
        Assert.Equal("NEEDS_REVIEW", BlueprintBook.VerificationStatusForDecision("SUPPORTED"));
        BlueprintPublicationPolicy.ValidateClaimReview(claim with { ReviewerDecision = "CONTRADICTED" });
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(
            claim with { ReviewerDecision = "CONTRADICTED" }));
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(
            claim with { SourceExcerpt = null }));
    }

    [Fact]
    public void Targeted_edit_matches_the_requested_lesson_and_fails_when_missing_or_ambiguous()
    {
        var target = Lesson() with { Title = "Bài cần sửa", Chapter = "Chương Hai" };
        var unrelated = target with { Id = Guid.NewGuid(), Title = "Bài khác", Chapter = "Chương Một" };
        var replacement = target with { Id = Guid.NewGuid() };

        Assert.Equal(replacement.Id, BlueprintBook.SelectTargetProposal(target, [unrelated, replacement]).Id);
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.SelectTargetProposal(target, [unrelated]));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.SelectTargetProposal(target, [replacement, replacement with { Id = Guid.NewGuid() }]));
    }

    [Fact]
    public void Lesson_taxonomy_keeps_multiple_skills_and_reuses_duplicate_skills_across_lessons()
    {
        var first = Lesson() with
        {
            SkillProposals = [new("Giải phương trình", ["Tìm nghiệm"]), new("Kiểm tra nghiệm", ["Thế nghiệm vào phương trình"])]
        };
        var second = first with { Id = Guid.NewGuid(), Title = "Bài tiếp theo", SkillProposals = [new("Giải phương trình", ["Tìm nghiệm nâng cao"])] };

        BlueprintBook.Validate([first, second]);
        Assert.Equal(2, BlueprintBook.SkillsForLesson(first).Length);
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.Validate([first with
        {
            SkillProposals = [new("Trùng", ["Mục tiêu"]), new(" trùng ", ["Mục tiêu khác"])]
        }]));
    }

    [Fact]
    public void Taxonomy_metadata_must_be_explicit_and_page_identity_must_match_the_requested_source()
    {
        using var valid = System.Text.Json.JsonDocument.Parse("""
        {"id":"page-1","book_id":"book-1","chapter_id":"chapter-1","taxonomy":{"domain":"Hình học","topic":"Tam giác","skills":[{"name":"Tính góc","objectives":["Tính tổng ba góc"]}]},"learning_objectives":["Giải bài tập"]}
        """);
        using var missing = System.Text.Json.JsonDocument.Parse("""{"title":"Bài học"}""");
        using var chapter = System.Text.Json.JsonDocument.Parse("{}");

        var proposal = BlueprintBook.ParseTaxonomy(valid.RootElement, chapter.RootElement);
        Assert.Equal("Hình học", proposal.Domain);
        Assert.Equal("Tam giác", proposal.Topic);
        Assert.Equal("Tính góc", proposal.Skills.Single().Name);
        BlueprintBook.ValidatePageIdentity(valid.RootElement, "page-1", "book-1", "chapter-1");
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.ParseTaxonomy(missing.RootElement, chapter.RootElement));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.ValidatePageIdentity(valid.RootElement, "different-page", "book-1", "chapter-1"));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.ValidatePageIdentity(valid.RootElement, "page-1", "different-book", "chapter-1"));
        Assert.Throws<AcademicValidationException>(() => BlueprintBook.ValidatePageIdentity(valid.RootElement, "page-1", "book-1", "different-chapter"));
    }
}
