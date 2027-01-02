using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record CoverageEntryEvidence(string Label, string BlockId, string AnswerQuote);

public sealed record MachineCoverageVerification(Guid SourceId, string SourceHash, string InputHash,
    string[] BlockIds, string VerifierVersion, string Rationale, DateTime VerifiedAt)
{
    public CoverageEntryEvidence[]? EntryEvidence { get; init; }

    public static string Bind(string excerpt, IEnumerable<BlueprintLesson> lessons, string[] blockIds) => Bind(excerpt, lessons, blockIds, false);
    private static string Bind(string excerpt, IEnumerable<BlueprintLesson> lessons, string[] blockIds, bool legacy) =>
        AcademicAutoValidator.Hash(excerpt + "\n" + string.Join("\n", lessons.SelectMany(l => l.Blocks.Select(b =>
            (Key: l.Page + "/" + b.Id, Value: l.SourceId + "/" + l.Hash + "/" + (b.EditedText ?? b.Text) + "/" + (legacy ? AcademicAutoValidator.LegacyPayloadHash(b) : AcademicAutoValidator.PayloadHash(b)))))
            .Where(b => blockIds.Contains(b.Key)).OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Key + ":" + b.Value)));

    public bool Valid(string excerpt, BlueprintLesson[] lessons)
    {
        if (SourceId == Guid.Empty || SourceHash.Length != 64 ||
            !VerifierVersion.StartsWith(AcademicAutoValidator.Version + "/", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(Rationale) || VerifiedAt > DateTime.UtcNow.AddMinutes(1) ||
            BlockIds.Length == 0 || BlockIds.Distinct().Count() != BlockIds.Length ||
            !BlockIds.All(key => lessons.Any(l => l.SourceId == SourceId && l.Hash == SourceHash && l.Blocks.Any(b =>
                l.Page + "/" + b.Id == key && BlueprintBook.ClaimsForReview(l).Any(c => c.BlockId == b.Id &&
                    AcademicAutoValidator.ValidRecord(c) && AcademicAutoValidator.BoundTo(l, b, c))))) ||
            (InputHash != Bind(excerpt, lessons, BlockIds) && InputHash != Bind(excerpt, lessons, BlockIds, true)))
            return false;
        if (SourceCoverageManifest.AnswerEntryPairs(excerpt).Length < 2) return true;
        if (!VerifierVersion.StartsWith(AcademicAutoValidator.Version + "/" + AcademicAutoValidator.CoveragePolicyVersion + "/",
                StringComparison.Ordinal)) return false;
        var candidates = lessons.SelectMany(lesson => lesson.Blocks.Select(block =>
        {
            var id = lesson.Page + "/" + block.Id;
            var text = block.EditedText ?? block.Text;
            var payload = System.Text.Json.JsonSerializer.SerializeToElement(AcademicAutoValidator.EffectivePayload(block));
            return (id, text, candidate: AcademicAutoValidator.BuildCoverageCandidate(id, block, text, payload));
        })).Where(candidate => BlockIds.Contains(candidate.id, StringComparer.Ordinal));
        return AcademicAutoValidator.MissingCoverageEntryEvidence(excerpt, candidates, EntryEvidence).Length == 0;
    }
}

/// <summary>
/// Bounded diagnostic recorded when coverage verification does not establish full support.
/// Strictly separate from positive <see cref="MachineCoverageVerification"/> evidence and
/// excluded from sealed manifest hashes.
/// </summary>
public sealed record CoverageVerificationDiagnostic(
    string Outcome,
    string Category,
    string Rationale,
    string[] CandidateBlockIds,
    string VerifierVersion,
    DateTime CheckedAt)
{
    public const int MaxRationaleLength = 1000;

    public static string ClassifyCategory(string outcome, string? rationale)
    {
        var normOutcome = (outcome ?? "").Trim().ToLowerInvariant();
        var text = rationale ?? "";
        if (normOutcome == "technical_failure") return "TECHNICAL_FAILURE";
        if (normOutcome == "contradicted") return "CONFLICTING_EVIDENCE";
        if (normOutcome == "insufficient") return "INSUFFICIENT_EVIDENCE";
        if (Regex.IsMatch(text, @"(?i)(?:m\u00e2u\s+thu\u1eabn|tr\u00e1i\s+ng\u01b0\u1ee3c|contradict|conflict)"))
            return "CONFLICTING_EVIDENCE";
        if (Regex.IsMatch(text, @"(?i)(?:thi\u1ebfu|ch\u01b0a\s+c\u00f3|ch\u01b0a\s+d\u1ea1y|b\u1ecf\s+s\u00f3t|missing|absent|omits?|not\s+taught|not\s+covered)"))
            return "MISSING_CONTENT";
        if (Regex.IsMatch(text, @"(?i)(?:kh\u00f4ng\s+\u0111\u1ee7|ch\u01b0a\s+\u0111\u01b0\u1ee3c\s+cung\s+c\u1ea5p|insufficient|not\s+supplied|not\s+provided)"))
            return "INSUFFICIENT_EVIDENCE";
        return "UNRESOLVED_INTERPRETATION";
    }

    public static string BoundRationale(string? rationale)
    {
        var trimmed = (rationale ?? "").Trim();
        return trimmed.Length <= MaxRationaleLength ? trimmed : trimmed[..(MaxRationaleLength - 3)] + "...";
    }
}
