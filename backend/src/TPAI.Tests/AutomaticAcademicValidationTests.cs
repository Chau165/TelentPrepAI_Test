using System.Text.Json;
using System.Net;
using System.Text;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public class AutomaticAcademicValidationTests
{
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

    private sealed class LocalRepairProvider(string expectedBlockId = "b1") : IAcademicContentGenerationPort
    {
        public int Repairs { get; private set; }
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { revision = 4 }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new
            {
                id = pageId, status = "ready",
                blocks = new[] { new { id = expectedBlockId, type = "text", status = "ready",
                    payload = new { body = "The treaty was signed during 1919." } } }
            }));
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason,
            int revision, CancellationToken ct)
        {
            Assert.Equal(expectedBlockId, blockId);
            Assert.Equal(4, revision);
            Assert.False(string.IsNullOrWhiteSpace(reason));
            Repairs++;
            return Task.FromResult(JsonSerializer.SerializeToElement(new { }));
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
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

    private sealed class CoverageRepairProvider(string repairedText) : IAcademicContentGenerationPort
    {
        public int Repairs { get; private set; }
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { revision = 7 }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new
            {
                id = pageId, status = "ready",
                blocks = new[] { new { id = "b1", type = "text", status = "ready", payload = new { body = repairedText } } }
            }));
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason,
            int revision, CancellationToken ct)
        {
            Assert.Contains("Coverage obligation", reason, StringComparison.Ordinal);
            Repairs++;
            return Task.FromResult(JsonSerializer.SerializeToElement(new { }));
        }
        public Task<DeepTutorHealth> GetBooksHealthAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CreateBookAsync(IReadOnlyList<string> knowledgeBases, string userIntent, string language, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmProposalAsync(string bookId, JsonElement proposal, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> ConfirmSpineAsync(string bookId, JsonElement? spine, CancellationToken ct, bool autoCompile = false) => throw new NotSupportedException();
        public Task<JsonElement?> GetSpineAsync(string bookId, CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonElement> CompilePageAsync(string bookId, string pageId, CancellationToken ct) => throw new NotSupportedException();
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
        var provider = new SequenceProvider(ProviderReply(coveragePartial), ProviderReply(claimSupported), ProviderReply(coverageSupported));
        var generator = new CoverageRepairProvider(repaired);
        const string keyName = "TPAI_UNIT_FIXTURE_COVERAGE_REPAIR_KEY";
        Environment.SetEnvironmentVariable(keyName, "fixture");
        try
        {
            var validator = new AcademicAutoValidator(provider,
                new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "fixture", ApiKeyEnv = keyName });
            var result = (await validator.ValidateAsync([lesson], CancellationToken.None, generator, verifyCoverage: true))[0];
            Assert.Equal(1, generator.Repairs);
            Assert.Equal(3, provider.Requests.Count);
            Assert.Equal("VERIFIED", Assert.Single(result.ClaimEvidence).MachineResult);
            Assert.Equal(SourceCoverageManifest.Covered, Assert.Single(result.SourceManifest!.Evaluate([result]).Items).State);
            Assert.Equal(payload.GetRawText(), result.Blocks[0].OriginalPayload!.Value.GetRawText());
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
            Assert.Equal("INCONCLUSIVE", result.ClaimEvidence.Single(claim => claim.BlockId == "b4").MachineResult);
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

    private sealed class PartialConditionRepairProvider(string revised) : IAcademicContentGenerationPort
    {
        public int Repairs { get; private set; }
        public string Reason { get; private set; } = "";
        public Task<JsonElement?> GetBookAsync(string bookId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { revision = 5 }));
        public Task<JsonElement?> GetPageAsync(string bookId, string pageId, CancellationToken ct) =>
            Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(new { id = pageId, status = "ready",
                blocks = new[] { new { id = "b1", type = "text", status = "ready", payload = new { body = revised } } } }));
        public Task<JsonElement> RegenerateBlockAsync(string bookId, string pageId, string blockId, string reason, int revision, CancellationToken ct)
        {
            Repairs++;
            Reason = reason;
            return Task.FromResult(JsonSerializer.SerializeToElement(new { }));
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
            Assert.Equal(block.Payload.GetRawText(), result.Blocks[0].OriginalPayload!.Value.GetRawText());
            Assert.Contains(result.AutomaticValidationDiagnostics, d => d.Contains("preserve", StringComparison.OrdinalIgnoreCase));
            Assert.NotEqual("VERIFIED", Assert.Single(BlueprintBook.ClaimsForReview(result)).MachineResult);
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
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
            Assert.Equal(3, provider.Requests.Count);
            Assert.Equal(3, result.AutomaticValidationDiagnostics.Length);
            Assert.False(BlueprintReviewPolicy.Build([result], null, "", null, 2027).CanApprove);
        }
        finally { Environment.SetEnvironmentVariable(keyName, null); }
    }
}
