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
    DETERMINISTIC_NUMERIC_COMPARISON,
    MATH_PARABOLA_ORACLE,
    MATH_QUADRATIC_VIETE_ORACLE,
    MATH_LINEAR_SYSTEM_2X2_ORACLE,
    PHYSICS_OHM_ORACLE,
    PHYSICS_SERIES_ORACLE,
    PHYSICS_PARALLEL_ORACLE,
    PHYSICS_POWER_ORACLE,
    PHYSICS_ENERGY_ORACLE,
    UNIT_CONVERSION_ORACLE
}

public sealed record AcademicHumanOverride(
    Guid Id,
    Guid ItemId,
    string ContentHash,
    Guid ReviewerId,
    string Decision,
    string Reason,
    string SourceReference,
    string SourcePage,
    string SourceExcerpt,
    DateTime CreatedAt);

public interface IAcademicVerificationAuditStore
{
    void AppendVerification(AcademicVerificationRecord record);
    void AppendOverride(AcademicHumanOverride humanOverride);
    IReadOnlyList<AcademicVerificationRecord> GetVerifications(Guid itemId);
    IReadOnlyList<AcademicHumanOverride> GetOverrides(Guid itemId);
}

/// <summary>
/// Thread-safe append-only in-memory store for verification records and hash-scoped human overrides.
/// Overrides never mutate or erase deterministic INCORRECT verification records.
/// </summary>
public sealed class InMemoryAcademicVerificationAuditStore : IAcademicVerificationAuditStore
{
    private readonly object _gate = new();
    private readonly List<AcademicVerificationRecord> _verifications = [];
    private readonly List<AcademicHumanOverride> _overrides = [];

    public void AppendVerification(AcademicVerificationRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        lock (_gate) _verifications.Add(record);
    }

    public void AppendOverride(AcademicHumanOverride humanOverride)
    {
        ArgumentNullException.ThrowIfNull(humanOverride);
        if (humanOverride.ReviewerId == Guid.Empty || string.IsNullOrWhiteSpace(humanOverride.Reason) ||
            humanOverride.ContentHash.Length != 64)
            throw new ArgumentException("Override requires reviewer, reason, and 64-char SHA-256 content hash.");
        lock (_gate)
        {
            var blockedByDeterministic = _verifications.Any(v =>
                v.ItemId == humanOverride.ItemId &&
                string.Equals(v.ContentHash, humanOverride.ContentHash, StringComparison.OrdinalIgnoreCase) &&
                v.Status == AcademicVerificationStatus.INCORRECT);
            if (blockedByDeterministic)
                throw new InvalidOperationException("Cannot override a deterministic INCORRECT verification record.");
            _overrides.Add(humanOverride);
        }
    }

    public IReadOnlyList<AcademicVerificationRecord> GetVerifications(Guid itemId)
    {
        lock (_gate) return _verifications.Where(v => v.ItemId == itemId).ToArray();
    }

    public IReadOnlyList<AcademicHumanOverride> GetOverrides(Guid itemId)
    {
        lock (_gate) return _overrides.Where(o => o.ItemId == itemId).ToArray();
    }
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

    private static string CanonicalUnit(string? unit) => NormalizeUnit(unit).Replace(" ", "").ToLowerInvariant() switch
    {
        "ohm" or "ôn" or "ôm" or "ω" => "Ω",
        "watt" => "W",
        "ampe" => "A",
        "volt" => "V",
        "joule" => "J",
        "giờ" or "gio" => "h",
        "giây" or "giay" => "s",
        "kvnd" or "nghìnđồng" or "nghindong" => "kVND",
        "vnd" or "đồng" or "dong" or "đ" => "VND",
        "kwh" => "kWh",
        "kw" => "kW",
        _ => NormalizeUnit(unit)
    };

    public static decimal? ConvertUnit(decimal value, string fromUnit, string toUnit)
    {
        var fu = CanonicalUnit(fromUnit);
        var tu = CanonicalUnit(toUnit);
        if (string.Equals(fu, tu, StringComparison.OrdinalIgnoreCase)) return value;
        return (fu, tu) switch
        {
            ("kW", "W") => value * 1000m,
            ("W", "kW") => value / 1000m,
            ("h", "s") => value * 3600m,
            ("s", "h") => value / 3600m,
            ("kWh", "J") => value * 3_600_000m,
            ("J", "kWh") => value / 3_600_000m,
            ("kVND", "VND") => value * 1000m,
            ("VND", "kVND") => value / 1000m,
            _ => null
        };
    }

