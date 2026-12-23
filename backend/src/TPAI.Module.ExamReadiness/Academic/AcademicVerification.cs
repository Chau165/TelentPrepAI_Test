using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace TPAI.Module.ExamReadiness.Academic;

public enum AcademicVerificationStatus
{
    VERIFIED,
    INCORRECT,
    UNSUPPORTED,
    INCONCLUSIVE,
    NEEDS_HUMAN_REVIEW,
    NOT_APPLICABLE
}

public enum AcademicVerificationMethod
{
    NONE,
    DETERMINISTIC_NUMERIC_COMPARISON
}

public sealed record AcademicVerificationInput(
    Guid ItemId,
    string ItemType,
    string Subject,
    string Claim,
    string? ClaimedValue,
    string? ExpectedValue,
    string? Unit,
    string? ExpectedUnit,
    string? EvidenceReference,
    string ProvenanceType = "UNKNOWN",
    string? SourceId = null)
{
    public decimal Tolerance { get; init; }
}

public sealed record AcademicVerificationRecord(
    Guid ItemId,
    string ItemType,
    string Subject,
    string ProvenanceType,
    string? SourceId,
    string? EvidenceReference,
    AcademicVerificationMethod Method,
    string VerifierVersion,
    AcademicVerificationStatus Status,
    string Severity,
    double Confidence,
    DateTime VerifiedAt,
    string ContentHash,
    string Evidence);

/// <summary>
/// Performs bounded checks for explicitly supplied numeric values. It does not infer expected
/// answers, validate source evidence, or verify semantic and symbolic claims.
/// </summary>
public static class AcademicVerificationEngine
{
    private const int MaximumClaimLength = 100_000;
    private const int MaximumEvidenceReferenceLength = 2_000;
    private const int MaximumValueLength = 128;
    private const int MaximumUnitLength = 80;

    private const NumberStyles NumericStyles = NumberStyles.AllowLeadingSign |
        NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

    public static AcademicVerificationRecord Verify(
        AcademicVerificationInput input,
        string verifierVersion,
        DateTime? verifiedAt = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.ItemId == Guid.Empty) throw new ArgumentException("A durable item ID is required.", nameof(input));
        if (string.IsNullOrWhiteSpace(input.ItemType) || input.ItemType.Length > 80)
            throw new ArgumentException("A supported item type is required.", nameof(input));
        if (string.IsNullOrWhiteSpace(input.Subject) || input.Subject.Length > 120)
            throw new ArgumentException("A subject is required.", nameof(input));
        if (string.IsNullOrWhiteSpace(input.Claim) || input.Claim.Length > MaximumClaimLength)
            throw new ArgumentException("Claim text is required and must stay within the supported limit.", nameof(input));
        if ((input.EvidenceReference?.Length ?? 0) > MaximumEvidenceReferenceLength ||
            (input.SourceId?.Length ?? 0) > 200)
            throw new ArgumentException("Source evidence references exceed the supported limit.", nameof(input));
        if ((input.ClaimedValue?.Length ?? 0) > MaximumValueLength ||
            (input.ExpectedValue?.Length ?? 0) > MaximumValueLength ||
            (input.Unit?.Length ?? 0) > MaximumUnitLength ||
            (input.ExpectedUnit?.Length ?? 0) > MaximumUnitLength)
            throw new ArgumentException("Numeric values or units exceed the supported limit.", nameof(input));
        if ((input.ProvenanceType?.Length ?? 0) > 64)
            throw new ArgumentException("Provenance type exceeds the supported limit.", nameof(input));
        if (string.IsNullOrWhiteSpace(verifierVersion) || verifierVersion.Length > 80)
            throw new ArgumentException("A verifier version is required.", nameof(verifierVersion));
        if (input.Tolerance < 0) throw new ArgumentOutOfRangeException(nameof(input), "Tolerance cannot be negative.");

        var timestamp = verifiedAt ?? DateTime.UtcNow;
        if (timestamp.Kind != DateTimeKind.Utc) timestamp = timestamp.ToUniversalTime();
        var hash = ContentHash(input, verifierVersion);
        var type = input.ItemType.Trim().ToUpperInvariant();

