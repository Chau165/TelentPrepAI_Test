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
        new(StringComparer.Ordinal) { "UNREVIEWED", "VERIFIED", "CONTRADICTED", "INSUFFICIENT", "NOT_VERIFIABLE" };

    public static void ValidateClaimReview(BlueprintClaimEvidence claim)
    {
        if (!Has(claim.BlockId, 200) || !Has(claim.ClaimText, 100000) || claim.SourceId == Guid.Empty ||
            claim.MachineResult != "NOT_RUN" || claim.ReviewerDecision is not ("SUPPORTED" or "CONTRADICTED" or "INSUFFICIENT" or "NOT_VERIFIABLE") ||
            claim.ReviewedBy is null || claim.ReviewedBy == Guid.Empty || claim.ReviewedAt is null ||
            claim.ReviewedAt > DateTime.UtcNow.AddMinutes(1) || !Has(claim.Note, 2000))
            throw new AcademicValidationException("Claim cần mã block, nội dung, kết quả người duyệt và dấu vết kiểm toán riêng.");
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
        ValidateClaimReview(claim);
        if (claim.ReviewerDecision != "SUPPORTED")
            throw new AcademicValidationException("Không thể xuất bản khi claim còn mâu thuẫn, thiếu bằng chứng hoặc chưa xác minh.");
        if (claim.Origin == "UNVERIFIED")
            throw new AcademicValidationException("Không thể xuất bản claim có nguồn gốc UNVERIFIED.");
        if (claim.VerificationStatus is { Length: > 0 } verification && verification != "VERIFIED")
            throw new AcademicValidationException("Không thể xuất bản claim chưa được xác minh độc lập.");
        if (claim.VerificationStatus == "VERIFIED")
        {
            if (claim.EvidencePointers.Length == 0)
                throw new AcademicValidationException("Claim đã xác minh cần evidence pointer tới nguồn.");
            if (claim.ReviewHistory.Length == 0)
                throw new AcademicValidationException("Claim đã xác minh cần lịch sử rà soát.");
        }
    }

    private static bool Has(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;
    private static bool Same(string? value, string? expected) =>
        !string.IsNullOrWhiteSpace(value) && !string.IsNullOrWhiteSpace(expected) &&
        string.Equals(value.Trim(), expected.Trim(), StringComparison.OrdinalIgnoreCase);
}
