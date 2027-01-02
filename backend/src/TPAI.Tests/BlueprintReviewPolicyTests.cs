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

    private static BlueprintLesson WithVerifiedClaim(BlueprintLesson lesson)
    {
        var block = Assert.Single(lesson.Blocks, b => !string.IsNullOrWhiteSpace(b.Text));
        var manifest = SourceCoverageManifest.BuildFromPages([block.Text], lesson.Hash,
            sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        lesson = lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var item = Assert.Single(manifest.Items);
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_EXACT", "Fixture verifier checked the complete claim.",
                [new(item.ItemId, item.PdfPage, block.Text.Trim())]), "fixture");
        return lesson with { ClaimEvidence = [claim] };
    }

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
    public void Quality_note_does_not_require_reapproving_exact_claims_or_clear_unknown_claims()
    {
        var text = string.Concat(Enumerable.Repeat("Hàm số bậc hai có dạng y = ax² với a ≠ 0. ", 5));
        var lesson = WithVerifiedClaim(Lesson([TextBlock("b1", text)], matches: [new SourceMatch("b1", 3, text)])
            with { SchemaVersion = 1, TaxonomyStatus = "PROPOSED" });
        var edit = lesson with { ReviewNote = "Đã đối chiếu mục hàm số trang 3." };
        var result = BlueprintBook.Merge([lesson], [edit], ManagerId).Single();
        Assert.Equal(ManagerId, result.Resolution?.Reviewer);
        Assert.Equal("PROPOSED", result.TaxonomyStatus);
        Assert.Null(BlueprintBook.ClaimsForReview(result).Single().ReviewedBy);
        var unknown = lesson with { Matches = [], ClaimEvidence = [] };
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintBook.Merge([unknown], [unknown with { ReviewNote = edit.ReviewNote }], ManagerId));
    }

    [Fact]
    public void ExactSourceTextStillRequiresIndependentAcademicVerification()
    {
        var text = "Hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ.";
        var lesson = Lesson([TextBlock("b1", text)],
            matches: [new SourceMatch("b1", 42, text)]);
        // A verbatim source match establishes provenance, not academic correctness.
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.Equal("SOURCE_EXACT", claim.Origin);
        Assert.False(BlueprintReviewPolicy.IsAutoCheckedClaim(claim));
        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.Equal(0, summary.ClaimAutoChecked);
        Assert.Equal(1, summary.ClaimNeedsReview);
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
        var lesson1 = WithVerifiedClaim(Lesson([TextBlock("b1", snippet)], matches: [new SourceMatch("b1", 5, snippet)], citation: snippet));
        var lesson2 = WithVerifiedClaim(Lesson([TextBlock("b1", snippet)], matches: [new SourceMatch("b1", 5, snippet)], citation: snippet));
        var summary = BlueprintReviewPolicy.Build([lesson1, lesson2], NoRegulation(), "Trường A", "01", 2027);
        Assert.Equal(1, summary.UniqueReferenceCount);
        Assert.Equal(2, summary.CitationTotal);
        Assert.Equal(2, summary.CitationAutoChecked);
        Assert.Equal(2, summary.ClaimAutoChecked);
        BlueprintReviewPolicy.RequireReady([lesson1, lesson2], NoRegulation(), "Trường A", "01", 2027, publish: true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pending_checkpoint_diagnostics_block_the_same_server_readiness_policy(bool publish)
    {
        var text = "Đoạn nguồn chung dùng để kiểm thử trạng thái kiểm định chưa hoàn tất.";
        var lesson = WithVerifiedClaim(Lesson([TextBlock("b1", text)], matches: [new SourceMatch("b1", 5, text)], citation: text));
        var flow = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [lesson])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flow,
            CreatedBy = owner,
            Blueprint = true,
            Status = "FAILED",
            AcademicValidationStatus = "INTERRUPTED",
            AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history),
            AcademicValidationCheckpointLessons = [lesson with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] }]
        };
        BlueprintReviewPolicy.RequireReady([lesson], NoRegulation(), "Trường A", "01", 2027, publish);

        var rows = BlueprintFlow.IncludePendingValidationDiagnostics([lesson], [job], flow, owner, 1, history);
        var error = Assert.Throws<AcademicValidationException>(() =>
            BlueprintReviewPolicy.RequireReady(rows, NoRegulation(), "Trường A", "01", 2027, publish));

        Assert.Contains("lỗi kỹ thuật", error.Message);
        Assert.Empty(lesson.AutomaticValidationDiagnostics);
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
    public void PartialVerbatimSnippetDoesNotProveWholeClaimOrCitation()
    {
        var snippet = "Hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ.";
        var paraphrase = "Người học cần nhớ rằng hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ trong bài.";
        var lesson = Lesson([TextBlock("b1", paraphrase)],
            matches: [new SourceMatch("b1", 42, snippet)], citation: "y = ax²");
        var claim = BlueprintBook.ClaimsForReview(lesson).Single();
        Assert.False(BlueprintReviewPolicy.IsAutoCheckedClaim(claim));
        Assert.Equal(BlueprintReviewCategories.NeedsReview, BlueprintReviewPolicy.ClassifyClaim(claim).Category);
        // A formula-like short string is not a citation at all; use a contained
        // prose fragment to prove containment alone no longer auto-checks.
        var contained = Lesson([TextBlock("b1", paraphrase)],
            matches: [new SourceMatch("b1", 42, snippet)], citation: "hàm số bậc hai có dạng");
        var citation = BlueprintBook.CitationsForReview(contained).Single();
        Assert.Equal(BlueprintReviewCategories.NeedsReview,
            BlueprintReviewPolicy.ClassifyCitation(contained, citation).Category);
    }

    [Fact]
    public void ChapterAnchorsWithKbNameInRefAreAccepted()
    {
        using var chapter = JsonDocument.Parse("""
        {
          "id":"ch_1",
          "title":"Chương 1",
          "learning_objectives":["Mục tiêu chương"],
          "source_anchors":[
            {"kind":"kb","kb_name":"","ref":"kb-1","snippet":"Đoạn nguồn trích từ tài liệu gốc."},
            {"kind":"kb","kb_name":"kb-1","snippet":"Đoạn nguồn thứ hai trích từ tài liệu gốc."}
          ]
        }
        """);
        using var page = JsonDocument.Parse("""
        {
          "id":"pg_1",
          "book_id":"bk_1",
          "chapter_id":"ch_1",
          "title":"Trang 1",
          "learning_objectives":["Mục tiêu chương"],
          "blocks":[{"id":"b1","type":"text","status":"ready","source_anchors":[{"kind":"kb","kb_name":"","ref":"kb-1","snippet":"Đoạn nguồn trích từ tài liệu gốc."}]}]
        }
        """);
        var chapterContract = DeepTutorContractNormalizer.NormalizeChapter(chapter.RootElement);
        var contract = DeepTutorContractNormalizer.NormalizePage(page.RootElement, chapterContract, "pg_1", "bk_1", "kb-1");
        Assert.DoesNotContain(contract.Issues, i => i.Code == "CHAPTER_SOURCE_ANCHOR_INVALID");
        Assert.DoesNotContain(contract.Issues, i => i.Code == "SOURCE_ANCHOR_INVALID");
    }

    [Fact]
    public void QuizStructureDeterminesBlockingVersusReviewSeverity()
    {
        var validPayload = JsonSerializer.SerializeToElement(new
        {
            questions = new[]
            {
                new { question = "Công thức nào có dạng y = ax²?", correct_answer = "A", options = new Dictionary<string, string> { ["A"] = "y = 3x²", ["B"] = "y = 3x + 2" } }
            }
        });
        var valid = Lesson([new LessonBlock("q1", "quiz", "ready", "", validPayload, [], "Câu hỏi kiểm tra.", null)]);
        var validIssues = LessonQuality.Review(valid, provenanceV2: false).Issues
            .Where(i => i.Code == "QUIZ_UNVERIFIED").ToArray();
        var validIssue = Assert.Single(validIssues);
        Assert.Equal("REVIEW", validIssue.Severity);

        var invalidPayload = JsonSerializer.SerializeToElement(new
        {
            questions = new[] { new { question = "Câu hỏi thiếu đáp án hợp lệ", correct_answer = "Z", options = new Dictionary<string, string> { ["A"] = "một" } } }
        });
        var invalid = Lesson([new LessonBlock("q1", "quiz", "ready", "", invalidPayload, [], "Câu hỏi kiểm tra.", null)]);
        var invalidIssue = Assert.Single(LessonQuality.Review(invalid, provenanceV2: false).Issues
            .Where(i => i.Code == "QUIZ_UNVERIFIED"));
        Assert.Equal("BLOCKER", invalidIssue.Severity);
    }

    [Fact]
    public void SameCoverageTargetAcrossLessonsCountsOnceAndStaysAdvisory()
    {
        var text = "Nội dung học tập thông thường về parabol và đồ thị hàm số.";
        var coverage = new[]
        {
            new CoverageItem(3, "Ví dụ 1", "Đoạn yêu cầu nguồn cho ví dụ một.", "NEEDS_REVIEW", [])
        };
        var lesson1 = Lesson([TextBlock("b1", text)]) with { Coverage = coverage };
        var lesson2 = Lesson([TextBlock("b1", text)]) with { Coverage = coverage };
        // Same source identity is required for the verified-common-cause grouping.
        lesson2 = lesson2 with { SourceId = lesson1.SourceId };
        var summary = BlueprintReviewPolicy.Build([lesson1, lesson2], NoRegulation(), "Trường A", "01", 2027);
        Assert.Single(summary.Exceptions.Where(e => e.Kind == "COVERAGE"));
        Assert.True(summary.AdvisoryCount >= 1);
        Assert.Equal(summary.UnresolvedExceptionCount - summary.AdvisoryCount, summary.RequiredHumanDecisionCount);
    }

    [Fact]
    public void Source_coverage_is_document_level_until_bound_evidence_identifies_a_related_lesson()
    {
        const string source = "Bài tập A: Giải phương trình x + 2 = 5.";
        var first = Lesson([TextBlock("first", "Nội dung khác không đề cập bài tập này.")], page: "p1");
        var manifest = SourceCoverageManifest.BuildFromPages([source], first.Hash,
            sourceId: first.SourceId.ToString("D"), bookId: first.Book);
        var second = first with { Id = Guid.NewGuid(), Page = "p2", Title = "Bài liên quan",
            Blocks = [TextBlock("second", source)], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        first = first with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };

        var withoutEvidence = BlueprintReviewPolicy.Build([first, second], NoRegulation(), "Trường A", "01", 2027);
        var documentFinding = Assert.Single(withoutEvidence.Exceptions, e => e.Kind == "SOURCE_COVERAGE");
        Assert.Equal(Guid.Empty, documentFinding.LessonId);
        Assert.Equal(source, documentFinding.Excerpt);

        var item = Assert.Single(manifest.Items);
        var claim = AcademicAutoValidator.Apply(second, Assert.Single(BlueprintBook.ClaimsForReview(second)), second.Blocks[0],
            new("supported", "SOURCE_EXACT", "The complete claim is source-bound.", [new(item.ItemId, item.PdfPage, source)]),
            "fixture");
        second = second with { ClaimEvidence = [claim] };
        var withEvidence = BlueprintReviewPolicy.Build([first, second], NoRegulation(), "Trường A", "01", 2027);
        var related = Assert.Single(withEvidence.Exceptions, e => e.Kind == "SOURCE_COVERAGE");
        Assert.Equal(second.Id, related.LessonId);
        Assert.Equal("Bài liên quan", related.LessonTitle);
    }

    [Fact]
    public void Pending_required_coverage_obligation_keeps_automatic_validation_resumable()
    {
        const string source = "Bài tập A: Giải phương trình x + 2 = 5.";
        var lesson = Lesson([TextBlock("b1", "Nội dung khác không đề cập bài tập này.")]);
        var manifest = SourceCoverageManifest.BuildFromPages([source], lesson.Hash,
            sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        lesson = lesson with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };

        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);

        Assert.Contains(summary.Exceptions, e => e.Kind == "SOURCE_COVERAGE");
        Assert.Empty(summary.TechnicalFailures);
        Assert.True(summary.CanResumeValidation);
        Assert.Equal(3, summary.RequiredHumanDecisionCount);
        Assert.Equal(2, summary.RequiredHumanDecisionGroupCount);
        Assert.Equal(0, summary.AdvisoryGroupCount);
        Assert.Equal(1, summary.SourceCoverageGroupCount);
        Assert.False(summary.CanApprove);
        Assert.False(summary.CanPublish);
        Assert.False(string.IsNullOrWhiteSpace(summary.ResumeValidationReason));
    }

    [Fact]
    public void AcceptedCitationBlocksPublishButNotApproval()
    {
        var text = "Nội dung học tập thông thường về parabol và đồ thị hàm số.";
        var lesson = WithVerifiedClaim(Lesson([TextBlock("b1", text)],
            reviews:
            [
                new BlueprintCitationEvidence("Tài liệu nội bộ", "ACCEPTED_UNRESOLVED", null,
                    ManagerId, ReviewedAt, "Không có bản gốc để đối chiếu.")
            ],
            citation: "Tài liệu nội bộ",
            matches: [new SourceMatch("b1", 4, text)]));
        BlueprintReviewPolicy.RequireReady([lesson], NoRegulation(), "Trường A", "01", 2027, publish: false);
        Assert.Throws<AcademicValidationException>(() =>
            BlueprintReviewPolicy.RequireReady([lesson], NoRegulation(), "Trường A", "01", 2027, publish: true));
    }

    [Fact]
    public void Insufficient_evidence_candidate_rejection_is_an_academic_exception_not_a_technical_failure()
    {
        const string source = "Phương trình bậc hai ax² + bx + c = 0 (a ≠ 0). Ví dụ x² - 5x + 6 = 0. Kiểm tra: 2²-5×2+6 = 0; 3²-5×3+6 = 0.";
        const string text = "Cẩn thận dấu của Δ: tính đúng Δ = b² − 4ac. Giữ nguyên dấu ±; thay từng nghiệm để kiểm tra.";
        var block = TextBlock("b1", text);
        var template = Lesson([block]);
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = manifest.Items.First();
        var claim = AcademicAutoValidator.Apply(template with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash },
            Assert.Single(BlueprintBook.ClaimsForReview(template)), block,
            new("partial", "SOURCE_DERIVED", "Công thức nghiệm tổng quát và dấu ± không có trong nguồn.", [new(item.ItemId, item.PdfPage, source)]),
            "fixture");
        var opId = Guid.NewGuid();
        var diag = $"b1: localized candidate did not pass complete source revalidation; original block remains authoritative " +
                   $"[op={opId:D}; stage=candidate_claim_revalidation; classification=insufficient_evidence; result=INCONCLUSIVE; outcome=partial; " +
                   $"evidence={item.ItemId}@p{item.PdfPage}; rationale=Lời nhắc giữ dấu ± và thay từng nghiệm để kiểm tra không được nêu hoặc minh họa trong PDF_SOURCE.]";
        var lesson = template with
        {
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash,
            ClaimEvidence = [claim],
            AutomaticValidationDiagnostics = [diag]
        };

        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.Empty(summary.TechnicalFailures);
        Assert.Single(summary.CandidateRejections);
        Assert.Equal(ValidationDiagnosticKinds.InsufficientEvidence, summary.CandidateRejections[0].Kind);
        Assert.Equal(1, summary.ClaimNeedsReview);
        Assert.False(summary.CanResumeValidation);
        Assert.False(summary.CanApprove);
        Assert.False(summary.CanPublish);

        var claimGroup = Assert.Single(summary.ExceptionGroups, g => g.Kind == "CLAIM" && g.BlockId == "b1");
        Assert.True(claimGroup.ExhaustedRecovery);
        Assert.Equal("ACADEMIC_DECISION", claimGroup.Disposition);
        Assert.NotNull(claimGroup.EvidenceNote);
        Assert.Contains("2²-5×2+6 = 0", claimGroup.EvidenceNote);
        Assert.Contains("INCONCLUSIVE", claimGroup.EvidenceNote);
    }

    [Theory]
    [InlineData("b1: verifier unavailable or invalid result (verifier timed out)", ValidationDiagnosticKinds.Technical, true)]
    [InlineData("b1: verifier unavailable or invalid result (invalid or incomplete verifier JSON)", ValidationDiagnosticKinds.Technical, true)]
    [InlineData("system: pending academic recovery requires resume/reconciliation", ValidationDiagnosticKinds.Technical, true)]
    [InlineData("b1: localized candidate did not pass complete source revalidation; original block remains authoritative [op=11111111-1111-1111-1111-111111111111; stage=candidate_claim_revalidation; classification=technical; result=INCONCLUSIVE; outcome=partial]", ValidationDiagnosticKinds.Technical, true)]
    [InlineData("b1: localized candidate did not pass complete source revalidation; original block remains authoritative [op=11111111-1111-1111-1111-111111111111; stage=candidate_claim_revalidation; classification=academic; result=INCORRECT; outcome=contradicted]", ValidationDiagnosticKinds.AcademicRejected, false)]
    [InlineData("b1: localized partial candidate rejected because it did not preserve original teaching; original block remains authoritative", ValidationDiagnosticKinds.PreservationRejected, false)]
    [InlineData("b1: localized candidate invalidated a dependent source-coverage record; original block remains authoritative", ValidationDiagnosticKinds.CoverageRegression, false)]
    [InlineData("b1: coverage candidate invalidated a dependent verified obligation; original block remains authoritative", ValidationDiagnosticKinds.CoverageRegression, false)]
    public void Diagnostic_classifier_separates_technical_failures_from_academic_and_preservation_rejections(
        string raw, string expectedKind, bool expectedTechnical)
    {
        var classified = BlueprintReviewPolicy.ClassifyDiagnostic(raw);
        Assert.Equal(expectedKind, classified.Kind);
        Assert.Equal(expectedTechnical, classified.IsTechnical);
    }

    [Fact]
    public void Mixed_technical_and_academic_diagnostics_stay_distinct_and_enable_retry()
    {
        var b1 = TextBlock("b1", "Nội dung một cần rà soát học thuật.");
        var b2 = TextBlock("b2", "Nội dung hai bị timeout.");
        var lesson = Lesson([b1, b2]) with
        {
            AutomaticValidationDiagnostics =
            [
                "b1: localized candidate did not pass complete source revalidation; original block remains authoritative [op=11111111-1111-1111-1111-111111111111; stage=candidate_claim_revalidation; classification=insufficient_evidence; result=INCONCLUSIVE; outcome=partial]",
                "b2: verifier unavailable or invalid result (verifier timed out)"
            ]
        };
        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.Single(summary.TechnicalFailures);
        Assert.Single(summary.CandidateRejections);
        Assert.Contains(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1");
        Assert.DoesNotContain(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b2");
        Assert.True(summary.CanResumeValidation);
        Assert.False(summary.CanApprove);
    }

    [Fact]
    public void Optional_interactive_and_skill_naming_note_do_not_block_approval_while_required_interactive_blocks()
    {
        const string exact = "Hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ.";
        var textBlock = TextBlock("t1", exact);
        var optionalInteractive = new LessonBlock("i1", "interactive", "ready", "",
            JsonSerializer.SerializeToElement(new { render_type = "html", code = new { content = "<div>ok</div>" } }), [], "", null);
        var baseLesson = Lesson([textBlock, optionalInteractive], matches: [new SourceMatch("t1", 1, exact)], citation: exact) with
        {
            GradeNineMath = true,
            Skill = "Hàm số y = ax²",
            SkillProposals = [new BlueprintSkillProposal("Hàm số y = ax²", ["Tính giá trị hàm số y = ax² tại các giá trị x cho trước."])]
        };
        baseLesson = WithVerifiedClaim(baseLesson);
        var optionalSummary = BlueprintReviewPolicy.Build([baseLesson], NoRegulation(), "Trường A", "01", 2027);
        Assert.True(optionalSummary.CanApprove);
        Assert.Single(optionalSummary.FunctionalRestrictions, r => !r.Blocking);
        Assert.Single(optionalSummary.OptionalRecommendations, r => r.Code == "AMBIGUOUS_SKILL");
        Assert.DoesNotContain(optionalSummary.Exceptions, e => e.BlockId == "i1");

        var requiredInteractive = optionalInteractive with
        {
            Payload = JsonSerializer.SerializeToElement(new { render_type = "html", required = true, code = new { content = "<div>req</div>" } })
        };
        var requiredSummary = BlueprintReviewPolicy.Build([baseLesson with { Blocks = [textBlock, requiredInteractive] }],
            NoRegulation(), "Trường A", "01", 2027);
        Assert.False(requiredSummary.CanApprove);
        Assert.Contains(requiredSummary.FunctionalRestrictions, r => r.Blocking);
        Assert.Contains(requiredSummary.Exceptions, e => e.Disposition == "FUNCTIONAL_RESTRICTION" && e.Category == BlueprintReviewCategories.Blocking);
    }

    [Fact]
    public void Stale_non_required_manifest_binding_is_reported_as_metadata_notice_and_never_treated_as_valid()
    {
        const string text = "Hàm số bậc hai có dạng y = ax² với a ≠ 0 được dùng làm ví dụ.";
        var block = TextBlock("t1", text);
        var template = Lesson([block], matches: [new SourceMatch("t1", 1, text)], citation: text);
        var manifest = SourceCoverageManifest.BuildFromPages(["y = ax² là công thức bậc hai."], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var eqItem = Assert.Single(manifest.Items);
        Assert.Equal("EQUATION", eqItem.ContentType);
        manifest.Items = [eqItem with
        {
            MachineVerification = new MachineCoverageVerification(template.SourceId, template.Hash,
                new string('0', 64), [$"{template.Page}/t1"], "stale-v1", "old rationale", DateTime.UtcNow.AddDays(-1))
        }];
        manifest.Seal();
        var lesson = template with { SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var summary = BlueprintReviewPolicy.Build([lesson], NoRegulation(), "Trường A", "01", 2027);
        var notice = Assert.Single(summary.MetadataNotices);
        Assert.Equal("STALE_NON_REQUIRED_BINDING", notice.Kind);
        Assert.Equal(eqItem.ItemId, notice.Reference);
    }
}
