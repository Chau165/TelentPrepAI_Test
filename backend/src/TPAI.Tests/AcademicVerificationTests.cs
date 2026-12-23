using TPAI.Module.ExamReadiness.Academic;
using Xunit;

namespace TPAI.Tests;

public sealed class AcademicVerificationTests
{
    private static readonly DateTime VerifiedAt = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);

    private static AcademicVerificationInput Numeric(
        string claimed = "90",
        string expected = "90",
        string unit = "kVND",
        string expectedUnit = "kVND",
        string? evidenceReference = "pdf:sha256:abc123#page=4") =>
        new(Guid.Parse("8cb8c4dd-65b9-4485-9e0e-5a279b093020"), "NUMERIC_CLAIM", "Math 9",
            "The total is 90 thousand VND.", claimed, expected, unit, expectedUnit, evidenceReference);

    [Fact]
    public void Numeric_claim_matching_supported_expectation_is_verified_with_auditable_record()
    {
        var record = AcademicVerificationEngine.Verify(Numeric(), "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.VERIFIED, record.Status);
        Assert.Equal(AcademicVerificationMethod.DETERMINISTIC_NUMERIC_COMPARISON, record.Method);
        Assert.Equal("pdf:sha256:abc123#page=4", record.EvidenceReference);
        Assert.Equal(64, record.ContentHash.Length);
        Assert.Equal("numeric-v1", record.VerifierVersion);
        Assert.Equal(VerifiedAt, record.VerifiedAt);
    }

    [Fact]
    public void Numeric_claim_that_disagrees_with_supported_expectation_is_incorrect()
    {
        var record = AcademicVerificationEngine.Verify(Numeric(claimed: "91"), "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.INCORRECT, record.Status);
        Assert.Equal("CRITICAL", record.Severity);
    }

    [Fact]
    public void Numeric_claim_with_different_units_is_incorrect()
    {
        var record = AcademicVerificationEngine.Verify(Numeric(unit: "VND"), "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.INCORRECT, record.Status);
        Assert.Contains("unit", record.Evidence, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Numeric_claim_without_supporting_evidence_requires_human_review()
    {
        var record = AcademicVerificationEngine.Verify(Numeric(evidenceReference: null), "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.NEEDS_HUMAN_REVIEW, record.Status);
        Assert.NotEqual(AcademicVerificationStatus.VERIFIED, record.Status);
    }

    [Fact]
    public void Semantic_claim_is_not_asserted_verified_by_numeric_checker()
    {
        var input = Numeric() with { ItemType = "SOURCE_FACT", ClaimedValue = null, ExpectedValue = null };

        var record = AcademicVerificationEngine.Verify(input, "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.NEEDS_HUMAN_REVIEW, record.Status);
        Assert.Equal(AcademicVerificationMethod.NONE, record.Method);
    }

    [Fact]
    public void Comparison_tolerance_is_inclusive_and_negative_tolerance_is_rejected()
    {
        var withinTolerance = Numeric(claimed: "90.01") with { Tolerance = 0.01m };
        var record = AcademicVerificationEngine.Verify(withinTolerance, "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.VERIFIED, record.Status);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            AcademicVerificationEngine.Verify(Numeric() with { Tolerance = -0.01m }, "numeric-v1", VerifiedAt));
    }

    [Fact]
    public void Extreme_finite_values_are_compared_without_overflowing_the_verifier()
    {
        var input = Numeric(
            claimed: "79228162514264337593543950335",
            expected: "-79228162514264337593543950335");

        var record = AcademicVerificationEngine.Verify(input, "numeric-v1", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.INCORRECT, record.Status);
    }

    [Fact]
    public void Oversized_claim_and_evidence_are_rejected_before_hashing()
    {
        var oversizedClaim = Numeric() with { Claim = new string('x', 100_001) };
        var oversizedEvidence = Numeric(evidenceReference: new string('x', 2_001));

        Assert.Throws<ArgumentException>(() =>
            AcademicVerificationEngine.Verify(oversizedClaim, "numeric-v1", VerifiedAt));
        Assert.Throws<ArgumentException>(() =>
            AcademicVerificationEngine.Verify(oversizedEvidence, "numeric-v1", VerifiedAt));
    }

    [Fact]
    public void Unparseable_values_remain_inconclusive_and_verifier_version_invalidates_the_hash()
    {
        var invalid = AcademicVerificationEngine.Verify(Numeric(claimed: "Infinity"), "numeric-v1", VerifiedAt);
        var first = AcademicVerificationEngine.Verify(Numeric(), "numeric-v1", VerifiedAt);
        var second = AcademicVerificationEngine.Verify(Numeric(), "numeric-v2", VerifiedAt);

        Assert.Equal(AcademicVerificationStatus.INCONCLUSIVE, invalid.Status);
        Assert.NotEqual(first.ContentHash, second.ContentHash);
    }
}
