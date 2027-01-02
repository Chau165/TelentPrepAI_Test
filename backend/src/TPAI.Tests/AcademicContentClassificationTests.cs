using System.Net;
using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicContentClassificationTests
{
    private static BlueprintLesson Lesson(string domain, params LessonBlock[] blocks)
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('d', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [new SourceExtractedLine(1, "Source fact line.")],
            1, hash, sourceId.ToString("D"), "bk_cls");
        return new BlueprintLesson(
            Guid.NewGuid(), domain, "Topic", "Skill", "Objective", [], "Ch1", "L1", "Body", false,
            sourceId, "src.pdf", hash, "bk_cls", "pg_1", "p1")
        {
            SchemaVersion = 1,
            Blocks = blocks,
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
    }

    private static LessonBlock Block(string id, string type, string text, object? payload = null) =>
        new(id, type, "ready", "", JsonSerializer.SerializeToElement(payload ?? new { text }), [], text, null, null, null);

    [Fact]
    public void Classifies_direct_source_fact_derived_calculation_and_unseen_chemistry_subject()
    {
        var mathLesson = Lesson("Toán 9");
        var factBlock = Block("b1", "text", "Phương trình bậc hai có dạng ax² + bx + c = 0 với a ≠ 0.");
        var factClaim = new BlueprintClaimEvidence("b1", factBlock.Text, "INCONCLUSIVE", "UNREVIEWED",
            mathLesson.SourceId, "src.pdf", "p1", "", null, null, null) { Origin = "SOURCE_EXACT" };
        var cFact = AcademicContentClassifier.Classify(mathLesson, factBlock, factClaim);
        Assert.Equal("Mathematics", cFact.Subject);
        Assert.Equal(AcademicContentClassifier.SourceGrounded, cFact.Provenance);
        Assert.Contains(AcademicContentClassifier.DirectSourceEvidence, cFact.EvidenceRequirements);
        Assert.True(cFact.VerificationRequired);

        // Unseen subject (Chemistry) works without hardcoding the 4 pilot curricula.
        var chemLesson = Lesson("Hóa học 9");
        var chemBlock = Block("b_chem", "section", "Ví dụ: 2H₂ + O₂ → 2H₂O, bảo toàn khối lượng 4 g + 32 g = 36 g.");
        var chemClaim = new BlueprintClaimEvidence("b_chem", chemBlock.Text, "NOT_RUN", "UNREVIEWED",
            chemLesson.SourceId, "chem.pdf", "p1", "", null, null, null) { Origin = "SOURCE_DERIVED" };
        var cChem = AcademicContentClassifier.Classify(chemLesson, chemBlock, chemClaim);
        Assert.Equal("Chemistry", cChem.Subject);
        Assert.Equal(AcademicContentClassifier.AiEnrichment, cChem.Provenance);
        Assert.Contains(AcademicContentClassifier.ValidDerivationOrCalculation, cChem.EvidenceRequirements);
        Assert.Contains(AcademicContentClassifier.AcademicCorrectnessAndApplicability, cChem.EvidenceRequirements);
        Assert.Equal("CLAIM_VERIFIER_WITH_DERIVATION", cChem.RecommendedMethod);
    }

    [Fact]
    public void Distinguishes_non_factual_transition_from_transition_containing_factual_assertion()
    {
        var physLesson = Lesson("Vật lý 9");
        var nonFactual = Block("b_tr", "text", "Sau phần luyện tập, các thẻ tiếp theo giúp bạn tự ôn nhanh trước khi chuyển bước mới.");
        var cSafe = AcademicContentClassifier.Classify(physLesson, nonFactual);
        Assert.Equal(AcademicContentClassifier.PedagogicalTransitionType, cSafe.ContentType);
        Assert.Equal(AcademicContentClassifier.PedagogicalTransition, cSafe.Provenance);
        Assert.False(cSafe.ContainsFactualAssertion);
        Assert.Equal([AcademicContentClassifier.StructuralOrPedagogicalConsistency], cSafe.EvidenceRequirements);
        Assert.True(cSafe.VerificationRequired);

        // A transition embedding a formula/value must NOT receive a structural-only classification.
        var factual = Block("b_tr_fact", "text", "Sau phần luyện tập, hãy nhớ 1 kWh = 3.600.000 J và P = U × I.");
        var cFact = AcademicContentClassifier.Classify(physLesson, factual);
        Assert.NotEqual(AcademicContentClassifier.PedagogicalTransition, cFact.Provenance);
        Assert.True(cFact.ContainsFactualAssertion);
        Assert.Contains(AcademicContentClassifier.DirectSourceEvidence, cFact.EvidenceRequirements);
        Assert.Contains(AcademicContentClassifier.AcademicCorrectnessAndApplicability, cFact.EvidenceRequirements);
    }

    [Fact]
    public void Handles_fabricated_attribution_contextual_inference_and_legacy_unknown_provenance()
    {
        var physLesson = Lesson("Vật lý 9");
        var fabBlock = Block("b_fab", "flash_cards", "Theo PDF, thiết bị 2 kW chạy 3 giờ tiêu thụ 6 kWh.");
        var fabClaim = new BlueprintClaimEvidence("b_fab", fabBlock.Text, "VERIFIED", "UNREVIEWED",
            physLesson.SourceId, "phys.pdf", "p4", "", null, null, null) { Origin = "SOURCE_EXACT" };
        // Verdict independence: even if MachineResult says VERIFIED, classification demands DIRECT_SOURCE_EVIDENCE.
        var cFab = AcademicContentClassifier.Classify(physLesson, fabBlock, fabClaim);
        Assert.Equal(AcademicContentClassifier.SourceGrounded, cFab.Provenance);
        Assert.Contains(AcademicContentClassifier.DirectSourceEvidence, cFab.EvidenceRequirements);

        // Literature contextual inference requires contextual evidence + direct source evidence.
        var litLesson = Lesson("Ngữ văn 9");
        var litBlock = Block("b_lit", "section", "Từ chi tiết khép sổ, có thể suy luận Lan viết câu trích dẫn vào sổ tay.");
        var cLit = AcademicContentClassifier.Classify(litLesson, litBlock);
        Assert.Equal("Literature", cLit.Subject);
        Assert.Equal(AcademicContentClassifier.ContextualInference, cLit.ContentType);
        Assert.Equal(AcademicContentClassifier.UnknownProvenance, cLit.Provenance);
        Assert.Contains(AcademicContentClassifier.ContextualInferenceWithEvidence, cLit.EvidenceRequirements);
        Assert.Contains(AcademicContentClassifier.HumanAcademicJudgment, cLit.EvidenceRequirements);

        // Legacy missing metadata falls back safely to UNKNOWN and never bypasses verification.
        var legacyLesson = Lesson("") with { Topic = "" };
        var legacyBlock = Block("b_old", "text", "Nội dung cũ thiếu provenance.");
        var cLegacy = AcademicContentClassifier.Classify(legacyLesson, legacyBlock);
        Assert.Equal("GENERAL", cLegacy.Subject);
        Assert.Equal(AcademicContentClassifier.UnknownProvenance, cLegacy.Provenance);
        Assert.Equal("LEGACY_MISSING", cLegacy.ProvenanceHintSource);
        Assert.True(cLegacy.VerificationRequired);
        Assert.Contains(AcademicContentClassifier.DirectSourceEvidence, cLegacy.EvidenceRequirements);
    }

    [Fact]
    public async Task Coverage_verification_persists_partial_rationale_without_false_binding_and_sends_classification()
    {
        var sourceId = Guid.NewGuid();
        var hash = new string('e', 64);
        var manifest = SourceCoverageManifest.BuildFromLines(
            [
                new SourceExtractedLine(1, "Answer key"),
                new SourceExtractedLine(1, "E1: Six. E2: 8:00 a.m. E3: Because he had a music lesson. E4: watered. E5: Six tomato seedlings were planted by them.")
            ],
            1, hash, sourceId.ToString("D"), "bk_cov");
        var ansItem = manifest.Items.Single(i => i.ContentType == "ANSWER");
        var origManifestHash = manifest.ManifestHash;

        var blk = new LessonBlock("blk_ans", "quiz", "ready", "", JsonSerializer.SerializeToElement(new
        {
            text = "E1: Six. E2: 8:00 a.m. E3: music lesson."
        }), [], "E1: Six. E2: 8:00 a.m. E3: music lesson.", null, null, null);
        var lesson = new BlueprintLesson(Guid.NewGuid(), "Tiếng Anh 9", "Reading", "Detail", "Obj", [], "C1", "L1", "Body", false,
            sourceId, "eng.pdf", hash, "bk_cov", "pg_cov", "p1")
        {
            SchemaVersion = 1,
            Blocks = [blk],
            SourceManifest = manifest,
            SourceCoverageManifestHash = manifest.ManifestHash
        };
        // The ranking fixture needs a compatible bound claim; the fake verdict is not an
        // academic assessment of the generated answer.
        var claim = AcademicAutoValidator.Apply(lesson, Assert.Single(BlueprintBook.ClaimsForReview(lesson)), blk,
            new("supported", "SOURCE_PARAPHRASED", "Fixture claim for coverage selection.",
                [new(ansItem.ItemId, 1, "E1: Six.")]), "test");
        lesson = lesson with { ClaimEvidence = [claim] };

        var capturedBodies = new List<string>();
        var handler = new CapturingPartialCoverageHandler(ansItem.ItemId, capturedBodies);
        var validator = new AcademicAutoValidator(new SimpleFactory(handler),
            new() { BaseUrl = "http://fixture.invalid/v1", ComboModel = "model-cls", UseResponsesApi = false });
        var result = await validator.ValidateAsync([lesson], CancellationToken.None, verifyCoverage: true, coverageOnly: true);

        // Request sent to verifier includes the shared contentClassification object.
        Assert.NotEmpty(capturedBodies);
        using var outerDoc = JsonDocument.Parse(capturedBodies[0]);
        var userContent = outerDoc.RootElement.GetProperty("messages").EnumerateArray().Last().GetProperty("content").GetString()!;
        using var innerDoc = JsonDocument.Parse(userContent);
        var cls = innerDoc.RootElement.GetProperty("contentClassification");
        Assert.Equal("English", cls.GetProperty("subject").GetString());
        Assert.Equal("QUESTION_ANSWER", cls.GetProperty("contentType").GetString());
        Assert.Equal("SOURCE_GROUNDED", cls.GetProperty("provenance").GetString());

        // Positive MachineVerification remains null, while bounded partial rationale is preserved.
        var outItem = result[0].SourceManifest!.Items.Single(i => i.ItemId == ansItem.ItemId);
        Assert.Null(outItem.MachineVerification);
        Assert.Equal(SourceCoverageManifest.Partial, outItem.State);
        Assert.NotNull(outItem.LastDiagnostic);
        Assert.Equal("partial", outItem.LastDiagnostic!.Outcome);
        Assert.Equal("MISSING_CONTENT", outItem.LastDiagnostic.Category);
        Assert.Contains("Thiếu đáp án E4 và E5", outItem.LastDiagnostic.Rationale);
        Assert.Equal(["pg_cov/blk_ans"], outItem.LastDiagnostic.CandidateBlockIds);
        // Sealed manifest hash stays completely invariant.
        Assert.Equal(origManifestHash, SourceCoverageManifest.ComputeManifestHash(
            result[0].SourceManifest!.ManifestVersion, result[0].SourceManifest!.SourceHash, result[0].SourceManifest!.Items));

        // BlueprintReview surfaces the diagnostic without marking coverage covered or allowing publication.
        var review = BlueprintReviewPolicy.Build(result, null, "School", "79", 2027, true);
        var covEx = Assert.Single(review.Exceptions, e => e.Kind == "SOURCE_COVERAGE" && e.Reference == ansItem.ItemId);
        Assert.Contains("MISSING_CONTENT/partial", covEx.EvidenceNote);
        Assert.False(review.CanApprove);
        Assert.False(review.CanPublish);
    }

    private sealed class SimpleFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class CapturingPartialCoverageHandler(string itemId, List<string> captured) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Content is not null)
                captured.Add(await request.Content.ReadAsStringAsync(ct));
            var verdict = JsonSerializer.Serialize(new
            {
                outcome = "partial",
                origin = "SOURCE_PARAPHRASED",
                rationale = "Thiếu đáp án E4 và E5 trong các khối ứng viên được cung cấp.",
                evidence = new[] { new { itemId, pdfPage = 1 } }
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = verdict } } } }),
                    System.Text.Encoding.UTF8, "application/json")
            };
        }
    }
}
