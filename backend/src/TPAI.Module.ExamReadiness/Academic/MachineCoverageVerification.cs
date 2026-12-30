namespace TPAI.Module.ExamReadiness.Academic;

public sealed record MachineCoverageVerification(Guid SourceId, string SourceHash, string InputHash,
    string[] BlockIds, string VerifierVersion, string Rationale, DateTime VerifiedAt)
{
    public static string Bind(string excerpt, IEnumerable<BlueprintLesson> lessons, string[] blockIds) => Bind(excerpt, lessons, blockIds, false);
    private static string Bind(string excerpt, IEnumerable<BlueprintLesson> lessons, string[] blockIds, bool legacy) =>
        AcademicAutoValidator.Hash(excerpt + "\n" + string.Join("\n", lessons.SelectMany(l => l.Blocks.Select(b =>
            (Key: l.Page + "/" + b.Id, Value: l.SourceId + "/" + l.Hash + "/" + (b.EditedText ?? b.Text) + "/" + (legacy ? AcademicAutoValidator.LegacyPayloadHash(b) : AcademicAutoValidator.PayloadHash(b)))))
            .Where(b => blockIds.Contains(b.Key)).OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => b.Key + ":" + b.Value)));

    public bool Valid(string excerpt, BlueprintLesson[] lessons) => SourceId != Guid.Empty && SourceHash.Length == 64 &&
        VerifierVersion.StartsWith(AcademicAutoValidator.Version + "/", StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(Rationale) && VerifiedAt <= DateTime.UtcNow.AddMinutes(1) &&
        BlockIds.Length > 0 && BlockIds.Distinct().Count() == BlockIds.Length &&
        BlockIds.All(key => lessons.Any(l => l.SourceId == SourceId && l.Hash == SourceHash && l.Blocks.Any(b =>
            l.Page + "/" + b.Id == key && BlueprintBook.ClaimsForReview(l).Any(c => c.BlockId == b.Id &&
                AcademicAutoValidator.ValidRecord(c) && AcademicAutoValidator.BoundTo(l, b, c))))) &&
        (InputHash == Bind(excerpt, lessons, BlockIds) || InputHash == Bind(excerpt, lessons, BlockIds, true));
}