    private static AcademicVerificationRecord MakeOracleRecord(
        Guid itemId, string itemType, string subject, string claim, string? evidenceRef,
        AcademicVerificationMethod method, AcademicVerificationStatus status, string evidence,
        string verifierVersion = "domain-oracle-v1")
    {
        var ts = DateTime.UtcNow;
        var canonical = string.Join("\n", itemId.ToString("D"), itemType, subject, claim, method, status, evidence, verifierVersion);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return new AcademicVerificationRecord(
            itemId, itemType, subject, "ORACLE_DERIVED", null, Clean(evidenceRef),
            method, verifierVersion, status,
            status == AcademicVerificationStatus.INCORRECT ? "CRITICAL" : status == AcademicVerificationStatus.VERIFIED ? "INFO" : "REVIEW",
            status is AcademicVerificationStatus.VERIFIED or AcademicVerificationStatus.INCORRECT ? 1.0 : 0.0,
            ts, hash, evidence);
    }

    public static AcademicVerificationRecord VerifyParabola(
        Guid itemId, decimal a, decimal[] xs, decimal[] claimedYs,
        (decimal X, decimal Y)? point = null, bool? claimedOnGraph = null, string? evidenceRef = null)
    {
        if (a == 0 || xs.Length != claimedYs.Length)
            return MakeOracleRecord(itemId, "PARABOLA", "Math", $"y={a}x^2", evidenceRef,
                AcademicVerificationMethod.MATH_PARABOLA_ORACLE, AcademicVerificationStatus.INCORRECT,
                "Parabola requires a != 0 and matching x/y lengths.");
        for (var i = 0; i < xs.Length; i++)
        {
            var ey = a * xs[i] * xs[i];
            if (ey != claimedYs[i])
                return MakeOracleRecord(itemId, "PARABOLA", "Math", $"y={a}x^2", evidenceRef,
                    AcademicVerificationMethod.MATH_PARABOLA_ORACLE, AcademicVerificationStatus.INCORRECT,
                    $"At x={xs[i]}, expected y={ey}, got {claimedYs[i]}.");
        }
        if (point is { } pt && claimedOnGraph is { } claimed)
        {
            var actual = a * pt.X * pt.X == pt.Y;
            if (actual != claimed)
                return MakeOracleRecord(itemId, "PARABOLA", "Math", $"y={a}x^2", evidenceRef,
                    AcademicVerificationMethod.MATH_PARABOLA_ORACLE, AcademicVerificationStatus.INCORRECT,
                    $"Point ({pt.X},{pt.Y}) membership is {actual}, claimed {claimed}.");
        }
        return MakeOracleRecord(itemId, "PARABOLA", "Math", $"y={a}x^2", evidenceRef,
            AcademicVerificationMethod.MATH_PARABOLA_ORACLE, AcademicVerificationStatus.VERIFIED,
            "All parabola evaluations and point membership match exact oracle.");
    }

    public static AcademicVerificationRecord VerifyQuadraticViete(
        Guid itemId, decimal a, decimal b, decimal c,
        decimal[]? claimedRoots = null, decimal? claimedSum = null,
        decimal? claimedProduct = null, decimal? claimedDiffSq = null, string? evidenceRef = null)
    {
        if (a == 0)
            return MakeOracleRecord(itemId, "QUADRATIC_VIETE", "Math", $"{a}x^2+{b}x+{c}=0", evidenceRef,
                AcademicVerificationMethod.MATH_QUADRATIC_VIETE_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "a must be nonzero.");
        var disc = b * b - 4 * a * c;
        var sum = -b / a;
        var prod = c / a;
        var diffSq = sum * sum - 4 * prod;
        if (claimedRoots is not null)
        {
            if (disc < 0 || claimedRoots.Length == 0 || claimedRoots.Any(r => a * r * r + b * r + c != 0) ||
                (disc > 0 && claimedRoots.Distinct().Count() != 2))
                return MakeOracleRecord(itemId, "QUADRATIC_VIETE", "Math", $"{a}x^2+{b}x+{c}=0", evidenceRef,
                    AcademicVerificationMethod.MATH_QUADRATIC_VIETE_ORACLE, AcademicVerificationStatus.INCORRECT,
                    $"Roots mismatch for discriminant {disc}.");
        }
        if ((claimedSum is { } cs && cs != sum) || (claimedProduct is { } cp && cp != prod) ||
            (claimedDiffSq is { } cd && cd != diffSq))
            return MakeOracleRecord(itemId, "QUADRATIC_VIETE", "Math", $"{a}x^2+{b}x+{c}=0", evidenceRef,
                AcademicVerificationMethod.MATH_QUADRATIC_VIETE_ORACLE, AcademicVerificationStatus.INCORRECT,
                $"Viete mismatch: expected sum={sum}, prod={prod}, diffSq={diffSq}.");
        return MakeOracleRecord(itemId, "QUADRATIC_VIETE", "Math", $"{a}x^2+{b}x+{c}=0", evidenceRef,
            AcademicVerificationMethod.MATH_QUADRATIC_VIETE_ORACLE, AcademicVerificationStatus.VERIFIED,
            $"Verified: delta={disc}, sum={sum}, prod={prod}, diffSq={diffSq}.");
    }

