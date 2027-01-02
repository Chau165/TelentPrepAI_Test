namespace TPAI.Module.ExamReadiness.Academic;

public sealed record BlueprintRuleSourceEvidence(
    string SourceType,
    string ScopeType,
    short AcademicYear,
    string? TargetSchoolName,
    string? ProvinceCode,
    string? Reference,
    string? Evidence,
    string Decision,
    Guid? ReviewedBy,
    DateTime? ReviewedAt,
    string? Note);

public sealed record BlueprintCitationEvidence(
    string Text,
    string Status,
    string? Evidence,
    Guid? ReviewedBy,
    DateTime? ReviewedAt,
    string? Note);

public static class BlueprintPublicationPolicy
{
    public static void ValidatePublication(
        BlueprintRuleSourceEvidence source,
        string schoolName,
        string? provinceCode,
        short year,
        IReadOnlyCollection<BlueprintCitationEvidence> citations,
        int flowCount,
        int approvedFlowCount)
    {
        if (flowCount < 1 || approvedFlowCount != flowCount)
            throw new AcademicValidationException("Cần duyệt đầy đủ các môn của kỳ thi trước khi xuất bản.");
        ValidateRuleSource(source, schoolName, provinceCode, year);
        if (citations.Count == 0)
            throw new AcademicValidationException("Bản thiết kế chưa có trích dẫn để rà soát.");
        foreach (var citation in citations) ValidateCitationForPublication(citation);
    }

