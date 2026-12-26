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
            Assert.Equal(1, provider.Calls);
        }
        finally { Environment.SetEnvironmentVariable(keyName,null); }
    }
}