    public static AcademicVerificationRecord VerifyLinearSystem2x2(
        Guid itemId, decimal a1, decimal b1, decimal c1, decimal a2, decimal b2, decimal c2,
        decimal claimedX, decimal claimedY, string? evidenceRef = null)
    {
        var det = a1 * b2 - a2 * b1;
        if (det == 0)
            return MakeOracleRecord(itemId, "LINEAR_SYSTEM_2X2", "Math", "2x2 system", evidenceRef,
                AcademicVerificationMethod.MATH_LINEAR_SYSTEM_2X2_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "Singular system.");
        var ex = (c1 * b2 - c2 * b1) / det;
        var ey = (a1 * c2 - a2 * c1) / det;
        var ok = claimedX == ex && claimedY == ey;
        return MakeOracleRecord(itemId, "LINEAR_SYSTEM_2X2", "Math", "2x2 system", evidenceRef,
            AcademicVerificationMethod.MATH_LINEAR_SYSTEM_2X2_ORACLE,
            ok ? AcademicVerificationStatus.VERIFIED : AcademicVerificationStatus.INCORRECT,
            ok ? $"Verified ({ex}, {ey})." : $"Expected ({ex}, {ey}), got ({claimedX}, {claimedY}).");
    }

    public static AcademicVerificationRecord VerifyOhm(
        Guid itemId, decimal? u, decimal? i, decimal? r, decimal claimedValue, string claimedUnit, string? evidenceRef = null)
    {
        decimal expected;
        string unit;
        if (u is { } uv && r is { } rv && i is null && rv != 0) { expected = uv / rv; unit = "A"; }
        else if (i is { } iv && r is { } rv2 && u is null) { expected = iv * rv2; unit = "V"; }
        else if (u is { } uv2 && i is { } iv2 && r is null && iv2 != 0) { expected = uv2 / iv2; unit = "Ω"; }
        else return MakeOracleRecord(itemId, "OHM_LAW", "Physics", "U=I*R", evidenceRef,
            AcademicVerificationMethod.PHYSICS_OHM_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "Provide exactly two nonzero values.");
        var ok = string.Equals(CanonicalUnit(claimedUnit), unit, StringComparison.OrdinalIgnoreCase) && claimedValue == expected;
        return MakeOracleRecord(itemId, "OHM_LAW", "Physics", "U=I*R", evidenceRef,
            AcademicVerificationMethod.PHYSICS_OHM_ORACLE,
            ok ? AcademicVerificationStatus.VERIFIED : AcademicVerificationStatus.INCORRECT,
            ok ? $"Verified {expected} {unit}." : $"Expected {expected} {unit}, got {claimedValue} {claimedUnit}.");
    }