    public static void ValidateRuleSource(BlueprintRuleSourceEvidence source, string schoolName, string? provinceCode, short year)
    {
        if (source.AcademicYear is < 2020 or > 2100 || source.AcademicYear != year)
            throw new AcademicValidationException("Năm áp dụng nguồn quy chế không khớp hồ sơ.");

        var scopeMatches = source.ScopeType switch
        {
            "SCHOOL" => Same(source.TargetSchoolName, schoolName) && Same(source.ProvinceCode, provinceCode),
            "PROVINCE" => string.IsNullOrWhiteSpace(source.TargetSchoolName) && Same(source.ProvinceCode, provinceCode),
            _ => false
        };
        if (!scopeMatches) throw new AcademicValidationException("Phạm vi nguồn quy chế không khớp trường hoặc tỉnh.");

        if (source.Decision is not ("VERIFIED" or "ACCEPTED_UNRESOLVED") ||
            source.ReviewedBy is null || source.ReviewedBy == Guid.Empty ||
            source.ReviewedAt is null || source.ReviewedAt > DateTime.UtcNow.AddMinutes(1) ||
            !Has(source.Note, 2000) || !Has(source.Reference, 1000))
            throw new AcademicValidationException("Cần quyết định rà soát nguồn quy chế có người duyệt, thời điểm và ghi chú.");

        if (source.Decision == "VERIFIED")
        {
            if (source.SourceType is not ("OFFICIAL_DOCUMENT" or "OFFICIAL_URL") || !Has(source.Evidence, 2000))
                throw new AcademicValidationException("Nguồn đã xác minh cần loại nguồn chính thức và bằng chứng đối chiếu.");
            if (source.SourceType == "OFFICIAL_URL")
            {
                if (!Uri.TryCreate(source.Evidence, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
                    throw new AcademicValidationException("Bằng chứng URL nguồn chính thức không hợp lệ.");
            }
        }
        else if (source.SourceType is not ("UNSPECIFIED" or "OFFICIAL_DOCUMENT" or "OFFICIAL_URL" or "OTHER"))
        {
            throw new AcademicValidationException("Loại nguồn quy chế không được hỗ trợ.");
        }
    }

    public static void ValidateCitation(BlueprintCitationEvidence citation)
    {
        if (!Has(citation.Text, 2000) || citation.Status is not ("VERIFIED" or "ACCEPTED_UNRESOLVED") ||
            citation.ReviewedBy is null || citation.ReviewedBy == Guid.Empty ||
            citation.ReviewedAt is null || citation.ReviewedAt > DateTime.UtcNow.AddMinutes(1) ||
            !Has(citation.Note, 2000))
            throw new AcademicValidationException("Mỗi trích dẫn cần quyết định của Quản lý học thuật, thời điểm và ghi chú.");

        if (citation.Status == "VERIFIED" && !Has(citation.Evidence, 2000))
            throw new AcademicValidationException("Trích dẫn đã xác minh cần bằng chứng đối chiếu.");
    }

    public static void ValidateCitationForPublication(BlueprintCitationEvidence citation)
    {
        ValidateCitation(citation);
        if (citation.Status != "VERIFIED")
            throw new AcademicValidationException("Trích dẫn ACCEPTED_UNRESOLVED còn chưa xác minh và không đủ điều kiện xuất bản.");
    }

    private static readonly HashSet<string> AllowedOrigins =
        new(StringComparer.Ordinal) { "SOURCE_EXACT", "SOURCE_PARAPHRASED", "SOURCE_DERIVED", "AI_ENRICHMENT", "UNVERIFIED" };
    private static readonly HashSet<string> AllowedVerificationStatuses =
        new(StringComparer.Ordinal) { "UNREVIEWED", "NEEDS_REVIEW", "HUMAN_EXCEPTION", "CONTRADICTED", "INSUFFICIENT", "NOT_VERIFIABLE" };

    public static void ValidateClaimReview(BlueprintClaimEvidence claim)
    {
        if (!Has(claim.BlockId, 200) || !Has(claim.ClaimText, 100000) || claim.SourceId == Guid.Empty ||
            claim.MachineResult is not ("NOT_RUN" or "VERIFIED" or "INCORRECT" or "INCONCLUSIVE") ||
            claim.ReviewerDecision is not ("SUPPORTED" or "CONTRADICTED" or "INSUFFICIENT" or "NOT_VERIFIABLE") ||
            claim.ReviewedBy is null || claim.ReviewedBy == Guid.Empty || claim.ReviewedAt is null ||
            claim.ReviewedAt > DateTime.UtcNow.AddMinutes(1) || !Has(claim.Note, 2000))
            throw new AcademicValidationException("Claim cần mã block, nội dung, kết quả người duyệt và dấu vết kiểm toán riêng.");
        // Prevent human SUPPORTED -> machine VERIFIED conflation without a real verifier record hash.
        if (claim.MachineResult == "VERIFIED" &&
            (string.IsNullOrWhiteSpace(claim.MachineVerifierVersion) || claim.MachineContentHash.Length != 64))
            throw new AcademicValidationException("MachineResult=VERIFIED yêu cầu verifier version và SHA-256 content hash độc lập.");
        if (!AllowedOrigins.Contains(claim.Origin))
            throw new AcademicValidationException("Nguồn gốc claim không được hỗ trợ: " + claim.Origin);
        if (claim.VerificationStatus is { Length: > 0 } status && !AllowedVerificationStatuses.Contains(status))
            throw new AcademicValidationException("Trạng thái xác minh claim không được hỗ trợ: " + status);

        if (claim.ReviewerDecision == "SUPPORTED" &&
            (!Has(claim.SourceReference, 1000) || !Has(claim.SourcePage, 200) || !Has(claim.SourceExcerpt, 4000)))
            throw new AcademicValidationException("Claim SUPPORTED cần nguồn, trang hoặc đoạn và nội dung evidence.");
    }

    public static void ValidateClaimForPublication(BlueprintClaimEvidence claim)
    {
        if (AcademicAutoValidator.ValidRecord(claim)) return;
        ValidateClaimReview(claim);
        if (claim.MachineResult == "INCORRECT")
            throw new AcademicValidationException("Không thể xuất bản claim đã bị xác minh máy đánh dấu INCORRECT.");
        if (claim.ReviewerDecision != "SUPPORTED")
            throw new AcademicValidationException("Không thể xuất bản khi claim còn mâu thuẫn, thiếu bằng chứng hoặc chưa xác minh.");
        if (claim.Origin == "UNVERIFIED")
            throw new AcademicValidationException("Không thể xuất bản claim có nguồn gốc UNVERIFIED.");
        if (claim.AcademicGateStatus is not ("VERIFIED" or "EXCEPTION"))
            throw new AcademicValidationException("Chưa có xác minh độc lập hoặc ngoại lệ được ghi nhận.");
    }

    public static void RequireCoverage(BlueprintLesson[] rows)
    {
        foreach (var group in rows.Where(row => row.File.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                     .GroupBy(row => row.SourceId))
        {
            var first = group.First();
            var manifest = first.SourceManifest;
            if (manifest == null || manifest.Truncated || manifest.Items.Length == 0 ||
                manifest.SourceId != first.SourceId.ToString("D") || manifest.BookId != first.Book ||
                !SourceCoverageManifest.IsSupportedVersion(manifest.ManifestVersion) ||
                !string.Equals(manifest.SourceHash, first.Hash, StringComparison.OrdinalIgnoreCase) ||
                manifest.ManifestHash != SourceCoverageManifest.ComputeManifestHash(
                    manifest.ManifestVersion, manifest.SourceHash, manifest.Items) ||
                group.Any(row => row.SourceCoverageManifestHash != manifest.ManifestHash || row.Hash != first.Hash || row.Book != first.Book))
                throw new AcademicValidationException("Thiếu danh mục nguồn PDF hợp lệ.");
            var required = manifest.Evaluate(group.ToArray()).Items.Where(i =>
                i.ContentType is "EXERCISE" or "ANSWER" or "OBJECTIVE" or "EXAMPLE").ToArray();
            if (required.Length == 0 || required.Any(i => i.State != SourceCoverageManifest.Covered &&
                !(i.State == SourceCoverageManifest.IntentionallyExcluded && i.ReviewedBy is Guid actor &&
                  actor != Guid.Empty && i.ReviewedAt <= DateTime.UtcNow && !string.IsNullOrWhiteSpace(i.ReviewNote))))
                throw new AcademicValidationException("Còn mục bắt buộc chưa được đối chiếu với PDF.");
        }
    }

    /// <summary>
    /// Cổng học thuật phía DeepTutor: sách đã biên dịch kỹ thuật nhưng bị
    /// chặn học thuật (thiếu nội dung nguồn bắt buộc, tiên quyết đảo ngược,
    /// câu hỏi hỏng...) không được đưa vào luồng duyệt của TalentPrep.
    /// </summary>
    public static void RequireBookGateNotBlocked(string? academicStatus, string? academicGate, string? blocker = null)
    {
        if (string.Equals(academicStatus, "BLOCKED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(academicStatus, "ACADEMIC_BLOCKED", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(academicGate, "ACADEMIC_BLOCKED", StringComparison.OrdinalIgnoreCase))
        {
            var detail = blocker is { Length: > 0 and <= 160 } &&
                blocker.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-' or '.' or '#' or '/' or '(' or ')' or ' ')
                ? $" Mã lỗi: {blocker}." : "";
            throw new AcademicValidationException(
                $"Sách DeepTutor đã bị chặn học thuật (ACADEMIC_BLOCKED).{detail} Không nạp vào TalentPrep cho đến khi kiểm định đạt.");
        }
    }

    private static bool Has(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
    private static bool Same(string? value, string? expected) =>
        !string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(expected) &&
        string.Equals(value.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
}