        AcademicVerificationRecord Record(AcademicVerificationStatus status, AcademicVerificationMethod method,
            string severity, double confidence, string evidence) =>
            new(input.ItemId, type, input.Subject.Trim(),
                string.IsNullOrWhiteSpace(input.ProvenanceType) ? "UNKNOWN" : input.ProvenanceType.Trim().ToUpperInvariant(),
                Clean(input.SourceId), Clean(input.EvidenceReference), method, verifierVersion, status,
                severity, confidence, timestamp, hash, evidence);

        if (type is not ("NUMERIC_CLAIM" or "NUMERIC_ANSWER" or "CALCULATION_RESULT"))
            return Record(AcademicVerificationStatus.NEEDS_HUMAN_REVIEW, AcademicVerificationMethod.NONE,
                "REVIEW", 0, "This verifier does not assess semantic, source-fidelity, or symbolic claims.");

        if (string.IsNullOrWhiteSpace(input.EvidenceReference))
            return Record(AcademicVerificationStatus.NEEDS_HUMAN_REVIEW, AcademicVerificationMethod.NONE,
                "REVIEW", 0, "An expected value needs a source evidence reference before comparison.");

        if (!decimal.TryParse(input.ClaimedValue, NumericStyles, CultureInfo.InvariantCulture, out var claimed) ||
            !decimal.TryParse(input.ExpectedValue, NumericStyles, CultureInfo.InvariantCulture, out var expected))
            return Record(AcademicVerificationStatus.INCONCLUSIVE,
                AcademicVerificationMethod.DETERMINISTIC_NUMERIC_COMPARISON, "REVIEW", 0,
                "Claimed and expected values must be finite invariant-culture decimal numbers.");

        var actualUnit = NormalizeUnit(input.Unit);
        var expectedUnit = NormalizeUnit(input.ExpectedUnit);
        if (!string.Equals(actualUnit, expectedUnit, StringComparison.OrdinalIgnoreCase))
            return Record(AcademicVerificationStatus.INCORRECT,
                AcademicVerificationMethod.DETERMINISTIC_NUMERIC_COMPARISON, "CRITICAL", 1,
                $"Unit mismatch. Claimed unit '{actualUnit}', expected unit '{expectedUnit}'.");

        var withinTolerance = claimed >= expected
            ? expected > decimal.MaxValue - input.Tolerance || claimed <= expected + input.Tolerance
            : expected < decimal.MinValue + input.Tolerance || claimed >= expected - input.Tolerance;
        if (!withinTolerance)
            return Record(AcademicVerificationStatus.INCORRECT,
                AcademicVerificationMethod.DETERMINISTIC_NUMERIC_COMPARISON, "CRITICAL", 1,
                $"Claimed value {claimed.ToString(CultureInfo.InvariantCulture)} is outside tolerance " +
                $"{input.Tolerance.ToString(CultureInfo.InvariantCulture)} for expected value " +
                $"{expected.ToString(CultureInfo.InvariantCulture)}.");

        return Record(AcademicVerificationStatus.VERIFIED,
            AcademicVerificationMethod.DETERMINISTIC_NUMERIC_COMPARISON, "INFO", 1,
            $"Claimed value {claimed.ToString(CultureInfo.InvariantCulture)} matches expected value " +
            $"{expected.ToString(CultureInfo.InvariantCulture)} within tolerance {input.Tolerance.ToString(CultureInfo.InvariantCulture)}.");
    }

    private static string ContentHash(AcademicVerificationInput input, string verifierVersion)
    {
        var canonical = string.Join("\n", input.ItemType.Trim().ToUpperInvariant(), input.Subject.Trim(),
            input.Claim.Trim(), Clean(input.ClaimedValue), Clean(input.ExpectedValue), NormalizeUnit(input.Unit),
            NormalizeUnit(input.ExpectedUnit), Clean(input.EvidenceReference), Clean(input.SourceId),
            Clean(input.ProvenanceType).ToUpperInvariant(), input.Tolerance.ToString(CultureInfo.InvariantCulture),
            verifierVersion.Trim());
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static string NormalizeUnit(string? unit) => string.Join(' ', (unit ?? "").Split((char[]?)null,
        StringSplitOptions.RemoveEmptyEntries));

    private static string Clean(string? value) => value?.Trim() ?? "";
}