    public static AcademicVerificationRecord VerifySeriesCircuit(
        Guid itemId, decimal r1, decimal r2, decimal? u, decimal claimedReq, string reqUnit,
        decimal? claimedI = null, string iUnit = "A", string? evidenceRef = null)
    {
        if (r1 <= 0 || r2 <= 0)
            return MakeOracleRecord(itemId, "SERIES_CIRCUIT", "Physics", "R=R1+R2", evidenceRef,
                AcademicVerificationMethod.PHYSICS_SERIES_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "Positive resistances required.");
        var req = r1 + r2;
        if (CanonicalUnit(reqUnit) != "Ω" || claimedReq != req)
            return MakeOracleRecord(itemId, "SERIES_CIRCUIT", "Physics", "R=R1+R2", evidenceRef,
                AcademicVerificationMethod.PHYSICS_SERIES_ORACLE, AcademicVerificationStatus.INCORRECT,
                $"Expected Req={req} Ω, got {claimedReq} {reqUnit}.");
        if (u is { } uv)
        {
            var ei = uv / req;
            if (claimedI is not { } ci || CanonicalUnit(iUnit) != "A" || ci != ei)
                return MakeOracleRecord(itemId, "SERIES_CIRCUIT", "Physics", "R=R1+R2; I=U/R", evidenceRef,
                    AcademicVerificationMethod.PHYSICS_SERIES_ORACLE, AcademicVerificationStatus.INCORRECT,
                    $"Expected I={ei} A, got {claimedI} {iUnit}.");
        }
        return MakeOracleRecord(itemId, "SERIES_CIRCUIT", "Physics", "R=R1+R2", evidenceRef,
            AcademicVerificationMethod.PHYSICS_SERIES_ORACLE, AcademicVerificationStatus.VERIFIED,
            $"Verified Req={req} Ω" + (u is { } v ? $", I={v / req} A." : "."));
    }

    public static AcademicVerificationRecord VerifyParallelResistors(
        Guid itemId, decimal r1, decimal r2, decimal claimedReq, string reqUnit = "Ω", string? evidenceRef = null)
    {
        if (r1 <= 0 || r2 <= 0)
            return MakeOracleRecord(itemId, "PARALLEL_RESISTORS", "Physics", "1/R=1/R1+1/R2", evidenceRef,
                AcademicVerificationMethod.PHYSICS_PARALLEL_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "Positive resistances required.");
        var req = (r1 * r2) / (r1 + r2);
        var ok = CanonicalUnit(reqUnit) == "Ω" && claimedReq == req;
        return MakeOracleRecord(itemId, "PARALLEL_RESISTORS", "Physics", "1/R=1/R1+1/R2", evidenceRef,
            AcademicVerificationMethod.PHYSICS_PARALLEL_ORACLE,
            ok ? AcademicVerificationStatus.VERIFIED : AcademicVerificationStatus.INCORRECT,
            ok ? $"Verified Req={req} Ω." : $"Expected Req={req} Ω, got {claimedReq} {reqUnit}.");
    }

    public static AcademicVerificationRecord VerifyElectricPower(
        Guid itemId, decimal u, decimal i, decimal claimedP, string unit = "W", string? evidenceRef = null)
    {
        var ep = u * i;
        var ok = CanonicalUnit(unit) == "W" && claimedP == ep;
        return MakeOracleRecord(itemId, "ELECTRIC_POWER", "Physics", "P=U*I", evidenceRef,
            AcademicVerificationMethod.PHYSICS_POWER_ORACLE,
            ok ? AcademicVerificationStatus.VERIFIED : AcademicVerificationStatus.INCORRECT,
            ok ? $"Verified P={ep} W." : $"Expected P={ep} W, got {claimedP} {unit}.");
    }

    public static AcademicVerificationRecord VerifyElectricEnergy(
        Guid itemId, decimal powerW, decimal timeH, decimal? claimedKwh, decimal? claimedJ, string? evidenceRef = null)
    {
        if (powerW < 0 || timeH < 0)
            return MakeOracleRecord(itemId, "ELECTRIC_ENERGY", "Physics", "E=P*t", evidenceRef,
                AcademicVerificationMethod.PHYSICS_ENERGY_ORACLE, AcademicVerificationStatus.INCONCLUSIVE, "Non-negative values required.");
        var ekwh = (powerW * timeH) / 1000m;
        var ej = ekwh * 3_600_000m;
        var ok = (claimedKwh is { } ck && ck == ekwh) && (claimedJ is { } cj && cj == ej);
        return MakeOracleRecord(itemId, "ELECTRIC_ENERGY", "Physics", "E=P*t", evidenceRef,
            AcademicVerificationMethod.PHYSICS_ENERGY_ORACLE,
            ok ? AcademicVerificationStatus.VERIFIED : AcademicVerificationStatus.INCORRECT,
            ok ? $"Verified {ekwh} kWh = {ej} J." : $"Expected {ekwh} kWh and {ej} J, got {claimedKwh} kWh and {claimedJ} J.");
    }
}
