using System.Text.Json;
using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicIntegrityComprehensiveTests
{
    private static readonly string Sha = new('a', 64);

    private static BlueprintLesson LessonWithQuiz(string page, string chapter, params object[] questions)
    {
        var payload = JsonSerializer.SerializeToElement(new { questions });
        var block = new LessonBlock("blk-q1", "quiz", "ready", "Quiz", payload, [], "Quiz text", null);
        return new BlueprintLesson(
            Guid.NewGuid(), "Domain", "Topic", "Skill", "Objective", [], chapter, "Title",
            new string('x', 160), false, Guid.NewGuid(), "src.pdf", Sha, "bk_1", page, "cit")
        {
            Blocks = [block]
        };
    }

    [Fact]
    public void P0A_OwnershipValidator_AllowsJustifiedCumulativeReview_AndRejectsBadReuseAndCollisions()
    {
        var primary = new
        {
            source_item_id = "exercise-ohm-a",
            question_id = "q-ohm-a",
            question_instance_id = "qi-1",
            primary_owner_chapter_id = "ch_ohm",
            placement_chapter_id = "ch_ohm",
            reuse_type = "PRIMARY",
            reuse_reason = "",
            content_hash = new string('1', 64),
            question = "R = 15 Ω, U = 30 V. Tính I.",
            correct_answer = "2 A",
            provenance = new { origin = "SOURCE_EXACT" }
        };
        var review = new
        {
            source_item_id = "exercise-ohm-a",
            question_id = "q-ohm-a",
            question_instance_id = "qi-2",
            primary_owner_chapter_id = "ch_ohm",
            placement_chapter_id = "ch_power",
            reuse_type = "CUMULATIVE_ASSESSMENT",
            reuse_reason = "Ôn tập định luật Ohm khi tính công suất P = U*I.",
            content_hash = new string('1', 64),
            question = "R = 15 Ω, U = 30 V. Tính I.",
            correct_answer = "2 A",
            provenance = new { origin = "SOURCE_EXACT" }
        };

        var ok = QuestionOwnershipValidator.ValidateLessons(
            [LessonWithQuiz("pg1", "ch_ohm", primary), LessonWithQuiz("pg2", "ch_power", review)],
            ["exercise-ohm-a"]);
        Assert.True(ok.IsValid);

        // Unjustified clone + duplicate instance ID
        var badClone = new
        {
            source_item_id = "exercise-ohm-a",
            question_id = "q-ohm-a",
            question_instance_id = "qi-1",
            primary_owner_chapter_id = "ch_ohm",
            placement_chapter_id = "ch_power",
            reuse_type = "PRIMARY",
            reuse_reason = "",
            content_hash = new string('1', 64),
            question = "R = 15 Ω, U = 30 V. Tính I.",
            correct_answer = "2 A"
        };
        var bad = QuestionOwnershipValidator.ValidateLessons(
            [LessonWithQuiz("pg1", "ch_ohm", primary), LessonWithQuiz("pg2", "ch_power", badClone)],
            ["exercise-ohm-a", "exercise-orphan"]);
        Assert.False(bad.IsValid);
        Assert.Contains(bad.Issues, i => i.Code == "DUPLICATE_QUESTION_INSTANCE_ID");
        Assert.Contains(bad.Issues, i => i.Code == "UNJUSTIFIED_CROSS_CHAPTER_REUSE");
        Assert.Contains(bad.Issues, i => i.Code == "ORPHAN_SOURCE_EXERCISE");

        // Conflicting AI_ADDED provenance + divergent content on same question_id
        var conflict = new
        {
            source_item_id = "exercise-ohm-a",
            question_id = "q-ohm-a",
            question_instance_id = "qi-3",
            primary_owner_chapter_id = "ch_other",
            placement_chapter_id = "ch_other",
            reuse_type = "PRIMARY",
            reuse_reason = "",
            content_hash = new string('2', 64),
            question = "Different stem",
            correct_answer = "99 A",
            provenance = new { origin = "AI_ADDED" }
        };
        var confRes = QuestionOwnershipValidator.ValidateLessons(
            [LessonWithQuiz("pg1", "ch_ohm", primary), LessonWithQuiz("pg2", "ch_other", conflict)]);
        Assert.Contains(confRes.Issues, i => i.Code == "CONFLICTING_PROVENANCE");
        Assert.Contains(confRes.Issues, i => i.Code == "QUESTION_ID_CONTENT_DIVERGENCE");
        Assert.Contains(confRes.Issues, i => i.Code == "MULTIPLE_PRIMARY_OWNERS");
    }

    [Fact]
    public void P0B_AnchorValidator_And_SourceCoverageManifest_Units()
    {
        var pages = new[] { "Định luật Ohm: U = I × R (Ω).\nHiệu điện thế đo bằng V." };
        var exactJson = JsonSerializer.SerializeToElement(new
        {
            source_document_sha256 = Sha,
            extraction_version = AnchorValidator.DefaultExtractionVersion,
            pdf_page = 1,
            span = new { start = 0, end = 29 },
            quote = "Định luật Ohm: U = I × R (Ω)."
        });
        Assert.Equal("VERIFIED_EXACT", AnchorValidator.VerifyAgainstPages(exactJson, pages, Sha, AnchorValidator.DefaultExtractionVersion).Status);

        var legacyEndZero = JsonSerializer.SerializeToElement(new
        {
            source_document_sha256 = Sha,
            pdf_page = 1,
            span = new { start = 0, end = 0 },
            quote = "U = I × R"
        });
        Assert.Equal("LEGACY_UNBOUNDED_END_ZERO", AnchorValidator.VerifyAgainstPages(legacyEndZero, pages, Sha).Status);

        var wrongHash = JsonSerializer.SerializeToElement(new
        {
            source_document_sha256 = new string('b', 64),
            pdf_page = 1,
            quote = "U = I × R"
        });
        Assert.Equal("WRONG_DOCUMENT_HASH", AnchorValidator.VerifyAgainstPages(wrongHash, pages, Sha).Status);

        var oob = JsonSerializer.SerializeToElement(new
        {
            source_document_sha256 = Sha,
            pdf_page = 1,
            span = new { start = 0, end = 999 },
            quote = "U = I × R"
        });
        Assert.Equal("INVALID_SPAN", AnchorValidator.VerifyAgainstPages(oob, pages, Sha).Status);

        var block = JsonSerializer.SerializeToElement(new
        {
            source_anchors = new[] { new { quote = "a" } },
            sourceAnchors = new[] { new { quote = "b" } },
            @params = new { anchors = new[] { new { quote = "c" } } }
        });
        var normalized = AnchorValidator.NormalizeFromBlock(block);
        Assert.Equal(["source_anchors", "sourceAnchors", "params.anchors"], normalized.Select(n => n.AliasSource).ToArray());

        var tokens = SourceCoverageManifest.ProtectedTokens("E = 0,1 kW × 3 h = 0,3 kWh = 1 080 000 J");
        Assert.Contains(tokens, t => t.Contains("kwh", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(tokens, t => t.Contains("kw", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void P0C_DomainOracles_And_AppendOnlyOverridePolicy()
    {
        var id = Guid.NewGuid();
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyParabola(id, 2, [-2, 0, 2], [8, 0, 8], (2, 8), true).Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifyParabola(id, 2, [-2, 0, 2], [8, 0, 8], (2, 8), false).Status);

        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyQuadraticViete(id, 1, -7, 10, [2, 5], 7, 10, 9).Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifyQuadraticViete(id, 1, -7, 10, [2, 5], 7, 10, 25).Status);

        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyLinearSystem2x2(id, 2, 3, 210000, 3, 2, 240000, 60000, 30000).Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifyLinearSystem2x2(id, 2, 3, 210000, 3, 2, 240000, 30000, 60000).Status);

        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyOhm(id, 30, null, 15, 2, "A").Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifyOhm(id, 30, null, 15, 2, "V").Status);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyOhm(id, null, 0.2m, 40, 8, "V").Status);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifySeriesCircuit(id, 5, 10, 30, 15, "Ω", 2, "A").Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifySeriesCircuit(id, 5, 10, 30, 15, "Ω", null).Status);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyParallelResistors(id, 12, 6, 4, "Ω").Status);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyElectricEnergy(id, 100, 3, 0.3m, 1_080_000m).Status);
        Assert.Equal(AcademicVerificationStatus.INCORRECT, AcademicVerificationEngine.VerifyElectricEnergy(id, 100, 3, 0.3m, 1000m).Status);
        Assert.Equal(AcademicVerificationStatus.VERIFIED, AcademicVerificationEngine.VerifyElectricPower(id, 12, 2, 24, "W").Status);
        Assert.Equal(1_080_000m, AcademicVerificationEngine.ConvertUnit(0.3m, "kWh", "J"));

        // Append-only audit store refuses to override deterministic INCORRECT
        var store = new InMemoryAcademicVerificationAuditStore();
        var wrong = AcademicVerificationEngine.VerifyElectricPower(id, 12, 2, 99, "W");
        store.AppendVerification(wrong);
        Assert.Throws<InvalidOperationException>(() => store.AppendOverride(new AcademicHumanOverride(
            Guid.NewGuid(), wrong.ItemId, wrong.ContentHash, Guid.NewGuid(), "SUPPORTED", "Trying override", "src", "p4", "ex", DateTime.UtcNow)));

        // Publication policy rejects MachineResult=VERIFIED without verifier hash/version
        var spoofed = new BlueprintClaimEvidence("b1", "Claim", "VERIFIED", "SUPPORTED", Guid.NewGuid(), "src", "p1", "excerpt", Guid.NewGuid(), DateTime.UtcNow, "note")
        {
            Origin = "SOURCE_EXACT",
            VerificationStatus = "NEEDS_REVIEW"
        };
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(spoofed));

        // A hash-shaped string plus a version is not a bound machine verification record.
        var machineVerified = spoofed with
        {
            MachineVerifierVersion = "domain-oracle-v1",
            MachineContentHash = new string('c', 64)
        };
        Assert.Equal("BLOCKED", machineVerified.AcademicGateStatus);
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(machineVerified));

        // Publication policy rejects deterministic INCORRECT even when reviewer marks SUPPORTED
        var detIncorrect = spoofed with { MachineResult = "INCORRECT", VerificationStatus = "HUMAN_EXCEPTION" };
        Assert.Throws<AcademicValidationException>(() => BlueprintPublicationPolicy.ValidateClaimForPublication(detIncorrect));
    }
}
