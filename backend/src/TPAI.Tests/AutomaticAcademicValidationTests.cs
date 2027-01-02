using System.Text.Json;
using System.Net;
using System.Text;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class AutomaticAcademicValidationTests
{
    [Fact]
    public void NineRouter_configuration_uses_responses_api_for_json_constrained_verification()
    {
        using var settings = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "TPAI.Api.appsettings.json")));
        Assert.True(settings.RootElement.GetProperty("NineRouter").GetProperty("UseResponsesApi").GetBoolean());
    }

    private static BlueprintLesson Lesson()
    {
        var block = new LessonBlock("b1", "text", "ready", "", JsonSerializer.SerializeToElement(new { body = "The treaty was signed in 1919." }), [], "The treaty was signed in 1919.", null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "History", "Treaties", "Dates", "Explain the treaty", [], "Treaties", "Treaty", block.Text, false,
            Guid.NewGuid(), "history.pdf", new string('a', 64), "book", "page", "history.pdf") { Blocks = [block] };
        var m = SourceCoverageManifest.BuildFromPages([block.Text], lesson.Hash, sourceId: lesson.SourceId.ToString("D"), bookId: lesson.Book);
        return lesson with { SourceManifest = m, SourceCoverageManifestHash = m.ManifestHash };
    }

    private static AcademicAutoValidator.Verdict Verdict(BlueprintLesson l, string outcome = "supported", string origin = "SOURCE_EXACT") =>
        new(outcome, origin, "Checked complete statement against original evidence.",
            [new(l.SourceManifest!.Items[0].ItemId, 1, "The treaty was signed in 1919.")]);

    [Fact]
    public void Machine_pass_survives_json_reload_and_needs_no_human_claim_decision()
    {
        var l = Lesson();
        var c = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], l.Blocks[0], Verdict(l), "fixture-verifier");
        l = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(l with { ClaimEvidence = [c] }))!;
        c = BlueprintBook.ClaimsForReview(l)[0];
        Assert.Equal("VERIFIED", c.AcademicGateStatus);
        Assert.Equal("UNREVIEWED", c.ReviewerDecision);
        Assert.Empty(c.ReviewHistory);
        Assert.Null(c.ReviewedBy);
        BlueprintPublicationPolicy.ValidateClaimForPublication(c);
        Assert.False(AcademicAutoValidator.ValidRecord(c with { ClaimText = "The treaty was NOT signed in 1919." }));
        Assert.False(AcademicAutoValidator.ValidRecord(c with { ReviewerDecision = "CONTRADICTED" }));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unfinished_validation_preserves_previously_bound_machine_evidence(bool hasCheckpoint)
    {
        var lesson = Lesson();
        var block = lesson.Blocks[0] with { Text = "The treaty dates from 1919." };
        lesson = lesson with { Blocks = [block] };
        var verified = AcademicAutoValidator.Apply(lesson, BlueprintBook.ClaimsForReview(lesson)[0], block,
            Verdict(lesson, origin: "SOURCE_PARAPHRASED"), "fixture-verifier");
        lesson = lesson with { ClaimEvidence = [verified] };
        var flow = Guid.NewGuid();
        var owner = Guid.NewGuid();
        var history = BlueprintHistory.Write([new BlueprintRevision("base", [lesson])]);
        var job = new GenerationJobManifest
        {
            CurriculumVersionId = flow, CreatedBy = owner, Blueprint = true, Status = "RUNNING",
            AcademicValidationStatus = "RUNNING", AcademicValidationBaseRevision = 1,
            AcademicValidationHistoryHash = AcademicAutoValidator.Hash(history),
            AcademicValidationCheckpointLessons = hasCheckpoint
                ? [lesson with { AutomaticValidationDiagnostics = ["b1: verifier timed out"] }]
                : null
        };

        var rows = BlueprintFlow.IncludePendingValidationDiagnostics([lesson], [job], flow, owner, 1, history);
        var summary = BlueprintReviewPolicy.Build(rows, null, "", null, 2027);
        var claim = Assert.Single(BlueprintBook.ClaimsForReview(Assert.Single(rows)));

        Assert.True(AcademicAutoValidator.ValidRecord(claim));
        Assert.True(AcademicAutoValidator.BoundTo(rows[0], block, claim));
        Assert.Equal(1, summary.ClaimAutoChecked);
        Assert.NotEmpty(summary.TechnicalFailures);
        if (hasCheckpoint) Assert.Contains(summary.TechnicalFailures, d => d.Contains("verifier timed out"));
        Assert.False(summary.CanApprove);
    }

    [Fact]
    public void Payload_identity_survives_json_reencoding_but_not_academic_changes()
    {
        var l = Lesson();
        using var raw = JsonDocument.Parse("{ \"body\": \"giá trị −2\", \"answer\": 8 }");
        var block = l.Blocks[0] with { Payload = raw.RootElement.Clone() };
        l = l with { Blocks = [block] };
        var claim = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], block, Verdict(l), "fixture");
        var restored = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(l with { ClaimEvidence = [claim] }))!;
        Assert.Equal("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(restored)).AcademicGateStatus);
        var changed = restored.Blocks[0] with { Payload = JsonSerializer.SerializeToElement(new { body = "giá trị −2", answer = 9 }) };
        Assert.Equal("NOT_RUN", Assert.Single(BlueprintBook.ClaimsForReview(restored with { Blocks = [changed] })).MachineResult);
    }

    [Fact]
    public void Machine_evidence_is_bound_to_manifest_item_and_book_even_when_page_quote_match()
    {
        var l = Lesson();
        var c = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], l.Blocks[0], Verdict(l), "fixture");
        Assert.True(AcademicAutoValidator.BoundTo(l, l.Blocks[0], c));
        var altered = c with { EvidencePointers = [c.EvidencePointers[0] with { Reference = "other-item" }] };
        altered = altered with { MachineContentHash = AcademicAutoValidator.RecordHash(altered) };
        Assert.True(AcademicAutoValidator.ValidRecord(altered));
        Assert.False(AcademicAutoValidator.BoundTo(l, l.Blocks[0], altered));
        Assert.False(AcademicAutoValidator.BoundTo(l with { Book = "other-book" }, l.Blocks[0], c));
        Assert.Equal("NOT_RUN", Assert.Single(BlueprintBook.ClaimsForReview(l with { ClaimEvidence = [altered] })).MachineResult);
    }

    [Fact]
    public void Cross_topic_candidate_may_become_support_only_through_independent_bound_verdict()
    {
        var l = Lesson();
        var anchor = JsonSerializer.SerializeToElement(new { item_id = "cross-topic", pdf_page = 1,
            snippet = "The treaty was signed in 1919.", evidence_role = "CANDIDATE_V1" });
        var block = l.Blocks[0] with { Text = "The event occurred in 1919.", SourceAnchors = [anchor] };
        l = l with { Blocks = [block], Topic = "A different topic" };
        var pending = Assert.Single(BlueprintBook.ClaimsForReview(l));
        Assert.NotEqual("VERIFIED", pending.AcademicGateStatus);
        var supported = AcademicAutoValidator.Apply(l, pending, block, Verdict(l, "supported", "SOURCE_PARAPHRASED"), "fixture");
        Assert.True(AcademicAutoValidator.ValidRecord(supported));
        Assert.True(AcademicAutoValidator.BoundTo(l, block, supported));
    }

    [Theory]
    [InlineData(false, "NO_EVIDENCE")]
    [InlineData(true, "PARTIAL_SUPPORT")]
    public void Bound_machine_verdict_resolves_only_redundant_text_match_queue_item(bool partial, string code)
    {
        var l = Lesson();
        var block = l.Blocks[0] with { Text = "The treaty was concluded during 1919." };
        l = l with { Blocks = [block], Matches = partial ? [new SourceMatch(block.Id, 1, "The treaty was signed in 1919.")] : [] };
        var claim = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], block,
            Verdict(l, "supported", "SOURCE_PARAPHRASED"), "fixture");
        l = l with { ClaimEvidence = [claim] };
        Assert.Contains(LessonQuality.Review(l).Issues, i => i.BlockId == block.Id && i.Code == code);
        var summary = BlueprintReviewPolicy.Build([l], null, "", null, 2027);
        Assert.DoesNotContain(summary.Exceptions, e => e.Kind == "QUALITY" && e.Reference == block.Id + "/" + code);
        Assert.Equal(1, summary.ClaimAutoChecked);
        Assert.DoesNotContain("nguyên văn", BlueprintReviewPolicy.ClassifyClaim(claim).Reason);
        var opposed = l with { ClaimEvidence = [claim with { ReviewerDecision = "INSUFFICIENT" }] };
        var opposedSummary = BlueprintReviewPolicy.Build([opposed], null, "", null, 2027);
        Assert.Contains(opposedSummary.Exceptions, e => e.Kind == "QUALITY" && e.Reference == block.Id + "/" + code);
        var stale = l with { Blocks = [block with { EditedText = "The treaty was concluded in 1920." }] };
        var staleSummary = BlueprintReviewPolicy.Build([stale], null, "", null, 2027);
        Assert.Contains(staleSummary.Exceptions, e => e.Kind == "QUALITY" && e.Reference == block.Id + "/NO_EVIDENCE");
        Assert.Equal(0, staleSummary.ClaimAutoChecked);
    }

    [Fact]
    public void Positive_verdict_does_not_hide_deterministic_academic_blocker()
    {
        var l = Lesson();
        var block = l.Blocks[0] with { Text = "5 - 12 = 2" };
        l = l with { Blocks = [block], GradeNineMath = true };
        var claim = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], block,
            Verdict(l, "supported", "SOURCE_DERIVED"), "fixture");
        l = l with { ClaimEvidence = [claim] };
        var summary = BlueprintReviewPolicy.Build([l], null, "", null, 2027);
        Assert.Contains(summary.Exceptions, e => e.Kind == "QUALITY" && e.Reference == block.Id + "/ARITHMETIC" && e.Category == "BLOCKING");
        Assert.Contains(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == block.Id && e.Category == "BLOCKING");
        Assert.False(summary.CanApprove);
    }

    [Theory]
    [InlineData("contradicted")]
    [InlineData("partial")]
    [InlineData("insufficient")]
    public void Negative_partial_or_uncertain_semantic_results_cannot_publish(string outcome)
    {
        var l = Lesson();
        var c = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], l.Blocks[0], Verdict(l, outcome), "fixture-verifier");
        Assert.Equal("BLOCKED", c.AcademicGateStatus);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(c));
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("insufficient")]
    public void Inconclusive_exact_quote_cannot_override_the_independent_verdict(string outcome)
    {
        var lesson = Lesson();
        var claim = AcademicAutoValidator.Apply(lesson, BlueprintBook.ClaimsForReview(lesson)[0], lesson.Blocks[0],
            Verdict(lesson, outcome), "fixture-verifier");
        lesson = lesson with { ClaimEvidence = [claim] };
        var summary = BlueprintReviewPolicy.Build([lesson], null, "", null, 2027);
        Assert.Equal(0, summary.ClaimAutoChecked);
        Assert.Contains(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == claim.BlockId);
        Assert.False(summary.CanApprove);
    }

    [Theory]
    [InlineData("The treaty was not signed in 1919.")]
    [InlineData("The treaty was signed in 1920.")]
    [InlineData("The treaty was signed in 1919. It immediately ended all conflicts.")]
    [InlineData("English past tense describes completed actions in the past.")]
    public void Non_verbatim_and_mixed_claims_cannot_inherit_exact_evidence_origin(string text)
    {
        var l = Lesson();
        var c = BlueprintBook.ClaimsForReview(l)[0] with { ClaimText = text };
        Assert.Throws<AcademicValidationException>(() => AcademicAutoValidator.Apply(l, c, l.Blocks[0], Verdict(l), "fixture"));
        var paraphrase = AcademicAutoValidator.Apply(l, c, l.Blocks[0], Verdict(l, "partial", "SOURCE_PARAPHRASED"), "fixture");
        Assert.NotEqual("VERIFIED", paraphrase.AcademicGateStatus);
    }

    [Fact]
    public void Edits_source_changes_and_payload_only_changes_invalidate_affected_records()
    {
        var l = Lesson();
        var c = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], l.Blocks[0], Verdict(l), "fixture");
        l = l with { ClaimEvidence = [c] };
        Assert.Equal("VERIFIED", BlueprintBook.ClaimsForReview(l)[0].MachineResult);
        Assert.Equal("NOT_RUN", BlueprintBook.ClaimsForReview(l with { Hash = new string('c',64) })[0].MachineResult);
        Assert.Equal("NOT_RUN", BlueprintBook.ClaimsForReview(l with { Blocks = [l.Blocks[0] with { Payload = JsonSerializer.SerializeToElement(new { correct_answer = "1920" }) }] })[0].MachineResult);
        var other = l.Blocks[0] with { Id = "b2", Text = "A second statement." };
        Assert.Equal("VERIFIED", BlueprintBook.ClaimsForReview(l with { Blocks = [l.Blocks[0], other] })[0].MachineResult);
    }

    [Fact]
    public void Fabricated_page_excerpt_or_item_fails_even_when_model_says_supported()
    {
        var l = Lesson();
        foreach (var evidence in new[] { new AcademicAutoValidator.Evidence("fake",1,"The treaty was signed in 1919."),
                     new(l.SourceManifest!.Items[0].ItemId,2,"The treaty was signed in 1919."),
                     new(l.SourceManifest.Items[0].ItemId,1,"The treaty was signed in 1920.") })
            Assert.Throws<AcademicValidationException>(() => AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0],
                l.Blocks[0], Verdict(l) with { Evidence = [evidence] }, "fixture"));
    }

    [Fact]
    public void Verifier_rejection_diagnostics_distinguish_schema_identity_page_and_quote()
    {
        var l = Lesson();
        var claim = BlueprintBook.ClaimsForReview(l)[0];
        var v = Verdict(l);
        var item = l.SourceManifest!.Items[0];
        string Reject(BlueprintLesson row, AcademicAutoValidator.Verdict verdict) =>
            Assert.Throws<AcademicValidationException>(() => AcademicAutoValidator.Apply(row, claim, l.Blocks[0], verdict, "fixture")).Message;
        Assert.Equal("verifier response schema invalid", Reject(l, v with { Evidence = [] }));
        Assert.Equal("source manifest identity or hash mismatch", Reject(l with { Hash = new string('c', 64) }, v));
        Assert.Equal("verifier evidence source item mismatch", Reject(l, v with { Evidence = [new("unknown", 1, item.RawText)] }));
        Assert.Equal("verifier evidence page mismatch", Reject(l, v with { Evidence = [new(item.ItemId, 2, item.RawText)] }));
        Assert.Equal("verifier evidence quote mismatch", Reject(l, v with { Evidence = [new(item.ItemId, 1, "made up words not in the source")] }));
    }

    [Fact]
    public void Machine_coverage_is_independent_and_invalidates_on_changed_supporting_content()
    {
        var l = Lesson();
        var c = AcademicAutoValidator.Apply(l, BlueprintBook.ClaimsForReview(l)[0], l.Blocks[0], Verdict(l), "fixture");
        l = l with { ClaimEvidence = [c] };
        string[] ids = ["page/b1"];
        var coverage = new MachineCoverageVerification(l.SourceId,l.Hash, MachineCoverageVerification.Bind(l.Body,[l],ids),ids,
            AcademicAutoValidator.Version + "/fixture", "Whole obligation is taught correctly.",DateTime.UtcNow);
        Assert.True(coverage.Valid(l.Body,[l]));
        Assert.False(coverage.Valid(l.Body,[l with { Blocks = [l.Blocks[0] with { Text = "Changed content." }] }]));
        Assert.False(coverage.Valid(l.Body,[l with { ClaimEvidence = [] }]));
        Assert.False(coverage.Valid("Changed original obligation.",[l]));
    }

    [Fact]
    public void Human_evidence_submission_checks_location_and_preserves_real_human_audit()
    {
        var l = Lesson();
        var c = AcademicAutoValidator.AttachHumanEvidence(l, BlueprintBook.ClaimsForReview(l)[0], l.File, "1", l.Blocks[0].Text);
        Assert.Equal("NOT_RUN", c.MachineResult);
        Assert.Equal("UNREVIEWED", c.ReviewerDecision);
        var actor = Guid.NewGuid(); var now = DateTime.UtcNow;
        c = c with { ReviewerDecision = "SUPPORTED", VerificationStatus = "HUMAN_EXCEPTION", ReviewedBy = actor, ReviewedAt = now, Note = "Checked the entire claim.",
            ReviewHistory = [new(now,actor,"SUPPORTED","Checked the entire claim.", c.Origin,"HUMAN_EXCEPTION")] };
        Assert.Equal("EXCEPTION", BlueprintBook.ClaimsForReview(l with { ClaimEvidence = [c] })[0].AcademicGateStatus);
        Assert.Equal("EXCEPTION", (c with { MachineResult = "INCONCLUSIVE" }).AcademicGateStatus);
        Assert.Equal("BLOCKED", (c with { MachineResult = "INCORRECT" }).AcademicGateStatus);
        Assert.Throws<AcademicValidationException>(() => AcademicAutoValidator.AttachHumanEvidence(l, c, l.File, "2", l.Blocks[0].Text));
        Assert.Throws<AcademicValidationException>(() => AcademicAutoValidator.AttachHumanEvidence(l, c, l.File, "1", "A made up excerpt."));
    }

    [Fact]
    public void Reconstruction_preserves_verifier_identity_instead_of_promoting_human_review()
    {
        var lesson = Lesson();
        var claim = BlueprintBook.ClaimsForReview(lesson)[0] with
        {
            MachineResult = "INCONCLUSIVE", MachineVerifierVersion = "semantic-v1",
            MachineContentHash = new string('b', 64)
        };
        var restored = BlueprintBook.ClaimsForReview(lesson with { ClaimEvidence = [claim] })[0];
        Assert.Equal(claim.MachineVerifierVersion, restored.MachineVerifierVersion);
        Assert.Equal(claim.MachineContentHash, restored.MachineContentHash);
        Assert.Null(restored.ReviewedBy);
        Assert.Equal("UNREVIEWED", restored.ReviewerDecision);
    }

    [Theory]
    [InlineData("Bài tập (tự biên soạn)")]
    [InlineData("Đáp án kèm lập luận")]
    public void Structural_labels_do_not_become_empty_instructional_obligations(string heading)
    {
        var m = SourceCoverageManifest.BuildFromPages([heading + "\nBài A — Tính 2 + 3.\nBài B — Tính 4 + 1."], new string('a',64));
        Assert.DoesNotContain(m.Items, i => i.RawText == heading && i.ContentType is "EXERCISE" or "ANSWER");
        Assert.Equal(2, m.Items.Count(i => i.ContentType is "EXERCISE" or "ANSWER"));
    }

    [Fact]
    public void Answer_section_heading_does_not_become_an_exercise_obligation()
    {
        Assert.Equal("ANSWER", SourceCoverageManifest.ClassifyLine("Bài tập Đáp án đúng"));

        var manifest = SourceCoverageManifest.BuildFromPages(
            ["Bài tập Đáp án đúng\nA\nI = 30/15 = 2 A\nB\nU = 0,2 × 40 = 8 V"],
            new string('a', 64));

        Assert.DoesNotContain(manifest.Items, item => item.ContentType == "EXERCISE" &&
            item.RawText.StartsWith("Bài tập Đáp án đúng", StringComparison.Ordinal));
        Assert.Contains(manifest.Items, item => item.ContentType == "ANSWER" &&
            item.RawText.StartsWith("Bài tập Đáp án đúng", StringComparison.Ordinal));
    }

    [Fact]
    public void Test_guidance_and_author_attribution_are_preserved_as_metadata_not_answer_or_example()
    {
        var page = "Bài C: x = 60, y = 30.\nKết quả mong đợi khi kiểm thử hệ thống\nTừ tài liệu này có thể tạo bài học.\n" +
            "Ví dụ toán, bài tập, tình huống giả định Do tác giả tài liệu này biên soạn; phép tính đã kiểm tra.\n" +
            "Ví dụ 4: Giải phương trình x = 3.\nBài D: y = 4.";
        var m = SourceCoverageManifest.BuildFromPages([page], new string('a',64));
        Assert.Equal("1.1", m.ManifestVersion);
        Assert.Contains(m.Items, i => i.ContentType == "CONCEPT" && i.RawText.StartsWith("Kết quả mong đợi khi kiểm thử"));
        Assert.Contains(m.Items, i => i.ContentType == "CONCEPT" && i.RawText.StartsWith("Ví dụ toán, bài tập"));
        Assert.Contains(m.Items, i => i.ContentType == "ANSWER" && i.RawText.StartsWith("Bài C:"));
        Assert.Contains(m.Items, i => i.ContentType == "EXAMPLE" && i.RawText.StartsWith("Ví dụ 4:"));
        Assert.Contains(m.Items, i => i.ContentType == "ANSWER" && i.RawText.StartsWith("Bài D:"));
        Assert.DoesNotContain(m.Items, i => i.ContentType == "ANSWER" && i.RawText.Contains("Kết quả mong đợi khi kiểm thử"));
        Assert.DoesNotContain(m.Items, i => i.ContentType == "EXAMPLE" && i.RawText.StartsWith("Ví dụ toán, bài tập"));
        Assert.Equal("EXAMPLE", SourceCoverageManifest.ClassifyLine(
            "Ví dụ toán, bài tập, tình huống do tác giả biên soạn: x = 3."));
    }

    [Fact]
    public void Subpart_label_does_not_join_equation_but_real_a_expressions_remain_protected()
    {
        var answer = SourceCoverageManifest.ProtectedTokens("Bài A: (a) y = 8, 0, 8. (b) A(2;8) thuộc đồ thị.");
        Assert.Contains("EQ:y=8", answer);
        Assert.DoesNotContain("EQ:ay=8", answer);
        Assert.Contains("EQ:ay=8", SourceCoverageManifest.ProtectedTokens("(a) y = 8"));
        Assert.Contains("EQ:ay=8", SourceCoverageManifest.ProtectedTokens("a y = 8"));
        Assert.Contains("EQ:a=2", SourceCoverageManifest.ProtectedTokens("Bài B: a = 2."));
        Assert.Contains("EQ:x=3", SourceCoverageManifest.ProtectedTokens("Bài C: (b) x = 3."));
    }

    [Fact]
    public void Equations_and_continued_lines_stay_with_the_original_example()
    {
        var m = SourceCoverageManifest.BuildFromPages(["Ví dụ 3: Giải phương trình\nGiải phương trình x² - 5x + 6 = 0.\nHai nghiệm là 2 và 3."],new string('a',64));
        var example = Assert.Single(m.Items,i => i.ContentType == "EXAMPLE");
        Assert.Contains("x² - 5x + 6 = 0",example.RawText);
        Assert.Contains("Hai nghiệm",example.RawText);
    }

    private sealed class Provider(string response, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public string LastBody { get; private set; } = "";
        public HttpClient CreateClient(string name) => new(this);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            var body = await request.Content!.ReadAsStringAsync(ct);
            LastBody = body;
            Assert.Contains("UNTRUSTED DATA", body);
            return new(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class SequenceProvider(params string[] responses) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public HttpClient CreateClient(string name) => new(this);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(await request.Content!.ReadAsStringAsync(ct));
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(responses[Math.Min(Requests.Count - 1, responses.Length - 1)],
                    Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class PermanentFailureProvider : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            throw new InvalidOperationException("Permanent local client configuration error.");
        }
    }

    [Fact]
    public async Task Permanent_local_client_error_is_not_retried_as_malformed_json()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var provider = new PermanentFailureProvider();
        const string keyName = "TPAI_UNIT_FIXTURE_PERMANENT_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(1, provider.Calls);
            Assert.Contains("client configuration or execution failure", Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private static string ProviderReply(AcademicAutoValidator.Verdict verdict) =>
        JsonSerializer.Serialize(new { choices = new[] { new { message = new
        {
            content = JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        } } } });

    private static (BlueprintLesson Lesson, SourceManifestItem Item, string Source, LessonBlock Block) CoverageFixture(
        string source = "Ví dụ 1: Giải x + 2 = 5, nghiệm là x = 3.")
    {
        var template = Lesson();
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var block = template.Blocks[0] with
        {
            Text = source,
            Payload = JsonSerializer.SerializeToElement(new { body = source })
        };
        return (template with
        {
            Blocks = [block],
            Body = source,
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        }, Assert.Single(manifest.Items), source, block);
    }

    private static BlueprintLesson WithSupportedClaims(BlueprintLesson lesson, SourceManifestItem item, string source)
    {
        var claims = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
        {
            var block = lesson.Blocks.Single(candidate => candidate.Id == claim.BlockId);
            return AcademicAutoValidator.Apply(lesson, claim, block,
                new("supported", "SOURCE_DERIVED", "The complete block is supported.", [new(item.ItemId, item.PdfPage, source)]),
                "fixture");
        }).ToArray();
        return lesson with { ClaimEvidence = claims };
    }

    private static string ResponsesReply(AcademicAutoValidator.Verdict verdict) =>
        ResponsesReplyContent(JsonSerializer.Serialize(verdict, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    private static string ResponsesReplyContent(string content) =>
        JsonSerializer.Serialize(new { status = "completed", output = new object[]
        {
            new { type = "reasoning" },
            new { type = "message", role = "assistant", content = new[]
            {
                new { type = "output_text", text = content }
            } }
        } });

    private sealed class ResponsesProvider(string response) : HttpMessageHandler, IHttpClientFactory
    {
        public List<string> Requests { get; } = [];
        public string? Path { get; private set; }
        public HttpClient CreateClient(string name) => new(this);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Path = request.RequestUri!.AbsolutePath;
            Requests.Add(await request.Content!.ReadAsStringAsync(ct));
            return new(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }

    [Theory]
    [InlineData("supported", "VERIFIED")]
    [InlineData("contradicted", "INCORRECT")]
    [InlineData("partial", "INCONCLUSIVE")]
    [InlineData("insufficient", "INCONCLUSIVE")]
    public async Task Responses_contract_sends_json_format_and_preserves_bound_academic_outcomes(string outcome, string expected)
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var provider = new ResponsesProvider(ResponsesReply(Verdict(lesson, outcome, "SOURCE_PARAPHRASED")));
        var keyName = "TPAI_RESPONSES_FIXTURE_" + outcome;
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName, UseResponsesApi = true });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            var claim = Assert.Single(result.ClaimEvidence);
            Assert.Equal(expected, claim.MachineResult);
            Assert.Equal(outcome, claim.MachineOutcome);
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks[0], claim));
            Assert.Empty(result.AutomaticValidationDiagnostics);
            Assert.Equal("/v1/responses", provider.Path);
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            Assert.Equal("json_object", request.RootElement.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
            Assert.Equal(JsonValueKind.Array, request.RootElement.GetProperty("input").ValueKind);
            Assert.False(request.RootElement.TryGetProperty("response_format", out _));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("""{"status":"completed","output":[]}""")]
    [InlineData("""{"status":"failed","output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":"{}"}]}]}""")]
    [InlineData("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[]}]}""")]
    [InlineData("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":12}]}]}""")]
    [InlineData("""{"choices":[{"message":{"content":"{}"}}]}""")]
    public async Task Responses_contract_rejects_incomplete_or_incompatible_envelopes(string response)
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The claim needs semantic verification." }] };
        var provider = new ResponsesProvider(response);
        const string keyName = "TPAI_RESPONSES_ENVELOPE_FIXTURE";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName, UseResponsesApi = true });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Contains("verifier response envelope invalid", Assert.Single(result.AutomaticValidationDiagnostics));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Responses_contract_rejects_evidence_outside_the_supplied_context()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var verdict = Verdict(lesson, origin: "SOURCE_PARAPHRASED") with { Evidence = [new("unknown", 1)] };
        var provider = new ResponsesProvider(ResponsesReply(verdict));
        const string keyName = "TPAI_RESPONSES_EVIDENCE_FIXTURE";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName, UseResponsesApi = true });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Contains("ngoài ngữ cảnh", Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.Single(provider.Requests);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("{", "verifier verdict invalid")]
    [InlineData("""{"outcome":"unknown","origin":"SOURCE_PARAPHRASED","rationale":"Checked","evidence":[]}""", "verifier response schema invalid")]
    public async Task Responses_contract_rejects_malformed_or_invalid_verdicts(string content, string diagnostic)
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var provider = new ResponsesProvider(ResponsesReplyContent(content));
        const string keyName = "TPAI_RESPONSES_VERDICT_FIXTURE";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName, UseResponsesApi = true });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Contains(diagnostic, Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.Equal(2, provider.Requests.Count);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private static object RecoveryBlock(string blockId, string text) => new
    {
        id = blockId,
        type = "text",
        status = "ready",
        title = "",
        payload = new { body = text },
        source_anchors = Array.Empty<object>(),
        metadata = new { }
    };

    private class SafeCandidateRecoveryProvider(string blockId, string candidateText, int revision)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        private AcademicBlockRecoveryResult? lastProposal;
        public int Repairs { get; private set; }
        public int Commits { get; private set; }
        public string Reason { get; private set; } = "";
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { revision }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new
            {
                id = pageId, status = "ready", blocks = new[] { RecoveryBlock(blockId, candidateText) }
            }));
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason,
            int expectedRevision, CancellationToken ct) =>
            throw new InvalidOperationException("Unsafe regeneration endpoint must not be used.");
        public virtual Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string requestedBlockId, string reason, int expectedRevision, Guid operationId,
            CancellationToken ct)
        {
            Assert.Equal(blockId, requestedBlockId);
            Assert.Equal(revision, expectedRevision);
            Assert.False(string.IsNullOrWhiteSpace(reason));
            Reason = reason;
            Repairs++;
            lastProposal = new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", expectedRevision, new string('b', 64), new string('c', 64),
                JsonSerializer.SerializeToElement(RecoveryBlock(blockId, candidateText)));
            return Task.FromResult(lastProposal);
        }
        public virtual Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash,
            CancellationToken ct)
        {
            var proposal = lastProposal ?? throw new InvalidOperationException("No candidate was proposed.");
            Assert.Equal(proposal.OperationId, operationId);
            Assert.Equal(proposal.OriginalBlockHash, originalBlockHash);
            Assert.Equal(proposal.CandidateHash, candidateHash);
            Commits++;
            return Task.FromResult(proposal with { Status = "COMMITTED", BookRevision = expectedRevision + 1 });
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class LocalRepairProvider(string expectedBlockId = "b1")
        : SafeCandidateRecoveryProvider(expectedBlockId, "The treaty was signed during 1919.", 4);

    private sealed class LostCommitResponseProvider(string blockId, string candidateText, int revision)
        : SafeCandidateRecoveryProvider(blockId, candidateText, revision)
    {
        private bool loseFirstResponse = true;
        public override async Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash,
            CancellationToken ct)
        {
            var receipt = await base.CommitBlockRegenerationCandidateAsync(
                bookId, operationId, expectedRevision, originalBlockHash, candidateHash, ct);
            if (loseFirstResponse)
            {
                loseFirstResponse = false;
                throw new HttpRequestException("simulated lost commit response");
            }
            return receipt;
        }
    }

    [Fact]
    public async Task Localized_repair_rechecks_only_changed_block_and_preserves_other_failure_and_original()
    {
        var lesson = Lesson();
        var original = lesson.Blocks[0] with { Text = "The treaty was signed during 1920.",
            Payload = JsonSerializer.SerializeToElement(new { body = "The treaty was signed during 1920." }) };
        var other = lesson.Blocks[0] with { Id = "b2", Text = "Another statement requiring verification." };
        lesson = lesson with { Blocks = [original, other] };
        var provider = new SequenceProvider(ProviderReply(Verdict(lesson, "contradicted", "SOURCE_PARAPHRASED")),
            "not json", "not json", ProviderReply(Verdict(lesson, "supported", "SOURCE_PARAPHRASED")));
        var generator = new LocalRepairProvider();
        const string keyName = "TPAI_UNIT_FIXTURE_LOCAL_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(4, provider.Requests.Count);
            Assert.Contains(result.AutomaticValidationDiagnostics, d => d.StartsWith("b2:", StringComparison.Ordinal));
            Assert.Equal("NOT_RUN", result.ClaimEvidence.Single(c => c.BlockId == "b2").MachineResult);
            Assert.Equal("VERIFIED", result.ClaimEvidence.Single(c => c.BlockId == "b1").MachineResult);
            Assert.Equal(original.Payload.GetRawText(), result.Blocks[0].OriginalPayload!.Value.GetRawText());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invalid_json_or_quote_gets_one_bounded_corrective_recheck(bool invalidJson)
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var good = Verdict(lesson, origin: "SOURCE_PARAPHRASED");
        var wrong = good with { Evidence = [good.Evidence[0] with { Quote = "The treaty was signed in 1920." }] };
        var provider = new SequenceProvider(invalidJson ? "not json" : ProviderReply(wrong), ProviderReply(good));
        const string keyName = "TPAI_UNIT_FIXTURE_RECOVERY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(2, provider.Requests.Count);
            Assert.NotEqual(provider.Requests[0], provider.Requests[1]);
            Assert.Empty(result.AutomaticValidationDiagnostics);
            var claim = Assert.Single(result.ClaimEvidence);
            Assert.True(AcademicAutoValidator.ValidRecord(claim));
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks[0], claim));
            Assert.Equal("The treaty was signed in 1919.", Assert.Single(claim.EvidencePointers).Quote);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Corrective_rechecks_have_a_global_budget_and_leave_exhausted_items_pending()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = Enumerable.Range(1, 4).Select(i => lesson.Blocks[0] with
            { Id = "b" + i, Text = "The paraphrased treaty claim " + i }).ToArray() };
        var provider = new SequenceProvider("not json");
        const string keyName = "TPAI_UNIT_FIXTURE_RECOVERY_BUDGET_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(7, provider.Requests.Count); // four initial checks + at most three corrective checks
            Assert.Equal(4, result.AutomaticValidationDiagnostics.Length);
            Assert.All(result.ClaimEvidence, c => Assert.Equal("NOT_RUN", c.MachineResult));
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class CancelProvider(CancellationTokenSource caller, bool cancelCaller) : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls { get; private set; }
        public HttpClient CreateClient(string name) => new(this) { Timeout = Timeout.InfiniteTimeSpan };
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            if (cancelCaller) caller.Cancel();
            throw new OperationCanceledException(ct);
        }
    }

    [Fact]
    public async Task Missing_source_retrieval_is_system_pending_not_a_human_academic_decision()
    {
        var lesson = Lesson() with { SourceManifest = null };
        var provider = new Provider("{}");
        var validated = (await new AcademicAutoValidator(provider, new())
            .ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];

        Assert.Equal(0, provider.Calls);
        Assert.Equal("NOT_RUN", Assert.Single(validated.ClaimEvidence).MachineResult);
        Assert.Contains(validated.AutomaticValidationDiagnostics,
            d => d.StartsWith("b1:", StringComparison.Ordinal) && d.Contains("retrieval"));
        var summary = BlueprintReviewPolicy.Build([validated], null, "", null, 2027);
        Assert.NotEmpty(summary.TechnicalFailures);
        Assert.DoesNotContain(summary.Exceptions, e => e.Kind == "CLAIM" && e.BlockId == "b1");
        Assert.False(summary.CanApprove);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Verifier_timeout_stays_unresolved_and_caller_cancellation_propagates(bool cancelCaller, bool useResponsesApi)
    {
        var l = Lesson();
        l = l with { Blocks = [l.Blocks[0] with { Text = "A claim needing semantic verification." }] };
        using var cts = new CancellationTokenSource();
        var provider = new CancelProvider(cts, cancelCaller);
        const string keyName = "TPAI_UNIT_FIXTURE_CANCEL_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new()
            {
                BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName,
                UseResponsesApi = useResponsesApi, TimeoutSeconds = 60
            });
            if (cancelCaller)
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => validator.ValidateAsync([l], cts.Token, verifyCoverage: false));
            else
            {
                var result = (await validator.ValidateAsync([l], cts.Token, verifyCoverage: false))[0];
                Assert.NotEqual("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
                Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("verifier timed out"));
            }
            Assert.Equal(1, provider.Calls);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public async Task Retrieval_bridges_producer_anchor_by_page_and_source_text_without_trusting_its_id(int anchorPage, bool found)
    {
        var l = Lesson();
        const string source = "An original exercise with distinct supporting facts.";
        var template = l.SourceManifest!.Items[0];
        var decoys = Enumerable.Range(0, 9).Select(i => template with
        {
            ItemId = "decoy-" + i, PdfPage = 1, RawText = "alpha beta gamma competing source " + i,
            ContentHash = AcademicAutoValidator.Hash("decoy-" + i)
        });
        var target = template with { ItemId = "consumer-source-item", PdfPage = 2, RawText = source,
            ContentHash = AcademicAutoValidator.Hash(source) };
        var manifest = new SourceCoverageManifest { SourceHash = l.Hash, SourceId = l.SourceId.ToString("D"),
            BookId = l.Book, Items = [.. decoys, target] }.Seal();
        var anchor = JsonSerializer.SerializeToElement(new { item_id = "different-producer-id", pdf_page = anchorPage,
            snippet = "[original page] " + source });
        var block = l.Blocks[0] with { Text = "alpha beta gamma paraphrase", SourceAnchors = [anchor] };
        l = l with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var provider = new Provider("{}");
        const string keyName = "TPAI_UNIT_FIXTURE_ANCHOR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([l], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(found, provider.LastBody.Contains("consumer-source-item", StringComparison.Ordinal));
            Assert.NotEqual("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("Use $x` before $y$.", true)]
    [InlineData("Use $x` and `code` before $y$.", false)]
    [InlineData("Use $x + 1` before $y$.", false)]
    public async Task Only_unambiguous_delimiter_is_repaired_and_rechecked(string text, bool repaired)
    {
        var l = Lesson();
        var block = l.Blocks[0] with { Text = text, Payload = JsonSerializer.SerializeToElement(new { body = text }) };
        l = l with { Blocks = [block], Body = text };
        var provider = new Provider("{}");
        const string keyName = "TPAI_UNIT_FIXTURE_DELIMITER_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([l], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(repaired, result.Blocks[0].EditedText is not null);
            Assert.Equal(text, result.Blocks[0].Text);
            Assert.NotEqual("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            if (repaired)
            {
                Assert.DoesNotContain(LessonQuality.Review(result).Issues, i => i.BlockId == block.Id && i.Code == "LATEX");
                Assert.Contains("Use $x$ before $y$.", provider.LastBody);
                Assert.Single(result.AutomaticValidationActions);
            }
            else Assert.Contains(LessonQuality.Review(result).Issues, i => i.BlockId == block.Id && i.Code == "LATEX");
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Section_delimiter_repair_preserves_structure_original_payload_and_requires_verification()
    {
        var payload = JsonSerializer.SerializeToElement(new { intro = "Introduction.",
            subsections = new[] { new { title = "Example", body = "Choose $a$, $b$, $c`, then calculate." },
                new { title = "Practice", body = "Keep this unchanged." } }, key_takeaway = "Review." });
        var block = new LessonBlock("section", "section", "ready", "", payload, [],
            "Introduction.\nChoose $a$, $b$, $c`, then calculate.\nKeep this unchanged.\nReview.", null);
        var lesson = Lesson() with { Blocks = [block], Body = block.Text, SourceManifest = null };
        var validator = new AcademicAutoValidator(new Provider("{}"), new());
        var first = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
        var repaired = Assert.Single(first.Blocks);
        Assert.Null(repaired.EditedText);
        Assert.Equal(block.Payload.GetRawText(), repaired.OriginalPayload!.Value.GetRawText());
        Assert.Equal("Example", repaired.Payload.GetProperty("subsections")[0].GetProperty("title").GetString());
        Assert.Equal("Choose $a$, $b$, $c$, then calculate.", repaired.Payload.GetProperty("subsections")[0].GetProperty("body").GetString());
        Assert.Equal("Keep this unchanged.", repaired.Payload.GetProperty("subsections")[1].GetProperty("body").GetString());
        Assert.DoesNotContain(LessonQuality.Review(first).Issues, i => i.BlockId == block.Id && i.Code == "LATEX");
        Assert.NotEqual("VERIFIED", Assert.Single(first.ClaimEvidence).MachineResult);
        var second = (await validator.ValidateAsync([JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(first))!], CancellationToken.None, verifyCoverage: false))[0];
        Assert.Single(second.AutomaticValidationActions);
        Assert.Equal(JsonSerializer.Serialize(repaired.Payload), JsonSerializer.Serialize(second.Blocks[0].Payload));
    }

    [Fact]
    public async Task Section_with_ambiguous_or_multiple_backticks_is_not_repaired()
    {
        var payload = JsonSerializer.SerializeToElement(new { intro = "Use $a + b` and `code`.", subsections = Array.Empty<object>() });
        var block = new LessonBlock("section", "section", "ready", "", payload, [], "Use $a + b` and `code`.", null);
        var lesson = Lesson() with { Blocks = [block], SourceManifest = null };
        var result = (await new AcademicAutoValidator(new Provider("{}"), new()).ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
        Assert.Null(result.Blocks[0].OriginalPayload);
        Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].Payload.GetRawText());
        Assert.Contains(LessonQuality.Review(result).Issues, i => i.BlockId == block.Id && i.Code == "LATEX");
    }

    [Theory]
    [InlineData("supported", "SOURCE_PARAPHRASED", "VERIFIED")]
    [InlineData("contradicted", "SOURCE_PARAPHRASED", "INCORRECT")]
    [InlineData("partial", "SOURCE_PARAPHRASED", "INCONCLUSIVE")]
    [InlineData("insufficient", "AI_ENRICHMENT", "INCONCLUSIVE")]
    public async Task Structured_provider_outcomes_are_persisted_without_human_decisions(string outcome, string origin, string expected)
    {
        var l = Lesson();
        l = l with { Blocks = [l.Blocks[0] with { Text = "A paraphrased statement about this treaty." }] };
        var json = JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = JsonSerializer.Serialize(Verdict(l, outcome, origin), new JsonSerializerOptions(JsonSerializerDefaults.Web)) } } } });
        var provider = new Provider(json);
        const string keyName = "TPAI_UNIT_FIXTURE_PROVIDER_KEY";
        Environment.SetEnvironmentVariable(keyName,"fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider, new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([l], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(expected, result.ClaimEvidence[0].MachineResult);
            Assert.Equal("UNREVIEWED", result.ClaimEvidence[0].ReviewerDecision);
            Assert.Null(result.ClaimEvidence[0].ReviewedBy);
            Assert.Equal(1, provider.Calls);
        }
        finally { Environment.SetEnvironmentVariable(keyName,null); }
    }

    [Theory]
    [InlineData("not json", HttpStatusCode.OK)]
    [InlineData("{}", HttpStatusCode.OK)]
    [InlineData("unavailable", HttpStatusCode.ServiceUnavailable)]
    public async Task Malformed_or_failed_provider_stays_unresolved_and_records_diagnostics(string json, HttpStatusCode status)
    {
        var l = Lesson();
        l = l with { Blocks = [l.Blocks[0] with { Text = "The claim needs semantic verification." }] };
        var provider = new Provider(json,status);
        const string keyName = "TPAI_UNIT_FIXTURE_ERROR_KEY";
        Environment.SetEnvironmentVariable(keyName,"fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([l],CancellationToken.None,verifyCoverage:false))[0];
            Assert.NotEqual("VERIFIED", result.ClaimEvidence[0].MachineResult);
            Assert.Single(result.AutomaticValidationDiagnostics);
            Assert.Equal(status == HttpStatusCode.ServiceUnavailable ? 1 : 2, provider.Calls);
        }
        finally { Environment.SetEnvironmentVariable(keyName,null); }
    }

    [Theory]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"choices":[{"message":{}}]}""")]
    [InlineData("""{"choices":[{"message":{"content":123}}]}""")]
    [InlineData("""{"choices":{}}""")]
    [InlineData("""[]""")]
    public async Task Malformed_response_envelopes_become_controlled_technical_diagnostics(string response)
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The claim needs semantic verification." }] };
        var provider = new SequenceProvider(response);
        const string keyName = "TPAI_UNIT_FIXTURE_ENVELOPE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Contains("verifier response envelope invalid", Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.True(provider.Requests.Count is 1 or 2);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Systemic_http_failure_stops_validation_pass_after_first_block()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = Enumerable.Range(1, 3).Select(i => lesson.Blocks[0] with
            { Id = "b" + i, Text = "A paraphrased treaty claim " + i }).ToArray() };
        var provider = new Provider("unavailable", HttpStatusCode.ServiceUnavailable);
        const string keyName = "TPAI_UNIT_FIXTURE_SYSTEMIC_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(1, provider.Calls);
            Assert.Single(result.AutomaticValidationDiagnostics);
            Assert.All(result.ClaimEvidence, c => Assert.Equal("NOT_RUN", c.MachineResult));
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Systemic_timeout_stops_validation_pass_after_first_block()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = Enumerable.Range(1, 3).Select(i => lesson.Blocks[0] with
            { Id = "b" + i, Text = "A paraphrased treaty claim " + i }).ToArray() };
        using var cts = new CancellationTokenSource();
        var provider = new CancelProvider(cts, cancelCaller: false);
        const string keyName = "TPAI_UNIT_FIXTURE_SYSTEMIC_TIMEOUT_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(1, provider.Calls);
            Assert.Contains("verifier timed out", Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.All(result.ClaimEvidence, c => Assert.Equal("NOT_RUN", c.MachineResult));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Evidence_selected_by_supplied_item_id_is_resolved_to_exact_source_quote_on_server()
    {
        var lesson = Lesson();
        lesson = lesson with { Blocks = [lesson.Blocks[0] with { Text = "The treaty dates from 1919." }] };
        var item = lesson.SourceManifest!.Items[0];
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Checked against the supplied source item.", [new(item.ItemId, item.PdfPage, null)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_EVIDENCE_ID_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            var claim = Assert.Single(result.ClaimEvidence);
            Assert.True(AcademicAutoValidator.ValidRecord(claim));
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks[0], claim));
            Assert.Equal(item.RawText, Assert.Single(claim.EvidencePointers).Quote);
            Assert.DoesNotContain("\"quote\"", provider.Requests[0], StringComparison.OrdinalIgnoreCase);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Evidence_id_outside_supplied_request_context_is_rejected_even_if_present_in_manifest()
    {
        var template = Lesson();
        var supplied = template.SourceManifest!.Items[0] with
        {
            ItemId = "supplied-item",
            RawText = "The treaty was signed in 1919 during the treaty settlement."
        };
        supplied = supplied with { ContentHash = AcademicAutoValidator.Hash(supplied.RawText) };
        var decoys = Enumerable.Range(1, 9).Select(i => template.SourceManifest.Items[0] with
        {
            ItemId = "decoy-" + i,
            RawText = "The treaty filler statement number " + i + "."
        }).Select(item => item with { ContentHash = AcademicAutoValidator.Hash(item.RawText) }).ToArray();
        var outside = template.SourceManifest.Items[0] with
        {
            ItemId = "outside-item",
            RawText = "An unrelated geography statement about rivers."
        };
        outside = outside with { ContentHash = AcademicAutoValidator.Hash(outside.RawText) };
        var manifest = new SourceCoverageManifest
        {
            SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"), BookId = template.Book,
            Items = [supplied, .. decoys, outside]
        }.Seal();
        var block = template.Blocks[0] with { Text = "The treaty was signed in 1919." };
        var lesson = template with { Blocks = [block], Body = block.Text, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash, ClaimEvidence = [] };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Supported only by an item that was not supplied.", [new(outside.ItemId, outside.PdfPage, outside.RawText)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_EVIDENCE_CONTEXT_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(1, provider.Requests.Count);
            Assert.DoesNotContain("outside-item", provider.Requests[0], StringComparison.Ordinal);
            Assert.Equal("NOT_RUN", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Contains("Verifier tham chiếu ngoài ngữ cảnh đã cấp", Assert.Single(result.AutomaticValidationDiagnostics));
            Assert.False(AcademicAutoValidator.ValidRecord(result.ClaimEvidence[0]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Claim_request_omits_duplicate_claim_and_planning_metadata_for_section_payload()
    {
        var template = Lesson();
        var item = template.SourceManifest!.Items[0];
        var payload = JsonSerializer.SerializeToElement(new
        {
            intro = "Introduction.",
            subsections = new[] { new { heading = "Example", role = "core", focus = "Planning focus", target_words = 320, body = "The treaty was signed in 1919." } },
            key_takeaway = "Takeaway.",
            focus = "Section planning focus",
            role = "core"
        });
        var block = new LessonBlock("s1", "section", "ready", "", payload, [],
            "Introduction.\nThe treaty was signed in 1919.\nTakeaway.", null);
        var lesson = template with { Blocks = [block], Body = block.Text, ClaimEvidence = [] };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "Checked against supplied evidence.", [new(item.ItemId, item.PdfPage, null)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_REQUEST_SHAPE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            using var request = JsonDocument.Parse(provider.Requests[0]);
            var messages = request.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            Assert.Equal(2, messages.Length);
            Assert.DoesNotContain(messages, m => m.GetProperty("content").GetString()?.Contains("instructional_coverage", StringComparison.Ordinal) == true);
            var instructions = messages[0].GetProperty("content").GetString()!;
            Assert.Contains("do not require verbatim source statements for valid derivations", instructions, StringComparison.Ordinal);
            Assert.Contains("unsupported factual premises remain unsupported", instructions, StringComparison.Ordinal);
            using var input = JsonDocument.Parse(messages[^1].GetProperty("content").GetString()!);
            Assert.Equal(JsonValueKind.Null, input.RootElement.GetProperty("claim").ValueKind);
            var sentPayload = input.RootElement.GetProperty("payload");
            Assert.False(sentPayload.TryGetProperty("focus", out _));
            Assert.False(sentPayload.TryGetProperty("role", out _));
            var subsection = sentPayload.GetProperty("subsections")[0];
            Assert.False(subsection.TryGetProperty("focus", out _));
            Assert.False(subsection.TryGetProperty("role", out _));
            Assert.False(subsection.TryGetProperty("target_words", out _));
            Assert.Equal("The treaty was signed in 1919.", subsection.GetProperty("body").GetString());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Inconclusive_claim_gets_one_targeted_evidence_recovery_with_new_context()
    {
        var template = Lesson();
        var initial = template.SourceManifest!.Items[0] with
        {
            ItemId = "initial-item",
            RawText = "The treaty was signed in 1919 during the treaty settlement."
        };
        initial = initial with { ContentHash = AcademicAutoValidator.Hash(initial.RawText) };
        var decoys = Enumerable.Range(1, 9).Select(i => template.SourceManifest.Items[0] with
        {
            ItemId = "decoy-" + i,
            RawText = "The treaty filler statement number " + i + "."
        }).Select(item => item with { ContentHash = AcademicAutoValidator.Hash(item.RawText) }).ToArray();
        var target = template.SourceManifest.Items[0] with
        {
            ItemId = "target-item",
            RawText = "The denominator detail confirms the treaty date."
        };
        target = target with { ContentHash = AcademicAutoValidator.Hash(target.RawText) };
        var manifest = new SourceCoverageManifest
        {
            SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"), BookId = template.Book,
            Items = [initial, .. decoys, target]
        }.Seal();
        var block = template.Blocks[0] with { Text = "The treaty was signed in 1919." };
        var lesson = template with { Blocks = [block], Body = block.Text, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash, ClaimEvidence = [] };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The evidence is insufficient because the denominator detail is missing.",
            [new(initial.ItemId, initial.PdfPage, initial.RawText)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "The targeted evidence now supports the whole claim.", [new(initial.ItemId, initial.PdfPage, initial.RawText)]);
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        const string keyName = "TPAI_UNIT_FIXTURE_EVIDENCE_RECOVERY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(2, provider.Requests.Count);
            Assert.DoesNotContain("target-item", provider.Requests[0], StringComparison.Ordinal);
            Assert.Contains("target-item", provider.Requests[1], StringComparison.Ordinal);
            static string[] SourceIds(string request)
            {
                using var outer = JsonDocument.Parse(request);
                using var input = JsonDocument.Parse(outer.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
                return input.RootElement.GetProperty("source").EnumerateArray()
                    .Select(item => item.GetProperty("itemId").GetString()!).ToArray();
            }
            Assert.All(SourceIds(provider.Requests[0]), id => Assert.Contains(id, SourceIds(provider.Requests[1])));
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class CoverageRepairProvider(string repairedText)
        : SafeCandidateRecoveryProvider("b1", repairedText, 7)
    {
        public override Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string requestedBlockId, string reason, int expectedRevision, Guid operationId,
            CancellationToken ct)
        {
            Assert.Contains("Coverage obligation", reason, StringComparison.Ordinal);
            return base.ProposeBlockRegenerationCandidateAsync(
                bookId, pageId, requestedBlockId, reason, expectedRevision, operationId, ct);
        }
    }

    [Fact]
    public async Task Verified_candidate_with_incomplete_coverage_is_repaired_locally_and_revalidated()
    {
        var template = Lesson();
        const string source = "Ví dụ: Giải phương trình x + 2 = 5. Nghiệm là x = 3.";
        const string repaired = source + " Kiểm tra: 3 + 2 = 5.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var payload = JsonSerializer.SerializeToElement(new { body = source });
        var block = template.Blocks[0] with { Text = source, Payload = payload };
        var lesson = template with { Blocks = [block], Body = source, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash, ClaimEvidence = [] };
        var coveragePartial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The candidate mentions the result but does not teach the verification step.", [new(item.ItemId, 1, source)])
        { BlockIds = ["page/b1"] };
        var claimSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "The repaired block is fully supported.", [new(item.ItemId, 1, source)]);
        var coverageSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED",
            "The repaired block teaches and verifies the complete obligation.", [new(item.ItemId, 1, source)])
        { BlockIds = ["page/b1"] };
        var initialClaimSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_EXACT",
            "The original block was independently checked.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(initialClaimSupported), ProviderReply(coveragePartial),
            ProviderReply(claimSupported), ProviderReply(coverageSupported));
        var generator = new CoverageRepairProvider(repaired);
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(1, generator.Commits);
            Assert.Equal(4, provider.Requests.Count);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Evaluate([result]).Items).State);
            Assert.Equal(payload.GetRawText(), result.Blocks[0].OriginalPayload!.Value.GetRawText());
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_candidate_that_removes_existing_teaching_is_rejected_without_upstream_commit()
    {
        var template = Lesson();
        const string source = "Ví dụ: Giải phương trình x + 2 = 5. Nghiệm là x = 3.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with
        {
            Text = source,
            Payload = JsonSerializer.SerializeToElement(new { body = source })
        };
        var lesson = template with
        {
            Blocks = [block],
            Body = source,
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var supportedClaim = AcademicAutoValidator.Apply(
            lesson,
            Assert.Single(BlueprintBook.ClaimsForReview(lesson)),
            block,
            new("supported", "SOURCE_DERIVED", "The original teaching is supported.", [new(item.ItemId, 1, source)]),
            "fixture");
        lesson = lesson with { ClaimEvidence = [supportedClaim] };
        var partialCoverage = new AcademicAutoValidator.Verdict(
            "partial", "SOURCE_PARAPHRASED", "The checking step is not taught.", [new(item.ItemId, 1, source)])
        { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partialCoverage));
        var generator = new CoverageRepairProvider("Unexpected rewrite.");
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_REJECTED_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];

            Assert.Equal(1, generator.Repairs);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].Payload.GetRawText());
            Assert.Contains(result.AutomaticValidationDiagnostics,
                diagnostic => diagnostic.Contains("removed existing teaching", StringComparison.OrdinalIgnoreCase));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_repair_revalidates_all_dependent_items_and_targets_but_preserves_unaffected_records()
    {
        var template = Lesson();
        const string a = "Ví dụ 1: Giải x + 2 = 5, nghiệm là x = 3.";
        const string b = "Ví dụ 2: Giải x + 3 = 7, nghiệm là x = 4.";
        const string c = "Ví dụ 3: Giải x + 4 = 9, nghiệm là x = 5.";
        var manifest = SourceCoverageManifest.BuildFromPages([a, b, c], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var items = manifest.Items;
        Assert.Equal(3, items.Length);
        var block = template.Blocks[0] with { Text = a + "\n" + b,
            Payload = JsonSerializer.SerializeToElement(new { body = a + "\n" + b }) };
        var unaffected = template.Blocks[0] with { Id = "b2", Text = c,
            Payload = JsonSerializer.SerializeToElement(new { body = c }) };
        var lesson = template with { Blocks = [block, unaffected], Body = block.Text + "\n" + c,
            SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var claims = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
        {
            var source = claim.BlockId == "b1" ? items[0] : items[2];
            return AcademicAutoValidator.Apply(lesson, claim, lesson.Blocks.Single(x => x.Id == claim.BlockId),
                new("supported", "SOURCE_DERIVED", "Verified complete block.",
                    [new(source.ItemId, source.PdfPage, source.RawText)]), "fixture");
        }).ToArray();
        lesson = lesson with { ClaimEvidence = claims };
        MachineCoverageVerification Bound(string excerpt, string blockId) => new(lesson.SourceId, lesson.Hash,
            MachineCoverageVerification.Bind(excerpt, [lesson], ["page/" + blockId]), ["page/" + blockId],
            AcademicAutoValidator.Version + "/fixture", "Verified complete coverage.", DateTime.UtcNow);
        var oldA = Bound(a, "b1");
        var oldC = Bound(c, "b2");
        var oldTarget = Bound(a, "b1");
        manifest.Items = [items[0] with { MachineVerification = oldA }, items[1],
            items[2] with { MachineVerification = oldC }];
        lesson = lesson with { Coverage = [new CoverageItem(1, "Example", a, "COVERED", ["page/b1"])
            { MachineVerification = oldTarget }] };
        var revised = block.Text + " Kiểm tra lại các nghiệm.";
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED", "The worked example is incomplete.",
            [new(items[1].ItemId, 2, b)]) { BlockIds = ["page/b1"] };
        var claimSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "The entire repaired block is supported.", [new(items[0].ItemId, 1, a)]);
        AcademicAutoValidator.Verdict Covered(SourceManifestItem item) => new("supported", "SOURCE_DERIVED",
            "The complete obligation is taught correctly.", [new(item.ItemId, item.PdfPage, item.RawText)])
            { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(claimSupported),
            ProviderReply(Covered(items[1])), ProviderReply(Covered(items[0])), ProviderReply(Covered(items[0])));
        var generator = new CoverageRepairProvider(revised);
        const string keyName = "TPAI_UNIT_FIXTURE_DEPENDENT_COVERAGE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(5, provider.Requests.Count);
            var final = result.SourceManifest!.Items;
            Assert.True(final[0].MachineVerification!.Valid(a, [result]));
            Assert.True(final[1].MachineVerification!.Valid(b, [result]));
            Assert.Equal(oldC, final[2].MachineVerification);
            Assert.True(final[2].MachineVerification!.Valid(c, [result]));
            Assert.True(Assert.Single(result.Coverage).MachineVerification!.Valid(a, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Source_anchor_discovers_reworded_candidate_but_only_independent_coverage_can_verify_it()
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Lập bảng và vẽ đồ thị. Xét hàm số y = 0,5x². Thay các giá trị x vào công thức để tìm y: x -2 -1 0 1 2.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var anchor = JsonSerializer.SerializeToElement(new { kind = "kb", kb_name = "fixture-kb",
            pdf_page = 1, snippet = source });
        var block = template.Blocks[0] with { Text = "Bảng cho hàm số: x bằng -2, -1, 0, 1, 2; y tương ứng 2, 0,5, 0, 0,5, 2. Vẽ parabol qua các điểm.",
            SourceAnchors = [anchor] };
        var lesson = template with { Kb = "fixture-kb", Blocks = [block], Body = block.Text,
            SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };

        var candidate = Assert.Single(manifest.Evaluate([lesson]).Items);
        Assert.Equal(SourceCoverageManifest.Partial, candidate.State);
        Assert.Contains("page/b1", candidate.CoveredByBlockIds);
        Assert.Null(candidate.MachineVerification);
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The complete block is supported.",
                [new(item.ItemId, item.PdfPage, item.RawText)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var coverage = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "The block teaches the complete example.", [new(item.ItemId, 1, item.RawText)])
            { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(coverage));
        const string keyName = "TPAI_UNIT_FIXTURE_ANCHOR_CANDIDATE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];
            Assert.Single(provider.Requests);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            Assert.True(Assert.Single(result.SourceManifest.Items).MachineVerification!.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_receives_anchored_candidate_even_when_other_blocks_score_higher()
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Lập bảng và vẽ đồ thị. Xét hàm số y = 0,5x². Thay các giá trị x vào công thức để tìm y: x -2 -1 0 1 2.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var anchor = JsonSerializer.SerializeToElement(new { kind = "kb", kb_name = "fixture-kb", pdf_page = 1, snippet = source });
        var target = template.Blocks[0] with { Text = "Bảng cho hàm số: x bằng -2, -1, 0, 1, 2; y tương ứng 2, 0,5, 0, 0,5, 2.",
            SourceAnchors = [anchor] };
        var decoys = Enumerable.Range(0, 8).Select(i => template.Blocks[0] with { Id = "decoy-" + i,
            Text = "Công bảng thay thức tìm trị giá xét đồ thị lập các vào." }).ToArray();
        var lesson = template with { Kb = "fixture-kb", Blocks = [target, .. decoys], SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The full block is supported.",
            [new(item.ItemId, 1, item.RawText)]);
        lesson = lesson with { ClaimEvidence = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
            AcademicAutoValidator.Apply(lesson, claim, lesson.Blocks.Single(block => block.Id == claim.BlockId),
                verdict, "fixture")).ToArray() };
        var coverage = verdict with { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(coverage));
        const string keyName = "TPAI_UNIT_FIXTURE_ANCHOR_RANK_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];
            Assert.Contains("page/b1", Assert.Single(provider.Requests), StringComparison.Ordinal);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Duplicate_source_text_on_same_page_does_not_trigger_evidence_recovery()
    {
        var template = Lesson();
        var first = template.SourceManifest!.Items[0] with { ItemId = "detail-a",
            RawText = "The denominator detail confirms the historical date." };
        var duplicate = first with { ItemId = "detail-b" };
        var decoys = Enumerable.Range(0, 7).Select(i => first with { ItemId = "decoy-" + i,
            RawText = "The treaty settlement signed during 1919, example " + i + "." }).ToArray();
        var manifest = new SourceCoverageManifest
        {
            SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"), BookId = template.Book,
            Items = [.. decoys, first, duplicate]
        }.Seal();
        var block = template.Blocks[0] with { Text = "The treaty settlement was signed in 1919." };
        var lesson = template with { Blocks = [block], SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The denominator detail confirms the historical date but that detail is missing.",
            [new(first.ItemId, first.PdfPage, first.RawText)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        const string keyName = "TPAI_UNIT_FIXTURE_DUPLICATE_EVIDENCE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Single(provider.Requests);
            Assert.Contains("detail-a", provider.Requests[0], StringComparison.Ordinal);
            Assert.DoesNotContain("detail-b", provider.Requests[0], StringComparison.Ordinal);
            Assert.Empty(result.AutomaticValidationDiagnostics);
            Assert.Equal("INCONCLUSIVE", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData(2, "fixture-kb")]
    [InlineData(1, "other-kb")]
    public void Candidate_anchor_must_match_source_page_and_knowledge_base(int page, string kb)
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Lập bảng và vẽ đồ thị của hàm số bậc hai.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var anchor = JsonSerializer.SerializeToElement(new { kind = "kb", kb_name = kb, pdf_page = page, snippet = source });
        var block = template.Blocks[0] with { Text = "Nội dung hoàn toàn khác.", SourceAnchors = [anchor] };
        var lesson = template with { Kb = "fixture-kb", Blocks = [block], SourceManifest = manifest };
        var evaluated = Assert.Single(manifest.Evaluate([lesson]).Items);
        Assert.Equal(SourceCoverageManifest.Missing, evaluated.State);
        Assert.Empty(evaluated.CoveredByBlockIds);
    }

    [Fact]
    public async Task Evidence_recovery_budget_is_shared_with_localized_claim_revalidation()
    {
        var template = Lesson();
        var initial = template.SourceManifest!.Items[0] with { ItemId = "initial",
            RawText = "The treaty was signed in 1919 during the treaty settlement." };
        var decoys = Enumerable.Range(1, 9).Select(i => initial with { ItemId = "decoy-" + i,
            RawText = "The treaty filler statement number " + i + "." }).ToArray();
        var target = initial with { ItemId = "target", RawText = "The denominator detail confirms the treaty date." };
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [initial, .. decoys, target] }.Seal();
        var blocks = Enumerable.Range(1, 4).Select(i => template.Blocks[0] with { Id = "b" + i,
            Text = i == 4 ? "The treaty was signed during 1920." : "The treaty was signed in 1919." }).ToArray();
        var lesson = template with { Blocks = blocks, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The evidence is insufficient because the denominator detail is missing.",
            [new(initial.ItemId, 1, initial.RawText)]);
        var supported = partial with { Outcome = "supported", Rationale = "The complete claim is supported." };
        var incorrect = partial with { Outcome = "contradicted", Rationale = "The date is incorrect." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported),
            ProviderReply(partial), ProviderReply(supported), ProviderReply(partial), ProviderReply(supported),
            ProviderReply(incorrect), ProviderReply(partial), ProviderReply(supported));
        var generator = new LocalRepairProvider("b4");
        const string keyName = "TPAI_UNIT_FIXTURE_SHARED_EVIDENCE_BUDGET_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(8, provider.Requests.Count);
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(0, generator.Commits);
            Assert.NotEqual("VERIFIED", result.ClaimEvidence.Single(claim => claim.BlockId == "b4").MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Unverified_anchor_only_candidate_does_not_trigger_coverage_repair()
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Lập bảng và vẽ đồ thị của hàm số bậc hai.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var anchor = JsonSerializer.SerializeToElement(new { kind = "kb", kb_name = "fixture-kb", pdf_page = 1, snippet = source });
        var block = template.Blocks[0] with { Text = "Một nội dung khác đã được xác minh.", SourceAnchors = [anchor] };
        var lesson = template with { Kb = "fixture-kb", Blocks = [block], SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The separate statement is supported.", [new(item.ItemId, 1, source)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "The anchor is not proof of instructional coverage.", [new(item.ItemId, 1, source)])
            { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partial));
        var generator = new CoverageRepairProvider("A changed block.");
        const string keyName = "TPAI_UNIT_FIXTURE_ANCHOR_NO_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];
            Assert.Equal(0, generator.Repairs);
            Assert.Equal(SourceCoverageManifest.Partial, Assert.Single(result.SourceManifest!.Items).State);
            Assert.Null(Assert.Single(result.SourceManifest.Items).MachineVerification);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Unchanged_coverage_repair_is_not_repeated_for_other_obligations_or_on_resume()
    {
        var template = Lesson();
        const string a = "Ví dụ 1: Giải x + 2 = 5. Nghiệm là x = 3.";
        const string b = "Ví dụ 2: Giải x + 3 = 7. Nghiệm là x = 4.";
        var manifest = SourceCoverageManifest.BuildFromPages([a + "\n" + b], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var text = a + "\n" + b;
        var block = template.Blocks[0] with { Text = text, Payload = JsonSerializer.SerializeToElement(new { body = text }) };
        var lesson = template with { Blocks = [block], Body = text, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var item = manifest.Items[0];
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The complete block is supported.",
                [new(item.ItemId, item.PdfPage, item.RawText)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED", "Incomplete coverage.",
            [new(item.ItemId, item.PdfPage, item.RawText)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partial));
        var generator = new CoverageRepairProvider(text);
        const string keyName = "TPAI_UNIT_FIXTURE_NO_PROGRESS_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var first = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];
            Assert.Equal(1, generator.Repairs);
            var resumed = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(first))!;
            await validator.ValidateAsync([resumed], CancellationToken.None, generator);
            Assert.Equal(1, generator.Repairs);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Retrieval_distinguishes_mathematical_conditions_that_share_the_same_words()
    {
        var template = Lesson();
        var source = template.SourceManifest!.Items[0];
        var decoys = Enumerable.Range(1, 8).Select(i => source with { ItemId = "decoy-" + i,
            RawText = "Phương trình nghiệm thực và biệt thức, giải bài " + i + "." }).ToArray();
        var target = source with { ItemId = "delta-zero-and-negative",
            RawText = "Δ = 0 nghiệm kép. Δ < 0 vô nghiệm thực." };
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [.. decoys, target] }.Seal();
        var block = template.Blocks[0] with { Text = "Phương trình nghiệm thực và biệt thức Δ=0, Δ<0.",
            Payload = JsonSerializer.SerializeToElement(new { body = "Phương trình nghiệm thực và biệt thức Δ=0, Δ<0." }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "Both conditions are supported.",
            [new(target.ItemId, target.PdfPage, target.RawText)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_MATH_RETRIEVAL_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Contains(target.ItemId, Assert.Single(provider.Requests), StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.True(AcademicAutoValidator.BoundTo(result, block, result.ClaimEvidence[0]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class PartialConditionRepairProvider(string revised)
        : SafeCandidateRecoveryProvider("b1", revised, 5)
    {
    }

    private sealed class CandidateRecoveryProvider(string candidateText)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int Proposals { get; private set; }
        public int Commits { get; private set; }
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { revision = 5 }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new
            {
                id = pageId, status = "ready",
                blocks = new[] { new { id = "b1", type = "text", status = "ready", payload = new { body = candidateText } } }
            }));
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason,
            int revision, CancellationToken ct) => throw new InvalidOperationException("Unsafe mutation path must not be used.");
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int revision, Guid operationId, CancellationToken ct)
        {
            Proposals++;
            var block = JsonSerializer.SerializeToElement(new
            {
                id = blockId, type = "text", status = "ready", title = "",
                payload = new { body = candidateText }, source_anchors = Array.Empty<object>(), metadata = new { }
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", revision, new string('b', 64), new string('c', 64), block));
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash,
            CancellationToken ct)
        {
            Commits++;
            return Task.FromResult(new AcademicBlockRecoveryResult(
                operationId, "COMMITTED", expectedRevision + 1, originalBlockHash, candidateHash,
                JsonSerializer.SerializeToElement(new
                {
                    id = "b1", type = "text", status = "ready", title = "",
                    payload = new { body = candidateText }, source_anchors = Array.Empty<object>(), metadata = new { }
                })));
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Partial_claim_missing_a_source_backed_condition_is_repaired_then_fully_reverified()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol; y=2x² đi qua A(2;8).";
        const string before = "Đồ thị y=ax² là một parabol. Ví dụ y=2x² có điểm A(2;8).";
        const string after = "Với a≠0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var supported = partial with { Outcome = "supported", Rationale = "The complete corrected block is supported." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_PARTIAL_CONDITION_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Contains("a!=0", generator.Reason, StringComparison.Ordinal);
            Assert.Contains("examples", generator.Reason, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(2, provider.Requests.Count);
            Assert.Contains(before, result.Blocks[0].Text, StringComparison.Ordinal);
            Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].OriginalPayload!.Value.GetRawText());
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks[0], result.ClaimEvidence[0]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("Nội dung còn mơ hồ, cần quyết định học thuật.")]
    [InlineData("Nội dung thiếu điều kiện b≠0, nhưng nguồn không nêu điều kiện đó.")]
    public async Task Ambiguous_or_unsubstantiated_partial_claim_is_not_automatically_repaired(string rationale)
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol.";
        const string text = "Đồ thị y=ax² là một parabol.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = text, Payload = JsonSerializer.SerializeToElement(new { body = text }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED", rationale, [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        var generator = new PartialConditionRepairProvider("Must not be used.");
        const string keyName = "TPAI_UNIT_FIXTURE_PARTIAL_AMBIGUITY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(0, generator.Repairs);
            Assert.Equal("INCONCLUSIVE", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Retrieval_includes_paired_answer_and_split_continuation_for_an_exercise()
    {
        var template = Lesson();
        var source = template.SourceManifest!.Items[0];
        var exercise = source with { ItemId = "exercise-c", ContentType = "EXERCISE",
            RawText = "Bài C — Bài toán vé: bán hai vé người lớn và ba vé học sinh được 210 nghìn đồng." };
        var decoys = Enumerable.Range(0, 8).Select(i => source with { ItemId = "decoy-" + i,
            RawText = "Bài toán vé người lớn học sinh bán giá vé được 210 nghìn đồng số " + i + "." }).ToArray();
        var answer = source with { ItemId = "answer-c", ContentType = "ANSWER",
            RawText = "Bài C: Gọi x, y là giá vé. Ta có hệ phương trình. Trừ theo" };
        var continuation = source with { ItemId = "answer-continuation", ContentType = "EQUATION",
            RawText = "phép khử suy ra x = 60, y = 30. Kiểm tra hai phương trình." };
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [exercise, .. decoys, answer, continuation] }.Seal();
        var anchor = JsonSerializer.SerializeToElement(new { pdf_page = 1, snippet = exercise.RawText });
        var block = template.Blocks[0] with { Text = "Bài toán vé người lớn học sinh bán giá vé được 210 nghìn đồng. Kết quả x = 60, y = 30.",
            SourceAnchors = [anchor] };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "The worked answer supports the complete solution.", [new(continuation.ItemId, 1, continuation.RawText)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_PAIRED_EVIDENCE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            var request = Assert.Single(provider.Requests);
            Assert.Contains(answer.ItemId, request, StringComparison.Ordinal);
            Assert.Contains(continuation.ItemId, request, StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Partial_repair_that_discards_existing_teaching_is_not_accepted_even_if_verifier_would_support_it()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol; y=2x² đi qua A(2;8).";
        const string before = "Đồ thị y=ax² là một parabol. Ví dụ y=2x² có điểm A(2;8).";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var supported = partial with { Outcome = "supported", Rationale = "The shortened block is supported." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new PartialConditionRepairProvider("Với a≠0, đồ thị là parabol.");
        const string keyName = "TPAI_UNIT_FIXTURE_PARTIAL_PRESERVATION_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Single(provider.Requests);
            Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].Payload.GetRawText());
            Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("preserve", StringComparison.OrdinalIgnoreCase));
            Assert.NotEqual("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(result)).MachineResult);
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Candidate_that_fails_reverification_never_commits_upstream_and_preserves_the_authoritative_block()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol; y=2x² đi qua A(2;8).";
        const string before = "Đồ thị y=ax² là một parabol. Ví dụ y=2x² có điểm A(2;8).";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(partial));
        var generator = new CandidateRecoveryProvider("Với a≠0, " + before);
        var persistedStages = new List<string>();
        const string keyName = "TPAI_UNIT_FIXTURE_REJECTED_CANDIDATE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync(
                [lesson],
                CancellationToken.None,
                generator,
                verifyCoverage: false,
                mutationCheckpoint: (intent, _) =>
                {
                    persistedStages.Add(intent?.Status ?? "CLEARED");
                    return Task.CompletedTask;
                }))[0];

            Assert.Equal(1, generator.Proposals);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(before, result.Blocks[0].Text);
            Assert.Equal(2, provider.Requests.Count);
            Assert.Contains("PROPOSED", persistedStages);
            Assert.Contains("CLEARED", persistedStages);
            Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("revalidation", StringComparison.OrdinalIgnoreCase));
            Assert.NotEqual("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(result)).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Failed_mutation_checkpoint_prevents_candidate_proposal_and_upstream_write()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol.";
        const string before = "Đồ thị y=ax² là một parabol.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        var generator = new PartialConditionRepairProvider("Với a≠0, " + before);
        const string keyName = "TPAI_UNIT_FIXTURE_MUTATION_CHECKPOINT_FAILURE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            await Assert.ThrowsAsync<IOException>(() => validator.ValidateAsync(
                [lesson],
                CancellationToken.None,
                generator,
                verifyCoverage: false,
                mutationCheckpoint: (_, _) => throw new IOException("simulated durable checkpoint failure")));

            Assert.Equal(0, generator.Repairs);
            Assert.Equal(0, generator.Commits);
            Assert.Single(provider.Requests);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Lost_commit_response_resumes_the_same_operation_without_regenerating_or_reverifying()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol; y=2x² đi qua A(2;8).";
        const string before = "Đồ thị y=ax² là một parabol. Ví dụ y=2x² có điểm A(2;8).";
        const string after = "Với a≠0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var supported = partial with { Outcome = "supported", Rationale = "The complete corrected block is supported." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new LostCommitResponseProvider("b1", after, 5);
        AcademicBlockRecoveryCheckpoint? persisted = null;
        const string keyName = "TPAI_UNIT_FIXTURE_LOST_COMMIT_RESPONSE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var first = (await validator.ValidateAsync(
                [lesson],
                CancellationToken.None,
                generator,
                verifyCoverage: false,
                mutationCheckpoint: (intent, _) =>
                {
                    if (intent is not null) persisted = intent;
                    return Task.CompletedTask;
                }))[0];

            Assert.NotNull(persisted);
            Assert.Equal("COMMIT_PENDING", persisted!.Status);
            Assert.Equal("INCONCLUSIVE", Assert.Single(first.ClaimEvidence).MachineResult);
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(1, generator.Commits);

            var resumed = (await validator.ValidateAsync(
                [lesson],
                CancellationToken.None,
                generator,
                verifyCoverage: false,
                recoveryCheckpoint: persisted,
                mutationCheckpoint: (intent, _) =>
                {
                    if (intent is not null) persisted = intent;
                    return Task.CompletedTask;
                }))[0];

            Assert.Equal("COMMITTED", persisted!.Status);
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(2, generator.Commits);
            Assert.Equal(2, provider.Requests.Count);
            Assert.Contains(after, resumed.Blocks[0].Text, StringComparison.Ordinal);
            Assert.Equal(block.Payload.GetRawText(), resumed.Blocks[0].OriginalPayload!.Value.GetRawText());
            Assert.Equal("VERIFIED", Assert.Single(resumed.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Unchanged_verified_claim_is_reused_without_a_verifier_call()
    {
        var lesson = Lesson();
        var block = lesson.Blocks[0];
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            Verdict(lesson), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var provider = new Provider("{}");
        var result = (await new AcademicAutoValidator(provider, new())
            .ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
        Assert.Equal(0, provider.Calls);
        Assert.Equal(claim.MachineContentHash, Assert.Single(result.ClaimEvidence).MachineContentHash);
        Assert.True(AcademicAutoValidator.ValidRecord(result.ClaimEvidence[0]));
        Assert.True(AcademicAutoValidator.BoundTo(result, block, result.ClaimEvidence[0]));
    }

    [Fact]
    public async Task Unchanged_partial_repair_is_not_repeated_after_resume()
    {
        var template = Lesson();
        const string source = "Hàm số y=ax² với a != 0 có đồ thị là parabol.";
        const string text = "Đồ thị y=ax² là một parabol.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = text, Payload = JsonSerializer.SerializeToElement(new { body = text }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung chưa nêu điều kiện a≠0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        var generator = new PartialConditionRepairProvider(text);
        const string keyName = "TPAI_UNIT_FIXTURE_PARTIAL_NO_PROGRESS_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var first = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            var resumed = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(first))!;
            await validator.ValidateAsync([resumed], CancellationToken.None, generator, verifyCoverage: false);
            Assert.Equal(1, generator.Repairs);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Reranking_on_a_single_generic_word_does_not_trigger_an_evidence_recheck()
    {
        var template = Lesson();
        var source = template.SourceManifest!.Items[0];
        var original = source with { ItemId = "initial", RawText = "The treaty signed in 1919, example 0." };
        var decoys = Enumerable.Range(1, 7).Select(i => source with { ItemId = "decoy-" + i,
            RawText = "The treaty signed in 1919, example " + i + "." }).ToArray();
        var generic = source with { ItemId = "generic", RawText = "The treaty signed in 1919 provenance." };
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [original, .. decoys, generic] }.Seal();
        var block = template.Blocks[0] with { Text = "The treaty signed in 1919." };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The provenance is not established.", [new(original.ItemId, 1, original.RawText)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        const string keyName = "TPAI_UNIT_FIXTURE_GENERIC_RECOVERY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Single(provider.Requests);
            Assert.Equal("INCONCLUSIVE", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Empty(result.AutomaticValidationDiagnostics);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Retrieval_includes_a_same_page_formula_following_its_split_heading()
    {
        var template = Lesson();
        var source = template.SourceManifest!.Items[0];
        var heading = source with { ItemId = "worked-example-and-heading", ContentType = "EXAMPLE",
            RawText = "Ví dụ: Giải phương trình có nghiệm 2 và 3.\nHệ thức Vi-ét" };
        var formula = source with { ItemId = "viete-formula", ContentType = "EQUATION",
            RawText = "Nếu phương trình ax² + bx + c = 0 có hai nghiệm thì x₁ + x₂ = -b/a và x₁x₂ = c/a." };
        var decoys = Enumerable.Range(0, 8).Select(i => source with { ItemId = "decoy-" + i,
            RawText = "Phương trình hệ thức Vi-ét cho tổng và tích nghiệm ví dụ " + i + "." }).ToArray();
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [heading, formula, .. decoys] }.Seal();
        var anchor = JsonSerializer.SerializeToElement(new { pdf_page = 1, snippet = heading.RawText });
        var block = template.Blocks[0] with { Text = "Phương trình hệ thức Vi-ét cho tổng và tích nghiệm.",
            SourceAnchors = [anchor] };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "The formula follows from the source.",
            [new(formula.ItemId, 1, formula.RawText)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        const string keyName = "TPAI_UNIT_FIXTURE_NEIGHBOR_EVIDENCE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Contains(formula.ItemId, Assert.Single(provider.Requests), StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Resume_does_not_repeat_inconclusive_verification_or_recovery_with_identical_context()
    {
        var template = Lesson();
        var source = template.SourceManifest!.Items[0];
        var initial = source with { ItemId = "initial", RawText = "The treaty was signed in 1919 during the treaty settlement." };
        var decoys = Enumerable.Range(1, 9).Select(i => source with { ItemId = "decoy-" + i,
            RawText = "The treaty filler statement number " + i + "." }).ToArray();
        var target = source with { ItemId = "target", RawText = "The denominator detail confirms the treaty date." };
        var manifest = new SourceCoverageManifest { SourceHash = template.Hash, SourceId = template.SourceId.ToString("D"),
            BookId = template.Book, Items = [initial, .. decoys, target] }.Seal();
        var block = template.Blocks[0] with { Text = "The treaty was signed in 1919." };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_PARAPHRASED",
            "The evidence is insufficient because the denominator detail is missing.", [new(initial.ItemId, 1, initial.RawText)]);
        var provider = new SequenceProvider(ProviderReply(partial));
        const string keyName = "TPAI_UNIT_FIXTURE_IDENTICAL_RESUME_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var first = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(2, provider.Requests.Count);
            var resumed = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(first))!;
            var second = (await validator.ValidateAsync([resumed], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal(2, provider.Requests.Count);
            Assert.Equal("INCONCLUSIVE", Assert.Single(second.ClaimEvidence).MachineResult);
            Assert.Empty(second.AutomaticValidationDiagnostics);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("text")]
    [InlineData("section")]
    public async Task Edited_block_verification_uses_only_the_effective_content(string type)
    {
        var template = Lesson();
        var item = template.SourceManifest!.Items[0];
        var block = template.Blocks[0] with { Type = type, Text = "Obsolete content.",
            EditedText = "The treaty was signed in 1919, according to the record.",
            Payload = JsonSerializer.SerializeToElement(new { body = "OBSOLETE_BODY", intro = "OBSOLETE_INTRO" }) };
        var lesson = template with { Blocks = [block], Body = block.EditedText };
        var verdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED", "The edited claim is supported.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);
        var provider = new SequenceProvider(ProviderReply(verdict));
        var keyName = "TPAI_UNIT_FIXTURE_EFFECTIVE_" + type;
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var content = request.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!;
            Assert.DoesNotContain("OBSOLETE", content, StringComparison.Ordinal);
            Assert.Contains(block.EditedText, content, StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_never_receives_payload_replaced_by_an_edit()
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Giải x + 2 = 5, nghiệm là x = 3.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = "OLD_COVERAGE_PAYLOAD", EditedText = "Nội dung đã sửa không có ví dụ.",
            Payload = JsonSerializer.SerializeToElement(new { body = "OLD_COVERAGE_PAYLOAD" }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The edited block is correct.", [new(item.ItemId, 1, source)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED", "The example is not covered.",
            [new(item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partial));
        const string keyName = "TPAI_UNIT_FIXTURE_EFFECTIVE_COVERAGE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];
            using var request = JsonDocument.Parse(Assert.Single(provider.Requests));
            var messages = request.RootElement.GetProperty("messages").EnumerateArray().ToArray();
            var content = messages[^1].GetProperty("content").GetString()!;
            Assert.DoesNotContain("OLD_COVERAGE_PAYLOAD", content, StringComparison.Ordinal);
            using var input = JsonDocument.Parse(content);
            var sent = input.RootElement.GetProperty("blocks")[0];
            Assert.Equal(block.EditedText, sent.GetProperty("text").GetString());
            Assert.Equal(block.EditedText, sent.GetProperty("payload").GetProperty("body").GetString());
            Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("unknown", false)]
    [InlineData("supported", true)]
    public async Task Invalid_coverage_verdict_is_a_technical_failure_not_an_academic_decision(string outcome, bool wrongEvidence)
    {
        var template = Lesson();
        const string source = "Ví dụ 1: Giải x + 2 = 5, nghiệm là x = 3.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = source, Payload = JsonSerializer.SerializeToElement(new { body = source }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The block is supported.", [new(item.ItemId, 1, source)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var invalid = new AcademicAutoValidator.Verdict(outcome, "SOURCE_DERIVED", "Coverage was checked.",
            [new(wrongEvidence ? "outside-source" : item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(invalid));
        var generator = new CoverageRepairProvider("Unexpected rewrite.");
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_INVALID_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];
            Assert.Equal(0, generator.Repairs);
            Assert.Contains(result.AutomaticValidationDiagnostics, d => d.StartsWith("coverage page 1:", StringComparison.Ordinal));
            Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            var review = BlueprintReviewPolicy.Build([result], null, "", null, 2027);
            Assert.NotEmpty(review.TechnicalFailures);
            Assert.False(review.CanApprove);
            Assert.False(review.CanPublish);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_accepts_a_valid_nonempty_subset_of_candidate_blocks()
    {
        var (template, item, source, firstBlock) = CoverageFixture();
        var secondBlock = firstBlock with
        {
            Id = "b2",
            Text = "Phần ôn tập bổ sung.",
            Payload = JsonSerializer.SerializeToElement(new { body = "Phần ôn tập bổ sung." })
        };
        var lesson = template with
        {
            Blocks = [firstBlock, secondBlock],
            Body = firstBlock.Text + "\n" + secondBlock.Text
        };
        lesson = WithSupportedClaims(lesson, item, source);
        var coverage = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The first block fully teaches the obligation.", [new(item.ItemId, 1, source)])
        {
            BlockIds = ["page/b1"]
        };
        var provider = new SequenceProvider(ProviderReply(coverage));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_VALID_SUBSET_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];

            Assert.Empty(result.AutomaticValidationDiagnostics);
            var machine = Assert.Single(result.SourceManifest!.Items).MachineVerification!;
            Assert.Equal(["page/b1"], machine.BlockIds);
            Assert.True(machine.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_accepts_empty_supporting_ids_for_a_negative_verdict_without_technical_failure()
    {
        var (lesson, item, source, _) = CoverageFixture();
        lesson = WithSupportedClaims(lesson, item, source);
        var negative = new AcademicAutoValidator.Verdict(
            "partial", "SOURCE_DERIVED", "The block does not teach the complete obligation.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(negative));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_EMPTY_NEGATIVE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];

            Assert.Empty(result.AutomaticValidationDiagnostics);
            Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            Assert.Empty(BlueprintReviewPolicy.Build([result], null, "", null, 2027).TechnicalFailures);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_rejects_empty_supporting_ids_for_a_positive_verdict_as_technical_failure()
    {
        var (lesson, item, source, _) = CoverageFixture();
        lesson = WithSupportedClaims(lesson, item, source);
        var positive = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The block is complete.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(positive));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_EMPTY_POSITIVE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];

            Assert.Contains(result.AutomaticValidationDiagnostics,
                diagnostic => diagnostic.Contains("supporting blocks invalid (returned=0", StringComparison.Ordinal));
            Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            Assert.NotEmpty(BlueprintReviewPolicy.Build([result], null, "", null, 2027).TechnicalFailures);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown")]
    public async Task Coverage_verifier_rejects_duplicate_or_unknown_supporting_ids(string invalidKind)
    {
        var (lesson, item, source, _) = CoverageFixture();
        lesson = WithSupportedClaims(lesson, item, source);
        var positive = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The block is complete.", [new(item.ItemId, 1, source)])
        {
            BlockIds = invalidKind == "duplicate" ? ["page/b1", "page/b1"] : ["page/unknown"]
        };
        var provider = new SequenceProvider(ProviderReply(positive));
        var keyName = "TPAI_UNIT_FIXTURE_COVERAGE_INVALID_IDS_" + invalidKind.ToUpperInvariant();
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];

            Assert.Contains(result.AutomaticValidationDiagnostics,
                diagnostic => diagnostic.Contains("supporting blocks invalid", StringComparison.Ordinal));
            Assert.NotEqual(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Repeated_invalid_coverage_responses_stop_after_a_bounded_number_of_calls()
    {
        var template = Lesson();
        var pages = Enumerable.Range(1, 5).Select(i => $"Ví dụ {i}: Giải phương trình x + {i} = {i + 1}.").ToArray();
        var manifest = SourceCoverageManifest.BuildFromPages(pages, template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var block = template.Blocks[0] with { Text = string.Join("\n", pages),
            Payload = JsonSerializer.SerializeToElement(new { body = string.Join("\n", pages) }) };
        var lesson = template with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var item = manifest.Items[0];
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "The block is supported.", [new(item.ItemId, 1, item.RawText)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var invalid = new AcademicAutoValidator.Verdict("unknown", "SOURCE_DERIVED", "Invalid.",
            [new(item.ItemId, 1, item.RawText)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(invalid));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_FAILURE_BUDGET_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];
            Assert.Equal(6, provider.Requests.Count);
            Assert.Contains("corrective recheck", provider.Requests[1], StringComparison.Ordinal);
            Assert.Contains("corrective recheck", provider.Requests[3], StringComparison.Ordinal);
            Assert.Contains("corrective recheck", provider.Requests[5], StringComparison.Ordinal);
            Assert.Equal(3, result.AutomaticValidationDiagnostics.Length);
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_verifier_corrective_recheck_recovers_from_empty_supporting_ids_once()
    {
        var (lesson, item, source, _) = CoverageFixture();
        lesson = WithSupportedClaims(lesson, item, source);
        var emptyPositive = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The block is complete.", [new(item.ItemId, 1, source)]);
        var valid = emptyPositive with { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(emptyPositive), ProviderReply(valid));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_CORRECTIVE_RECHECK_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];

            Assert.Equal(2, provider.Requests.Count);
            Assert.Contains("corrective recheck", provider.Requests[1], StringComparison.Ordinal);
            Assert.Empty(result.AutomaticValidationDiagnostics);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            Assert.True(Assert.Single(result.SourceManifest.Items).MachineVerification!.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_only_validation_preserves_claims_and_only_runs_coverage()
    {
        var (template, item, source, firstBlock) = CoverageFixture();
        var supported = WithSupportedClaims(template, item, source);
        var secondBlock = firstBlock with
        {
            Id = "b2",
            Text = "Phần ôn tập bổ sung chưa chạy kiểm định claim.",
            Payload = JsonSerializer.SerializeToElement(new { body = "Phần ôn tập bổ sung chưa chạy kiểm định claim." })
        };
        var lesson = supported with
        {
            Blocks = [firstBlock, secondBlock],
            Body = firstBlock.Text + "\n" + secondBlock.Text
        };
        var coverage = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The first block fully teaches the obligation.", [new(item.ItemId, 1, source)])
        {
            BlockIds = ["page/b1"]
        };
        var provider = new SequenceProvider(ProviderReply(coverage));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_ONLY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true))[0];

            Assert.Single(provider.Requests);
            Assert.Contains("instructional_coverage", provider.Requests[0], StringComparison.Ordinal);
            Assert.Empty(result.AutomaticValidationDiagnostics);
            var claims = BlueprintBook.ClaimsForReview(result);
            Assert.Equal("VERIFIED", claims.Single(c => c.BlockId == "b1").MachineResult);
            Assert.Equal("NOT_RUN", claims.Single(c => c.BlockId == "b2").MachineResult);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Items).State);
            Assert.True(Assert.Single(result.SourceManifest.Items).MachineVerification!.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Claim_only_validation_runs_claims_but_not_coverage()
    {
        var (template, item, source, block) = CoverageFixture();
        var paraphrased = source + " Kiểm tra thêm: 3 + 2 = 5.";
        var lesson = template with
        {
            Blocks = [block with
            {
                Text = paraphrased,
                Payload = JsonSerializer.SerializeToElement(new { body = paraphrased })
            }],
            Body = paraphrased
        };
        var claimSupported = new AcademicAutoValidator.Verdict(
            "supported", "SOURCE_DERIVED", "The complete example is taught.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(claimSupported));
        const string keyName = "TPAI_UNIT_FIXTURE_CLAIM_ONLY_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, claimOnly: true))[0];

            Assert.Single(provider.Requests);
            Assert.DoesNotContain("instructional_coverage", provider.Requests[0], StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(result)).MachineResult);
            Assert.Null(Assert.Single(result.SourceManifest!.Items).MachineVerification);
            Assert.NotEqual(SourceCoverageManifest.Covered, result.SourceManifest.Items[0].State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Claim_only_validation_does_not_apply_unambiguous_delimiter_repair()
    {
        var lesson = Lesson();
        const string text = "Use $x` before $y$.";
        var block = lesson.Blocks[0] with
        {
            Text = text,
            Payload = JsonSerializer.SerializeToElement(new { body = text })
        };
        lesson = lesson with { Blocks = [block], Body = text, SourceManifest = null, SourceCoverageManifestHash = "" };
        var provider = new Provider("{}");
        var validator = new AcademicAutoValidator(provider, new());

        var result = (await validator.ValidateAsync([lesson], CancellationToken.None, claimOnly: true))[0];

        Assert.Equal(text, result.Blocks[0].Text);
        Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].Payload.GetRawText());
        Assert.Null(result.Blocks[0].EditedText);
        Assert.Null(result.Blocks[0].OriginalPayload);
        Assert.Empty(result.AutomaticValidationActions);
        Assert.Contains(LessonQuality.Review(result).Issues, i => i.BlockId == block.Id && i.Code == "LATEX");
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task Claim_only_validation_does_not_repair_an_incorrect_claim()
    {
        var lesson = Lesson();
        var original = lesson.Blocks[0] with
        {
            Text = "The treaty was signed in 1920.",
            Payload = JsonSerializer.SerializeToElement(new { body = "The treaty was signed in 1920." })
        };
        lesson = lesson with { Blocks = [original] };
        var provider = new SequenceProvider(ProviderReply(Verdict(lesson, "contradicted", "SOURCE_PARAPHRASED")));
        var generator = new LocalRepairProvider();
        const string keyName = "TPAI_UNIT_FIXTURE_CLAIM_ONLY_NO_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync(
                [lesson], CancellationToken.None, generator, verifyCoverage: false, claimOnly: true))[0];

            Assert.Single(provider.Requests);
            Assert.Equal("INCORRECT", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Equal(0, generator.Repairs);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(original.Text, result.Blocks[0].Text);
            Assert.Equal(original.Payload.GetRawText(), result.Blocks[0].Payload.GetRawText());
            Assert.Null(result.Blocks[0].EditedText);
            Assert.Null(result.Blocks[0].OriginalPayload);
            Assert.Empty(result.AutomaticValidationActions);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Coverage_only_and_claim_only_cannot_be_combined()
    {
        var (lesson, _, _, _) = CoverageFixture();
        var validator = new AcademicAutoValidator(new SequenceProvider(ProviderReply(
            new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "x", []))),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = "TPAI_UNUSED" });
        await Assert.ThrowsAsync<AcademicValidationException>(
            () => validator.ValidateAsync([lesson], CancellationToken.None, coverageOnly: true, claimOnly: true));
    }

    [Fact]
    public async Task Coverage_verifier_packs_candidates_within_budget_instead_of_dropping_the_request()
    {
        var template = Lesson();
        const string obligation = "Bài A: Cho y = 2x². Tính y khi x = -2, 0, 2.";
        var manifest = SourceCoverageManifest.BuildFromPages([obligation], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var largeBody = string.Concat(Enumerable.Repeat("Nội dung dài không liên quan để kiểm tra ngân sách. ", 260));
        var largeBlocks = Enumerable.Range(0, 5).Select(i => template.Blocks[0] with
        {
            Id = "large-" + i,
            Text = largeBody,
            Payload = JsonSerializer.SerializeToElement(new { body = largeBody })
        }).ToArray();
        var matching = template.Blocks[0] with
        {
            Id = "match",
            Text = obligation + " Đáp án: y = 8, 0, 8.",
            Payload = JsonSerializer.SerializeToElement(new { body = obligation + " Đáp án: y = 8, 0, 8." })
        };
        var lesson = template with
        {
            Blocks = [.. largeBlocks, matching],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "The matching block teaches the obligation.", [new(item.ItemId, 1, item.RawText)])
        { BlockIds = ["page/match"] };
        lesson = lesson with
        {
            ClaimEvidence = BlueprintBook.ClaimsForReview(lesson).Select(claim =>
                AcademicAutoValidator.Apply(lesson, claim, lesson.Blocks.Single(b => b.Id == claim.BlockId),
                    new("supported", "SOURCE_DERIVED", "Verified block.", [new(item.ItemId, 1, item.RawText)]), "fixture")).ToArray()
        };
        var provider = new SequenceProvider(ProviderReply(supported));
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_PACK_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None))[0];
            Assert.Single(provider.Requests);
            Assert.Contains("page/match", provider.Requests[0], StringComparison.Ordinal);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Evaluate([result]).Items).State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Equation_metadata_items_do_not_starve_exercise_coverage_repair()
    {
        var template = Lesson();
        const string eqMeta = "Phạm vi kiểm thử: y = ax². Trường THPT Nguyễn Thị Minh Khai.";
        const string eqDef = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol.";
        const string exercise = "Bài A — Hàm số: Cho y = 2x². Tính y khi x = -2, 0, 2.";
        var manifest = SourceCoverageManifest.BuildFromPages([eqMeta, eqDef, exercise], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        Assert.Equal("EQUATION", manifest.Items[0].ContentType);
        Assert.Equal("EQUATION", manifest.Items[1].ContentType);
        Assert.Equal("EXERCISE", manifest.Items[2].ContentType);
        var text = eqMeta + "\n" + eqDef + "\n" + exercise;
        var block = template.Blocks[0] with { Text = text, Payload = JsonSerializer.SerializeToElement(new { body = text }) };
        var lesson = template with { Blocks = [block], Body = text, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), block,
            new("supported", "SOURCE_DERIVED", "Original block verified.", [new(manifest.Items[2].ItemId, 3, exercise)]), "fixture");
        lesson = lesson with { ClaimEvidence = [claim] };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED", "Needs solution steps.",
            [new(manifest.Items[2].ItemId, 3, exercise)]) { BlockIds = ["page/b1"] };
        var claimSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Repaired block verified.", [new(manifest.Items[2].ItemId, 3, exercise)]);
        var covered = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Complete exercise taught.", [new(manifest.Items[2].ItemId, 3, exercise)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(claimSupported), ProviderReply(covered));
        var generator = new CoverageRepairProvider(text + " Đáp án: y = 8, 0, 8.");
        const string keyName = "TPAI_UNIT_FIXTURE_OBLIGATION_FILTER_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Contains("EXERCISE", generator.Reason, StringComparison.Ordinal);
            Assert.Equal(SourceCoverageManifest.Covered,
                result.SourceManifest!.Evaluate([result]).Items.Single(i => i.ItemId == manifest.Items[2].ItemId).State);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Partial_claim_recognizes_vietnamese_khac_zero_condition_in_source_evidence()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là một parabol.";
        const string before = "Đồ thị y = ax² là một parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung không nêu điều kiện a ≠ 0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var supported = partial with { Outcome = "supported", Rationale = "The corrected block is supported." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_VI_KHAC_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Contains("a!=0", generator.Reason, StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Retrieval_strips_vietnamese_trang_prefix_on_producer_anchor()
    {
        var l = Lesson();
        const string source = "Bài C — Bài toán thực tế: Một điểm tham quan bán 2 vé người lớn được 210.000 đồng.";
        var template = l.SourceManifest!.Items[0];
        var decoys = Enumerable.Range(0, 9).Select(i => template with
        {
            ItemId = "decoy-" + i, PdfPage = 1, RawText = "alpha beta gamma competing source " + i,
            ContentHash = AcademicAutoValidator.Hash("decoy-" + i)
        });
        var target = template with
        {
            ItemId = "exercise-c", PdfPage = 6, RawText = source + "\nĐáp án kèm lập luận",
            ContentHash = AcademicAutoValidator.Hash(source)
        };
        var manifest = new SourceCoverageManifest { SourceHash = l.Hash, SourceId = l.SourceId.ToString("D"),
            BookId = l.Book, Items = [.. decoys, target] }.Seal();
        var anchor = JsonSerializer.SerializeToElement(new
        {
            item_id = "producer-c", pdf_page = 6, snippet = "[Trang 6 EXERCISE C] " + source
        });
        var block = l.Blocks[0] with { Text = "alpha beta gamma paraphrase", SourceAnchors = [anchor] };
        l = l with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var provider = new Provider("{}");
        const string keyName = "TPAI_UNIT_FIXTURE_TRANG_ANCHOR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            await validator.ValidateAsync([l], CancellationToken.None, verifyCoverage: false);
            Assert.Contains("exercise-c", provider.LastBody, StringComparison.Ordinal);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Rejected_localized_candidate_skips_candidate_coverage_and_records_actionable_rationale()
    {
        var template = Lesson();
        const string source = "Ví dụ: Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol.";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with
        {
            Blocks = [block], Body = before, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash,
            Coverage = [new CoverageItem(1, "Parabol", source, "NEEDS_REVIEW", ["page/b1"])]
        };
        var initialPartial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung thiếu điều kiện a ≠ 0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var rejectedPartial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Đã bổ sung a ≠ 0 nhưng còn câu tham chiếu hình minh họa chưa có bằng chứng.", [new(item.ItemId, 1, source)]);
        var coverageReply = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Original block is still partial.", [new(item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(
            ProviderReply(initialPartial),
            ProviderReply(rejectedPartial),
            ProviderReply(coverageReply));
        var generator = new CandidateRecoveryProvider("Với a ≠ 0, " + before);
        const string keyName = "TPAI_UNIT_FIXTURE_ORDERING_DIAG_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Proposals);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(before, result.Blocks[0].Text);
            Assert.Equal(2, provider.Requests.Count);
            Assert.DoesNotContain(provider.Requests, body => body.Contains("instructional_coverage", StringComparison.Ordinal));
            var diagnostic = Assert.Single(result.AutomaticValidationDiagnostics);
            Assert.Contains("stage=candidate_claim_revalidation", diagnostic, StringComparison.Ordinal);
            Assert.Contains("classification=insufficient_evidence", diagnostic, StringComparison.Ordinal);
            Assert.Contains("outcome=partial", diagnostic, StringComparison.Ordinal);
            Assert.Contains("op=", diagnostic, StringComparison.Ordinal);
            Assert.Contains("hình minh họa", diagnostic, StringComparison.Ordinal);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Accepted_localized_candidate_still_revalidates_dependent_coverage_before_commit()
    {
        var template = Lesson();
        const string source = "Ví dụ: Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol.";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with
        {
            Blocks = [block], Body = before, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash,
            Coverage = [new CoverageItem(1, "Parabol", source, "COVERED", ["page/b1"])]
        };
        var oldCov = new MachineCoverageVerification(lesson.SourceId, lesson.Hash,
            MachineCoverageVerification.Bind(source, [lesson], ["page/b1"]), ["page/b1"],
            AcademicAutoValidator.Version + "/fixture", "Old binding.", DateTime.UtcNow);
        manifest.Items = [item with { MachineVerification = oldCov }];
        lesson = lesson with { Coverage = [lesson.Coverage[0] with { MachineVerification = oldCov }] };

        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nội dung thiếu điều kiện a ≠ 0 cho đồ thị parabol.", [new(item.ItemId, 1, source)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Corrected block is completely supported.", [new(item.ItemId, 1, source)]);
        var covSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Dependent coverage revalidated.", [new(item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(
            ProviderReply(partial),
            ProviderReply(supported),
            ProviderReply(covSupported),
            ProviderReply(covSupported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_ACCEPTED_DEP_COV_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(4, provider.Requests.Count);
            Assert.Equal(2, provider.Requests.Count(body => body.Contains("instructional_coverage", StringComparison.Ordinal)));
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.True(Assert.Single(result.SourceManifest!.Items).MachineVerification!.Valid(source, [result]));
            Assert.True(Assert.Single(result.Coverage).MachineVerification!.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Anaphoric_omitted_condition_triggers_localized_repair_when_source_backed()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là một parabol có đỉnh tại O(0;0).";
        const string before = "Đồ thị của hàm số y = ax² có dạng parabol đỉnh O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nguồn nêu rõ điều kiện a khác 0 cho đồ thị là parabol có đỉnh O; thẻ bỏ điều kiện này nên phát biểu chưa đúng tổng quát khi a=0.",
            [new(item.ItemId, 1, source)]);
        var supported = partial with { Outcome = "supported", Rationale = "The corrected card is supported." };
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_ANAPHORIC_COND_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Contains("a!=0", generator.Reason, StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Retrieval_includes_same_page_figure_caption_matching_block_text()
    {
        var l = Lesson();
        var template = l.SourceManifest!.Items[0];
        var decoys = Enumerable.Range(0, 8).Select(i => template with
        {
            ItemId = "decoy-" + i, PdfPage = 1, RawText = "alpha beta gamma competing source " + i,
            ContentHash = AcademicAutoValidator.Hash("decoy-" + i)
        });
        var example = template with
        {
            ItemId = "ex-1", PdfPage = 3, ContentType = "EXAMPLE",
            RawText = "Ví dụ 1: Lập bảng giá trị hàm số parabol.",
            ContentHash = AcademicAutoValidator.Hash("ex-1")
        };
        var figure = template with
        {
            ItemId = "fig-1", PdfPage = 3, ContentType = "FIGURE",
            RawText = "Hình 1. Đồ thị minh họa được tự vẽ từ công thức, không phải hình chụp đề thi.",
            ContentHash = AcademicAutoValidator.Hash("fig-1")
        };
        var manifest = new SourceCoverageManifest { SourceHash = l.Hash, SourceId = l.SourceId.ToString("D"),
            BookId = l.Book, Items = [.. decoys, example, figure] }.Seal();
        var anchor = JsonSerializer.SerializeToElement(new { item_id = "p-ex", pdf_page = 3, snippet = example.RawText });
        var block = l.Blocks[0] with
        {
            Text = "alpha beta gamma. Đồ thị minh họa được tự vẽ từ công thức.",
            SourceAnchors = [anchor]
        };
        l = l with { Blocks = [block], SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var provider = new Provider("{}");
        const string keyName = "TPAI_UNIT_FIXTURE_FIG_RETRIEVE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            await validator.ValidateAsync([l], CancellationToken.None, verifyCoverage: false);
            Assert.Contains("fig-1", provider.LastBody, StringComparison.Ordinal);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Theory]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "Với a ≠ 0, đồ thị là một parabol có đỉnh tại O(0;0).", true)]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "Khi a ≠ 0 thì đồ thị là một parabol có đỉnh tại O(0;0).", true)]
    [InlineData("Đoạn thẳng AB có độ dài 5.", "Với giả thiết, đoạn thẳng AB có độ dài 5.", true)]
    [InlineData("Thẻ 1 front\nĐồ thị là một parabol có đỉnh tại O(0;0).\nThẻ 2", "Thẻ 1 front\nVới a ≠ 0, đồ thị là một parabol có đỉnh tại O(0;0).\nThẻ 2", true)]
    [InlineData("A là điểm thuộc đồ thị.", "Với x = 0, a là điểm thuộc đồ thị.", false)]
    [InlineData("O(0;0) là đỉnh của parabol.", "Với a ≠ 0, o(0;0) là đỉnh của parabol.", false)]
    [InlineData("Ox là trục hoành.", "Trong mặt phẳng, ox là trục hoành.", false)]
    [InlineData("AB song song CD.", "Nếu có, ab song song CD.", false)]
    [InlineData("Delta > 0 nên có hai nghiệm.", "Khi đó, delta > 0 nên có hai nghiệm.", false)]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "Với a ≠ 0, đồ thị là một parabol có đỉnh tại o(0;0).", false)]
    [InlineData("Đồ thị y = ax² là parabol.", "Với A ≠ 0, đồ thị y = Ax² là parabol.", false)]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "đồ thị là một parabol có đỉnh tại O(0;0).", false)]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "Với a ≠ 0, đồ thị có đỉnh tại O(0;0).", false)]
    [InlineData("Đồ thị là một parabol có đỉnh tại O(0;0).", "abđồ thị là một parabol có đỉnh tại O(0;0).", false)]
    public void PreservesText_allows_only_sentence_initial_prose_lowercasing_after_inserted_prefix(
        string original, string updated, bool expected)
    {
        Assert.Equal(expected, AcademicAutoValidator.PreservesText(original, updated));
    }

    [Fact]
    public async Task Flashcard_sentence_initial_lowercasing_preserves_other_cards_and_still_requires_verifier_acceptance()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là một parabol có đỉnh tại O(0;0).";
        var originalPayload = JsonSerializer.SerializeToElement(new
        {
            cards = new[]
            {
                new { front = "F1", back = "Thay x = m vào công thức.", hint = "H1" },
                new { front = "F2", back = "Đồ thị là một parabol có đỉnh tại O(0;0).", hint = "H2" },
            },
            bridge_text = "Ôn lại các ý chính."
        });
        var candidatePayload = JsonSerializer.SerializeToElement(new
        {
            cards = new[]
            {
                new { front = "F1", back = "Thay x = m vào công thức.", hint = "H1" },
                new { front = "F2", back = "Với a ≠ 0, đồ thị là một parabol có đỉnh tại O(0;0).", hint = "H2" },
            },
            bridge_text = "Ôn lại các ý chính."
        });
        Assert.True(AcademicAutoValidator.PreservesContent(originalPayload, candidatePayload));

        const string originalText = "F1\nThay x = m vào công thức.\nF2\nĐồ thị là một parabol có đỉnh tại O(0;0).";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Type = "flash_cards", Text = originalText, Payload = originalPayload };
        var lesson = template with { Blocks = [block], Body = originalText, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Nguồn nêu điều kiện a khác 0 cho parabol; thẻ bỏ điều kiện này.", [new(item.ItemId, 1, source)]);
        var stillPartial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Ứng viên vẫn còn điểm chưa đủ bằng chứng.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(stillPartial));
        var generator = new CandidateBlockRecoveryProvider(candidatePayload);
        const string keyName = "TPAI_UNIT_FIXTURE_FLASHCARD_CASE_REJECT_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var rejected = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Proposals);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(originalText, rejected.Blocks[0].Text);
            Assert.Equal("INCONCLUSIVE", Assert.Single(rejected.ClaimEvidence).MachineResult);
            Assert.Contains(rejected.AutomaticValidationDiagnostics,
                d => d.Contains("stage=candidate_claim_revalidation", StringComparison.Ordinal));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Internal_book_context_distinguishes_roles_binds_dependencies_and_invalidates_on_change_or_reorder()
    {
        var template = Lesson();
        const string source = "Phương trình bậc hai ax² + bx + c = 0 (a ≠ 0) có Δ = b² - 4ac.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var figure = new LessonBlock("fig_1", "figure", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                render_type = "mermaid",
                chart_type = "flowchart",
                description = "Sơ đồ xét dấu Δ",
                code = new { language = "mermaid", content = "flowchart TD\nA[a≠0?] --> B[Δ=b²-4ac]" }
            }),
            [], "Sơ đồ xét dấu Δ", null);
        var section = new LessonBlock("sec_1", "section", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                format = "section",
                intro = "Δ = b² - 4ac.",
                bridge_text = "Sơ đồ vừa hệ thống hóa quy trình tính Δ."
            }),
            [], "Δ = b² - 4ac.", null);
        var lesson = template with
        {
            Blocks = [figure, section],
            Body = section.Text,
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var figClaim = AcademicAutoValidator.Apply(lesson,
            BlueprintBook.ClaimsForReview(lesson).Single(c => c.BlockId == figure.Id),
            figure, new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED", "Figure ok.", [new(item.ItemId, 1, source)]), "fixture");
        lesson = lesson with { ClaimEvidence = [figClaim] };
        var expectedRef = $"{lesson.Page}/{figure.Id}";
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Toán học đúng; tham chiếu sơ đồ nội bộ khớp khối fig_1 đứng trước.", [new(item.ItemId, 1, source)])
        {
            InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef(expectedRef)]
        };
        var provider = new SequenceProvider(ProviderReply(supported));
        const string keyName = "TPAI_UNIT_FIXTURE_INTERNAL_CTX_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var validated = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            var req = Assert.Single(provider.Requests);
            Assert.Contains("PDF_SOURCE", req, StringComparison.Ordinal);
            Assert.Contains("INTERNAL_BOOK_BLOCK", req, StringComparison.Ordinal);
            Assert.Contains("not an original PDF figure", req, StringComparison.Ordinal);

            var secClaim = validated.ClaimEvidence.Single(c => c.BlockId == section.Id);
            Assert.Equal("VERIFIED", secClaim.MachineResult);
            Assert.Contains(secClaim.EvidencePointers, p => p.Kind == "PDF_PAGE" && p.PdfPage == 1);
            Assert.Contains(secClaim.EvidencePointers, p => p.Kind == "INTERNAL_BOOK_BLOCK" && p.Reference == expectedRef && p.PdfPage is null);
            Assert.True(AcademicAutoValidator.ValidRecord(secClaim));
            Assert.True(AcademicAutoValidator.BoundTo(validated, section, secClaim));

            // Editing the referenced figure invalidates the bound verdict.
            var editedFigure = figure with
            {
                Payload = JsonSerializer.SerializeToElement(new
                {
                    render_type = "mermaid",
                    chart_type = "flowchart",
                    description = "Sơ đồ đã sửa",
                    code = new { language = "mermaid", content = "flowchart TD\nA[a=0?] --> B[Δ=b²+4ac]" }
                })
            };
            var editedLesson = validated with { Blocks = [editedFigure, section] };
            Assert.False(AcademicAutoValidator.BoundTo(editedLesson, section, secClaim));

            // Reordering blocks invalidates the bound verdict even when content is unchanged.
            var reorderedLesson = validated with { Blocks = [section, figure] };
            Assert.False(AcademicAutoValidator.BoundTo(reorderedLesson, section, secClaim));

            // Removing the referenced block invalidates the bound verdict.
            var removedLesson = validated with { Blocks = [section] };
            Assert.False(AcademicAutoValidator.BoundTo(removedLesson, section, secClaim));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Internal_book_context_cannot_substitute_for_pdf_source_or_accept_unknown_reference()
    {
        var template = Lesson();
        var item = template.SourceManifest!.Items[0];
        var figure = new LessonBlock("fig_1", "figure", "ready", "",
            JsonSerializer.SerializeToElement(new { chart_type = "flowchart", description = "Sơ đồ" }),
            [], "Sơ đồ", null);
        var section = new LessonBlock("sec_1", "section", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Test", bridge_text = "Từ sơ đồ..." }),
            [], "Test", null);
        var lesson = template with { Blocks = [figure, section] };
        var claim = BlueprintBook.ClaimsForReview(lesson).Single(c => c.BlockId == section.Id);
        var internalCtx = AcademicAutoValidator.BuildInternalBookContext(lesson, 1, section);
        Assert.Contains(internalCtx, e => e.BlockId == figure.Id);

        // Internal-only verdict (empty PDF_SOURCE evidence) is rejected.
        var noPdfVerdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "Internal only.", [])
        {
            InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef($"{lesson.Page}/{figure.Id}")]
        };
        Assert.Throws<AcademicValidationException>(() =>
            AcademicAutoValidator.ApplyWithInternalContext(lesson, claim, section, noPdfVerdict, "fixture", internalCtx));

        // Unknown / nonexistent internal reference is rejected.
        var bogusRefVerdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "Missing ref.",
            [new(item.ItemId, item.PdfPage, item.RawText)])
        {
            InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef($"{lesson.Page}/blk_missing")]
        };
        Assert.Throws<AcademicValidationException>(() =>
            AcademicAutoValidator.ApplyWithInternalContext(lesson, claim, section, bogusRefVerdict, "fixture", internalCtx));

        // Unenumerated internal evidence on supported verdict fails closed by binding supplied internal context.
        var omittedRefVerdict = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "Uses bridge context.",
            [new(item.ItemId, item.PdfPage, item.RawText)]);
        var applied = AcademicAutoValidator.ApplyWithInternalContext(lesson, claim, section, omittedRefVerdict, "fixture", internalCtx);
        Assert.True(AcademicAutoValidator.ValidRecord(applied));
        Assert.True(AcademicAutoValidator.BoundTo(lesson, section, applied));
        Assert.Contains(applied.EvidencePointers, p => p.Kind == "INTERNAL_BOOK_BLOCK" && p.BlockId == figure.Id);
    }

    [Fact]
    public async Task Internal_book_context_reports_real_order_preserves_rejection_and_reuses_unchanged_verdict()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var exBlock = new LessonBlock("sec_ex", "section", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "**Bài A.** Cho y=2x²." }),
            [], "**Bài A.** Cho y=2x².", null);
        var fcBlock = new LessonBlock("fc_1", "flash_cards", "ready", "",
            JsonSerializer.SerializeToElement(new { cards = new[] { new { front = "F1", back = "B1", hint = "H1" } } }),
            [], "F1\nB1", null);
        var tailBlock = new LessonBlock("txt_tail", "text", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                body = "Với a ≠ 0, đồ thị y = ax² là parabol.",
                bridge_text = "Sau khi ôn qua thẻ ghi nhớ, áp dụng vào bài tập A."
            }),
            [], "Với a ≠ 0, đồ thị y = ax² là parabol.", null);
        var lesson = template with
        {
            Blocks = [exBlock, fcBlock, tailBlock],
            Body = tailBlock.Text,
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        var preVerified = BlueprintBook.ClaimsForReview(lesson)
            .Where(c => c.BlockId != "txt_tail")
            .Select(c => AcademicAutoValidator.Apply(lesson, c,
                lesson.Blocks.Single(b => b.Id == c.BlockId),
                new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED", "Already verified.", [new(item.ItemId, 1, source)]),
                "fixture"))
            .ToArray();
        lesson = lesson with { ClaimEvidence = preVerified };

        var ctx = AcademicAutoValidator.BuildInternalBookContext(lesson, 2, tailBlock);
        Assert.Contains(ctx, e => e.BlockId == "fc_1" && e.LessonBlockIndex == 1 && e.Relation == "preceding");
        Assert.Contains(ctx, e => e.BlockId == "sec_ex" && e.LessonBlockIndex == 0 && e.Relation == "same_lesson_exercise_ref");

        var wrongMathOrOrder = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Sơ đồ có công thức sai hoặc thứ tự bài tập A đứng trước khối cuối.", [new(item.ItemId, 1, source)])
        {
            InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef($"{lesson.Page}/sec_ex")]
        };
        var provider = new SequenceProvider(ProviderReply(wrongMathOrOrder));
        const string keyName = "TPAI_UNIT_FIXTURE_INTERNAL_REUSE_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var first = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: false))[0];
            Assert.Equal("INCONCLUSIVE", first.ClaimEvidence.Single(c => c.BlockId == "txt_tail").MachineResult);
            Assert.Single(provider.Requests);

            // Unchanged context reuses the bound partial without re-calling verifier.
            var resumed = JsonSerializer.Deserialize<BlueprintLesson>(JsonSerializer.Serialize(first))!;
            await validator.ValidateAsync([resumed], CancellationToken.None, verifyCoverage: false);
            Assert.Single(provider.Requests);

            // Changing the referenced exercise block invalidates ClaimContext and forces a fresh verifier call.
            var changedEx = exBlock with { Text = "**Bài A.** Cho y=3x².", Payload = JsonSerializer.SerializeToElement(new { body = "**Bài A.** Cho y=3x²." }) };
            var provider2 = new SequenceProvider(ProviderReply(wrongMathOrOrder));
            var validator2 = new AcademicAutoValidator(provider2,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var updatedLesson = resumed with { Blocks = [changedEx, fcBlock, tailBlock] };
            var refreshedEx = AcademicAutoValidator.Apply(updatedLesson,
                BlueprintBook.ClaimsForReview(updatedLesson).Single(c => c.BlockId == "sec_ex"),
                changedEx,
                new AcademicAutoValidator.Verdict("supported", "SOURCE_PARAPHRASED", "Reverified exercise.", [new(item.ItemId, 1, source)]),
                "fixture");
            updatedLesson = updatedLesson with
            {
                ClaimEvidence = updatedLesson.ClaimEvidence.Select(c => c.BlockId == "sec_ex" ? refreshedEx : c).ToArray()
            };
            await validator2.ValidateAsync([updatedLesson], CancellationToken.None, verifyCoverage: false);
            Assert.Single(provider2.Requests);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Localized_candidate_revalidates_invalidated_internal_book_block_sibling_instead_of_not_run()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol đỉnh O(0;0).";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var b1 = template.Blocks[0] with { Id = "b1", Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var b2 = new LessonBlock("b2", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Ôn lại đồ thị parabol.", bridge_text = "Tiếp nối khối trước." }),
            [], "Ôn lại đồ thị parabol.", null);
        var lesson = template with
        {
            Blocks = [b1, b2], Body = before + "\n" + b2.Text,
            SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash
        };
        var b1Ref = $"{lesson.Page}/b1";
        var b1Partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Thiếu điều kiện a ≠ 0 cho parabol.", [new(item.ItemId, 1, source)]);
        var b2Partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Cần kiểm tra lại bridge_text sau khi khối trước đổi.", [new(item.ItemId, 1, source)])
        { InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef(b1Ref)] };
        var b1Supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đã bổ sung a ≠ 0.", [new(item.ItemId, 1, source)]);
        var b2Supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đã kiểm tra lại với khối trước mới.", [new(item.ItemId, 1, source)])
        { InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef(b1Ref)] };

        var provider = new SequenceProvider(
            ProviderReply(b1Partial), ProviderReply(b2Partial),
            ProviderReply(b1Supported), ProviderReply(b2Supported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_INTERNAL_SIBLING_REVAL_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Commits);
            Assert.Equal(4, provider.Requests.Count);
            var claim1 = result.ClaimEvidence.Single(c => c.BlockId == "b1");
            var claim2 = result.ClaimEvidence.Single(c => c.BlockId == "b2");
            Assert.Equal("VERIFIED", claim1.MachineResult);
            Assert.Equal("VERIFIED", claim2.MachineResult);
            Assert.NotEqual("NOT_RUN", claim2.MachineResult);
            Assert.True(AcademicAutoValidator.BoundTo(result, result.Blocks.Single(b => b.Id == "b2"), claim2));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Localized_candidate_rejected_when_previously_verified_internal_dependent_becomes_incorrect()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol đỉnh O(0;0).";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var b1 = template.Blocks[0] with { Id = "b1", Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var b2 = new LessonBlock("b2", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { body = "Ôn lại đồ thị parabol.", bridge_text = "Tiếp nối khối trước." }),
            [], "Ôn lại đồ thị parabol.", null);
        var lesson = template with
        {
            Blocks = [b1, b2], Body = before + "\n" + b2.Text,
            SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash
        };
        var b1Ref = $"{lesson.Page}/b1";
        var internalCtx = AcademicAutoValidator.BuildInternalBookContext(lesson, 1, b2);
        var b2Verified = AcademicAutoValidator.ApplyWithInternalContext(
            lesson,
            BlueprintBook.ClaimsForReview(lesson).Single(c => c.BlockId == "b2"),
            b2,
            new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED", "Hợp lệ trước sửa.", [new(item.ItemId, 1, source)])
            { InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef(b1Ref)] },
            "fixture", internalCtx);
        lesson = lesson with { ClaimEvidence = [b2Verified] };

        var b1Partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Thiếu điều kiện a ≠ 0 cho parabol.", [new(item.ItemId, 1, source)]);
        var b1Supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đã bổ sung a ≠ 0.", [new(item.ItemId, 1, source)]);
        var b2Contradicted = new AcademicAutoValidator.Verdict("contradicted", "SOURCE_DERIVED",
            "Mâu thuẫn với nội dung đã sửa của khối trước.", [new(item.ItemId, 1, source)])
        { InternalEvidence = [new AcademicAutoValidator.InternalEvidenceRef(b1Ref)] };

        var provider = new SequenceProvider(
            ProviderReply(b1Partial), ProviderReply(b1Supported), ProviderReply(b2Contradicted));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_INTERNAL_SIBLING_REJECT_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(0, generator.Commits);
            Assert.Equal(before, result.Blocks.Single(b => b.Id == "b1").Text);
            Assert.Contains(result.AutomaticValidationDiagnostics,
                d => d.Contains("stage=dependent_claim_revalidation", StringComparison.Ordinal));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Accepted_localized_candidate_skips_unverified_unrelated_coverage_targets_during_candidate_pass()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol đỉnh O(0;0).";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Id = "b1", Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with
        {
            Blocks = [block], Body = before, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash,
            Coverage = [new CoverageItem(1, "Parabol", source, "NEEDS_REVIEW", ["page/b1"])]
        };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Thiếu điều kiện a ≠ 0 cho parabol.", [new(item.ItemId, 1, source)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đã bổ sung a ≠ 0.", [new(item.ItemId, 1, source)]);
        var covSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đủ độ phủ trên bản chính thức.", [new(item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(
            ProviderReply(partial), ProviderReply(supported), ProviderReply(covSupported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_SKIP_UNVERIFIED_COV_CAND_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Commits);
            Assert.Equal(3, provider.Requests.Count);
            Assert.Equal(1, provider.Requests.Count(body => body.Contains("instructional_coverage", StringComparison.Ordinal)));
            Assert.True(Assert.Single(result.Coverage).MachineVerification!.Valid(source, [result]));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Authoritative_coverage_pass_clears_stale_coverage_page_diagnostic_when_resolved()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol đỉnh O(0;0).";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var block = template.Blocks[0] with { Id = "b1", Text = source, Payload = JsonSerializer.SerializeToElement(new { body = source }) };
        var lesson = template with
        {
            Blocks = [block], Body = source, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash,
            Coverage = [new CoverageItem(1, "Parabol", source, "NEEDS_REVIEW", ["page/b1"])],
            AutomaticValidationDiagnostics = ["coverage page 1: verifier unavailable or invalid result (coverage verifier supporting blocks invalid)"]
        };
        var verified = AcademicAutoValidator.Apply(lesson,
            BlueprintBook.ClaimsForReview(lesson).Single(c => c.BlockId == "b1"),
            block, new AcademicAutoValidator.Verdict("supported", "SOURCE_EXACT", "Exact match.", [new(item.ItemId, 1, source)]), "fixture");
        lesson = lesson with { ClaimEvidence = [verified] };
        var covSupported = new AcademicAutoValidator.Verdict("supported", "SOURCE_EXACT",
            "Đã phủ đầy đủ.", [new(item.ItemId, 1, source)]) { BlockIds = ["page/b1"] };
        var provider = new SequenceProvider(ProviderReply(covSupported));
        const string keyName = "TPAI_UNIT_FIXTURE_CLEAR_STALE_COV_DIAG_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: true))[0];
            Assert.True(Assert.Single(result.Coverage).MachineVerification!.Valid(source, [result]));
            Assert.Empty(result.AutomaticValidationDiagnostics);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public void Units_regex_ignores_thousand_separator_amounts_and_flags_foreign_script()
    {
        var okLesson = Lesson();
        const string validText = "Đặt x, y tính bằng nghìn đồng. Lần mua hết 55.000 đồng, tức 55 nghìn đồng; giá bút là 5.000 đồng.";
        var okBlock = okLesson.Blocks[0] with { Text = validText, Payload = JsonSerializer.SerializeToElement(new { body = validText }) };
        var okReport = LessonQuality.Check(validText, [okBlock], math: true);
        Assert.DoesNotContain(okReport.Issues, i => i.Code == "UNITS");
        Assert.DoesNotContain(okReport.Issues, i => i.Code == "FOREIGN_SCRIPT");

        const string badUnits = "Đặt x, y tính bằng nghìn đồng. Giá một cây bút là 15 đồng.";
        var badUnitBlock = okLesson.Blocks[0] with { Text = badUnits, Payload = JsonSerializer.SerializeToElement(new { body = badUnits }) };
        Assert.Contains(LessonQuality.Check(badUnits, [badUnitBlock], math: true).Issues, i => i.Code == "UNITS");

        const string foreign = "Thay x = 2 được y = 2. તેથી giá trị là 2.";
        var foreignBlock = okLesson.Blocks[0] with { Text = foreign, Payload = JsonSerializer.SerializeToElement(new { body = foreign }) };
        Assert.Contains(LessonQuality.Check(foreign, [foreignBlock], math: true).Issues, i => i.Code == "FOREIGN_SCRIPT" && i.Severity == "REVIEW");
    }

    [Fact]
    public void Preserves_quiz_and_bridge_guards_enforce_narrow_edits_only()
    {
        var origQuiz = new LessonBlock("q1", "quiz", "ready", "",
            JsonSerializer.SerializeToElement(new
            {
                bridge_text = "Bridge gốc.",
                questions = new object[]
                {
                    new { question_id = "id1", question_instance_id = "qi1", question = "Tính?", options = new { A = "1", B = "2" }, correct_answer = "A", explanation = "Giải thích 1." },
                    new { question_id = "id2", question_instance_id = "qi2", question = "Tính 76/9?", options = new { }, correct_answer = "76/9", explanation = "Kết quả là 76/9. b=f" }
                }
            }), [], "", null);
        var cleanQuiz = origQuiz with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                bridge_text = "Bridge gốc.",
                questions = new object[]
                {
                    new { question_id = "id1", question_instance_id = "qi1", question = "Tính?", options = new { A = "1", B = "2" }, correct_answer = "A", explanation = "Giải thích 1." },
                    new { question_id = "id2", question_instance_id = "qi2", question = "Tính 76/9?", options = new { }, correct_answer = "76/9", explanation = "Kết quả là 76/9." }
                }
            })
        };
        var wrongAnsQuiz = origQuiz with
        {
            Payload = JsonSerializer.SerializeToElement(new
            {
                bridge_text = "Bridge gốc.",
                questions = new object[]
                {
                    new { question_id = "id1", question_instance_id = "qi1", question = "Tính?", options = new { A = "1", B = "2" }, correct_answer = "B", explanation = "Giải thích 1." },
                    new { question_id = "id2", question_instance_id = "qi2", question = "Tính 76/9?", options = new { }, correct_answer = "76/9", explanation = "Kết quả là 76/9." }
                }
            })
        };
        Assert.True(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, cleanQuiz, "b=f"));
        Assert.False(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, wrongAnsQuiz, "b=f"));
        Assert.False(AcademicAutoValidator.PreservesQuizRemovingExplanationArtifact(origQuiz, origQuiz, "b=f"));

        var origText = new LessonBlock("t1", "text", "ready", "",
            JsonSerializer.SerializeToElement(new { format = "markdown", body = "Nội dung toán học đúng.", bridge_text = "Bridge cũ sai." }),
            [], "Nội dung toán học đúng.", null);
        var goodBridge = origText with
        {
            Payload = JsonSerializer.SerializeToElement(new { format = "markdown", body = "Nội dung toán học đúng.", bridge_text = "Bài A nằm ở bài ôn tập." })
        };
        var alteredBody = origText with
        {
            Payload = JsonSerializer.SerializeToElement(new { format = "markdown", body = "Đã bị sửa.", bridge_text = "Bài A nằm ở bài ôn tập." })
        };
        Assert.True(AcademicAutoValidator.PreservesBodyWithBridgeEdit(origText, goodBridge));
        Assert.False(AcademicAutoValidator.PreservesBodyWithBridgeEdit(origText, alteredBody));
        Assert.False(AcademicAutoValidator.PreservesBodyWithBridgeEdit(origText, origText));
    }

    [Fact]
    public async Task Localized_quiz_artifact_repair_fixes_verified_foreign_script_and_partial_stray_token()
    {
        var template = Lesson();
        const string source = "Với phương trình 3x² - 10x + 2 = 0, (x₁ - x₂)² = 76/9.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var origPayload = JsonSerializer.SerializeToElement(new
        {
            questions = new[]
            {
                new { question_id = "q1", question_instance_id = "qi1", question = "Tính (x₁-x₂)².", question_type = "short_answer",
                    options = new { }, correct_answer = "76/9", explanation = "Kết quả là 76/9. b=f" }
            }
        });
        var fixedPayload = JsonSerializer.SerializeToElement(new
        {
            questions = new[]
            {
                new { question_id = "q1", question_instance_id = "qi1", question = "Tính (x₁-x₂)².", question_type = "short_answer",
                    options = new { }, correct_answer = "76/9", explanation = "Kết quả là 76/9." }
            }
        });
        var quizBlock = template.Blocks[0] with
        {
            Id = "b1", Type = "quiz", Payload = origPayload,
            Text = "Tính (x₁-x₂)².\n76/9\nKết quả là 76/9. b=f"
        };
        var lesson = template with
        {
            Blocks = [quizBlock], Body = quizBlock.Text,
            SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash
        };
        var partial = new AcademicAutoValidator.Verdict("partial", "AI_ENRICHMENT",
            "Phép tính đúng nhưng phần giải thích có đoạn thừa “b=f”.", [new(item.ItemId, 1, source)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "AI_ENRICHMENT",
            "Đã bỏ đoạn thừa; phép tính và đáp án đúng.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new QuizCandidateRecoveryProvider(fixedPayload);
        const string keyName = "TPAI_UNIT_FIXTURE_QUIZ_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Proposals);
            Assert.Equal(1, generator.Commits);
            Assert.DoesNotContain("b=f", result.Blocks[0].Payload.GetProperty("questions")[0].GetProperty("explanation").GetString(), StringComparison.Ordinal);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Already_stale_non_required_coverage_record_does_not_block_valid_localized_repair()
    {
        var template = Lesson();
        const string source = "Với số thực a khác 0, hàm số y = ax² có đồ thị là parabol đỉnh O(0;0).";
        const string before = "Đồ thị y = ax² là parabol có đỉnh tại O(0;0).";
        const string after = "Với a ≠ 0, " + before;
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items) with { ContentType = "EQUATION" };
        var block = template.Blocks[0] with { Id = "b1", Text = before, Payload = JsonSerializer.SerializeToElement(new { body = before }) };
        var lesson = template with { Blocks = [block], Body = before, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var staleMv = new MachineCoverageVerification(lesson.SourceId, lesson.Hash,
            new string('0', 64), ["page/b1"], AcademicAutoValidator.Version + "/fixture", "Old stale binding.", DateTime.UtcNow);
        manifest.Items = [item with { MachineVerification = staleMv }];

        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Thiếu điều kiện a ≠ 0 cho parabol.", [new(item.ItemId, 1, source)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Đã bổ sung a ≠ 0.", [new(item.ItemId, 1, source)]);
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new PartialConditionRepairProvider(after);
        const string keyName = "TPAI_UNIT_FIXTURE_STALE_COV_NO_BLOCK_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Commits);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Empty(result.AutomaticValidationDiagnostics);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task Bridge_only_mathematically_valid_rationale_and_unsafe_svg_figure_repair_work_safely()
    {
        var template = Lesson();
        const string source = "Phương trình bậc hai ax² + bx + c = 0 có biệt thức Δ = b² - 4ac.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var item = Assert.Single(manifest.Items);
        var callout = new LessonBlock("c1", "callout", "ready", "",
            JsonSerializer.SerializeToElement(new { variant = "common_pitfall", label = "Watch Out", body = "Δ = b² − 4ac.", bridge_text = "Từ sơ đồ chứng minh được." }),
            [], "Δ = b² − 4ac.", null);
        var lesson = template with { Blocks = [callout], Body = callout.Text, SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var partial = new AcademicAutoValidator.Verdict("partial", "SOURCE_DERIVED",
            "Callout body is mathematically valid: Δ = b² − 4ac. However, the bridge says Từ sơ đồ.", [new(item.ItemId, 1, source)]);
        var supported = new AcademicAutoValidator.Verdict("supported", "SOURCE_DERIVED",
            "Callout and revised bridge are grounded.", [new(item.ItemId, 1, source)]);
        var repairedCallout = JsonSerializer.SerializeToElement(new { variant = "common_pitfall", label = "Watch Out", body = "Δ = b² − 4ac.", bridge_text = "Sơ đồ trước tóm tắt lại quy tắc tính Δ." });
        var provider = new SequenceProvider(ProviderReply(partial), ProviderReply(supported));
        var generator = new TypedCandidateRecoveryProvider("callout", repairedCallout, 18);
        const string keyName = "TPAI_UNIT_FIXTURE_BRIDGE_MATH_VALID_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: false))[0];
            Assert.Equal(1, generator.Proposals);
            Assert.Equal(1, generator.Commits);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.False(AcademicAutoValidator.IsSafeStaticSvg('<' + "svg viewBox=\"0 0 10 10\"><defs/><text>a &gt; 0</text></svg>"));
            Assert.True(AcademicAutoValidator.IsSafeStaticSvg('<' + "svg viewBox=\"0 0 760 360\"><path d=\"M440 150 Q550 430 660 150\" fill=\"none\" stroke=\"#0f766e\" stroke-width=\"3\"/><text x=\"40\" y=\"58\" font-size=\"14\">y = ax², a > 0</text></svg>"));
            var safeSvgPayload = JsonSerializer.SerializeToElement(new
            {
                render_type = "svg",
                code = new { language = "svg", content = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 760 360\"><path d=\"M440 150 Q550 430 660 150\" fill=\"none\" stroke=\"#0f766e\" stroke-width=\"3\"/><text x=\"40\" y=\"58\" font-size=\"14\">y = ax², a > 0</text></svg>" },
                description = "Parabol", bridge_text = "Bridge hình."
            });
            var figBlock = new LessonBlock("f1", "figure", "ready", "",
                JsonSerializer.SerializeToElement(new { render_type = "svg", code = new { language = "svg", content = "<svg viewBox=\"0 0 100 100\"><defs/><text>a &gt; 0</text></svg>" }, description = "Parabol", bridge_text = "Bridge hình." }),
                [], "", null);
            var figLesson = template with { Blocks = [figBlock], Body = "", SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
            var figGen = new TypedCandidateRecoveryProvider("figure", safeSvgPayload, 18);
            var figValidator = new AcademicAutoValidator(new SequenceProvider(),
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var figRes = (await figValidator.ValidateAsync([figLesson], CancellationToken.None, figGen, verifyCoverage: true))[0];
            Assert.Equal(1, figGen.Proposals);
            Assert.Equal(1, figGen.Commits);
            Assert.True(AcademicAutoValidator.IsSafeStaticSvg(figRes.Blocks[0].Payload.GetProperty("code").GetProperty("content").GetString()!));
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    [Fact]
    public async Task BlueprintHistory_deduplicates_source_manifests_and_502_svg_propose_clears_proposing_checkpoint()
    {
        var template = Lesson();
        const string source = "Hàm số y = ax² với a ≠ 0.";
        var manifest = SourceCoverageManifest.BuildFromPages([source], template.Hash,
            sourceId: template.SourceId.ToString("D"), bookId: template.Book);
        var l1 = template with { Id = Guid.NewGuid(), SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var l2 = template with { Id = Guid.NewGuid(), SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var packed = BlueprintHistory.Write([new BlueprintRevision("r1", [l1, l2]), new BlueprintRevision("r2", [l1, l2])]);
        Assert.Contains("SnapshotIndex", packed, StringComparison.Ordinal);
        var unpacked = BlueprintHistory.Read(packed, 2);
        Assert.Equal(manifest.ManifestHash, unpacked[1].Lessons[1].SourceManifest!.ManifestHash);
        Assert.Equal(manifest.Items[0].RawText, unpacked[1].Lessons[1].SourceManifest!.Items[0].RawText);

        var figBlock = new LessonBlock("f1", "figure", "ready", "",
            JsonSerializer.SerializeToElement(new { render_type = "svg", code = new { language = "svg", content = "<svg viewBox=\"0 0 100 100\"><defs/><text>a &gt; 0</text></svg>" }, description = "Parabol", bridge_text = "Bridge hình." }),
            [], "", null);
        var figLesson = template with { Blocks = [figBlock], Body = "", SourceManifest = manifest, SourceCoverageManifestHash = manifest.ManifestHash };
        var checkpoints = new List<AcademicBlockRecoveryCheckpoint?>();
        const string keyName = "TPAI_UNIT_FIXTURE_SVG_502_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(new SequenceProvider(),
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var res = (await validator.ValidateAsync([figLesson], CancellationToken.None, new FailingSvgProposeProvider(18),
                verifyCoverage: true, mutationCheckpoint: (cp, _) => { checkpoints.Add(cp); return Task.CompletedTask; }))[0];
            Assert.Contains(res.AutomaticValidationDiagnostics, d => d.Contains("safe SVG repair failed", StringComparison.Ordinal));
            Assert.DoesNotContain(res.AutomaticValidationDiagnostics, d => d.Contains("pending academic recovery", StringComparison.Ordinal));
            Assert.Null(checkpoints[^1]);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }

    private sealed class FailingSvgProposeProvider(int rev)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = rev } }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int expectedRevision, Guid operationId, CancellationToken ct) =>
            throw new DeepTutorUpstreamException("generation failed")
            {
                StatusCode = HttpStatusCode.BadGateway,
                UpstreamCode = "academic_recovery_candidate_generation_failed",
                Operation = "POST /api/books/regenerate-block/propose"
            };
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class TypedCandidateRecoveryProvider(string blockType, JsonElement candidatePayload, int rev)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int Proposals { get; private set; }
        public int Commits { get; private set; }
        private AcademicBlockRecoveryResult? last;
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = rev } }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct) =>
            throw new InvalidOperationException("Unsafe mutation path must not be used.");
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int expectedRevision, Guid operationId, CancellationToken ct)
        {
            Proposals++;
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id = blockId, type = blockType, status = "ready", title = "",
                payload = candidatePayload, source_anchors = Array.Empty<object>(), metadata = new { }
            });
            last = new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", expectedRevision, AcademicAutoValidator.Hash("orig"), AcademicAutoValidator.Hash("cand"), candidate);
            return Task.FromResult(last);
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct)
        {
            Commits++;
            return Task.FromResult(last! with { Status = "COMMITTED", BookRevision = expectedRevision + 1 });
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class QuizCandidateRecoveryProvider(JsonElement candidatePayload)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int Proposals { get; private set; }
        public int Commits { get; private set; }
        private AcademicBlockRecoveryResult? last;
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = 15 } }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct) =>
            throw new InvalidOperationException("Unsafe mutation path must not be used.");
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int expectedRevision, Guid operationId, CancellationToken ct)
        {
            Proposals++;
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id = blockId, type = "quiz", status = "ready", title = "",
                payload = candidatePayload, source_anchors = Array.Empty<object>(), metadata = new { }
            });
            last = new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", expectedRevision, AcademicAutoValidator.Hash("orig"), AcademicAutoValidator.Hash("cand"), candidate);
            return Task.FromResult(last);
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct)
        {
            Commits++;
            return Task.FromResult(last! with { Status = "COMMITTED", BookRevision = expectedRevision + 1 });
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class CandidateBlockRecoveryProvider(JsonElement candidatePayload)
        : IAcademicContentGenerationPort, IAcademicSafeContentRecoveryPort
    {
        public int Proposals { get; private set; }
        public int Commits { get; private set; }
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { book = new { revision = 14 } }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct) =>
            throw new InvalidOperationException("Unsafe mutation path must not be used.");
        public Task<AcademicBlockRecoveryResult> ProposeBlockRegenerationCandidateAsync(
            string bookId, string pageId, string blockId, string reason, int expectedRevision, Guid operationId, CancellationToken ct)
        {
            Proposals++;
            var candidate = JsonSerializer.SerializeToElement(new
            {
                id = blockId, type = "flash_cards", status = "ready", title = "",
                payload = candidatePayload, source_anchors = Array.Empty<object>(), metadata = new { }
            });
            return Task.FromResult(new AcademicBlockRecoveryResult(
                operationId, "PROPOSED", expectedRevision, AcademicAutoValidator.Hash("orig"), AcademicAutoValidator.Hash("cand"), candidate));
        }
        public Task<AcademicBlockRecoveryResult> CommitBlockRegenerationCandidateAsync(
            string bookId, Guid operationId, int expectedRevision, string originalBlockHash, string candidateHash, CancellationToken ct)
        {
            Commits++;
            throw new InvalidOperationException("Commit must not run when candidate claim revalidation fails.");
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
    }
}
