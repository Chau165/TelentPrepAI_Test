using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>
/// Review-by-exception classification for Main Flow 1.
///
/// Machine classification is deliberately distinct from human decisions:
/// - AUTO_CHECKED: a bounded deterministic check completed with sufficient
///   source evidence and no detected conflict in that check's scope
///   (whole-claim exact source text, or a citation identical to a persisted
///   source snippet). Partial matches never pass automatically.
/// - NEEDS_REVIEW: missing, ambiguous, incomplete or inconclusive evidence.
/// - BLOCKING: confirmed contradiction, empty required content, invalid
///   essential structure, or another material academic-integrity blocker.
/// - RESOLVED / ACCEPTED: an explicit human decision persisted with actor,
///   timestamp and note. ACCEPTED never fabricates a VERIFIED outcome.
/// - NON_SOURCE: generated page identifiers and formula-like strings that
///   DeepTutor emits in the citation field. They are educational content or
///   internal identifiers, not source references; real provenance stays
///   available through evidence pointers, matches and coverage.
/// </summary>
public static class BlueprintReviewCategories
{
    public const string AutoChecked = "AUTO_CHECKED";
    public const string NeedsReview = "NEEDS_REVIEW";
    public const string Blocking = "BLOCKING";
    public const string Resolved = "RESOLVED";
    public const string Accepted = "ACCEPTED";
    public const string NonSource = "NON_SOURCE";
}

public sealed record ReviewExceptionItem(
    string Kind,
    Guid LessonId,
    string LessonTitle,
    string Reference,
    string Category,
    string Reason,
    string? BlockId = null,
    string? SourceFile = null,
    int? PdfPage = null,
    string? Excerpt = null,
    string? ClaimText = null,
    string? SourceReference = null)
{
    public string[] RelatedChecks { get; init; } = [];
    public Guid? SourceId { get; init; }
    public string[] CandidateBlockIds { get; init; } = [];
}

public sealed record BlueprintReviewSummary(
    int LessonCount,
    int SkillCount,
    int UniqueReferenceCount,
    int ClaimTotal,
    int ClaimAutoChecked,
    int ClaimResolved,
    int ClaimNeedsReview,
    int ClaimBlocking,
    int CitationTotal,
    int CitationAutoChecked,
    int CitationResolved,
    int CitationAccepted,
    int CitationNeedsReview,
    int CitationBlocking,
    int NonSourceCount,
    int UnresolvedExceptionCount,
    int BlockingCount,
    bool RegulationApplicable,
    bool RegulationSatisfied,
    bool CanApprove,
    bool CanPublish,
    int RequiredHumanDecisionCount,
    int AdvisoryCount,
    IReadOnlyList<ReviewExceptionItem> Exceptions)
{
    public ReviewExceptionItem[] ExceptionGroups { get; init; } = [];
    public string[] TechnicalFailures { get; init; } = [];
    public int RawFindingCount { get; init; }
    public int AutomaticallyResolvedClaimCount { get; init; }
    public int RequiredHumanDecisionGroupCount { get; init; }
}

public static partial class BlueprintReviewPolicy
{
    // Quality codes handled by per-item classification or by program-level
    // approval instead of the legacy per-lesson BLOCKER path.
    private static readonly HashSet<string> SubsumedQualityCodes = new(StringComparer.Ordinal)
    {
        "CLAIM_EVIDENCE", "CLAIM_PROVENANCE", "CLAIM_VERIFICATION",
        "TAXONOMY_UNRESOLVED", "TAXONOMY_LEGACY_REVIEW", "SKILL_PREREQUISITE_REVIEW",
        "COVERAGE_ASSESSMENT"
    };

    // A lesson note resolves quality warnings only. Claims, citations and source
    // coverage still have their own gates at approval and publication.
    internal static bool HasQualityBlocker(BlueprintLesson lesson, bool provenanceV2)
    {
        var report = LessonQuality.Review(lesson, provenanceV2);
        if (lesson.SchemaVersion == 0) return report.State == "BLOCKED";
        if (report.Issues.Any(i => i.Severity == "BLOCKER" && !SubsumedQualityCodes.Contains(i.Code)))
            return true;
        var claims = BlueprintBook.ClaimsForReview(lesson);
        return claims.Length == 0 || claims.Any(c => ClassifyClaim(c).Category is
            BlueprintReviewCategories.Blocking or BlueprintReviewCategories.NeedsReview);
    }

    [GeneratedRegex(@"(?i)(điểm chuẩn|chỉ tiêu tuyển sinh|quy chế tuyển sinh|phương thức tuyển sinh|điểm xét tuyển|điều kiện xét tuyển|tuyển sinh lớp|kỳ thi tuyển sinh)")]
    private static partial Regex RegulationClaimRegex();

    [GeneratedRegex(@"(?i)^(pg_[0-9a-z]+|page_[0-9a-z]+)$")]
    private static partial Regex GeneratedPageIdRegex();

    [GeneratedRegex(@"(?i)(trang|page|pdf|sgk|sách|tài liệu|giáo trình|https?://|quyết định|điều\s*\d|chương\s*\d|bài\s*\d)")]
    private static partial Regex SourceLocatorRegex();

    [GeneratedRegex(@"(=|\^|[²³√∑∫≤≥≠±×÷π∞⟂∥]|\\\(|\\\[|\$[^$]+\$)")]
    private static partial Regex FormulaLikeRegex();

    public static bool IsGeneratedPageId(string? text, BlueprintLesson? lesson = null)
    {
        var value = text?.Trim() ?? "";
        if (GeneratedPageIdRegex().IsMatch(value)) return true;
        return lesson is not null && value.Length > 0 && value == lesson.Page.Trim()
            && lesson.Page.Trim().StartsWith("pg_", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsFormulaLikeCitation(string? text)
    {
        var value = text?.Trim() ?? "";
        if (value.Length == 0 || value.Length > 200) return false;
        if (SourceLocatorRegex().IsMatch(value)) return false;
        return FormulaLikeRegex().IsMatch(value);
    }

    public static bool IsNonSourceCitation(BlueprintLesson lesson, string? text) =>
        IsGeneratedPageId(text, lesson) || IsFormulaLikeCitation(text);

    private static string Compact(string s) => Regex.Replace(s.Normalize().ToLowerInvariant(), @"\s+", "");

    private static bool HasAudit(Guid? by, DateTime? at, string? note) =>
        by is { } actor && actor != Guid.Empty && at is { } when && at <= DateTime.UtcNow.AddMinutes(1)
        && !string.IsNullOrWhiteSpace(note) && note.Trim().Length <= 2000;

    /// <summary>Deterministic textual resolution against persisted source snippets only.</summary>
    public static bool IsAutoCheckedCitation(BlueprintLesson lesson, BlueprintCitationEvidence citation)
    {
        var text = Compact(citation.Text);
        if (text.Length < 8) return false;
        if (lesson.SourceManifest is { } manifest)
            return manifest.SourceHash == lesson.Hash && manifest.SourceId == lesson.SourceId.ToString("D") &&
                manifest.ManifestHash == SourceCoverageManifest.ComputeManifestHash(manifest.ManifestVersion, manifest.SourceHash, manifest.Items) &&
                (citation.Text.Trim() == lesson.File || manifest.Items.Any(i => Compact(i.RawText).Contains(text, StringComparison.Ordinal)));
        var snippets = lesson.Matches.Select(m => m.Snippet)
            .Concat(lesson.Coverage.Select(c => c.Excerpt))
            .Concat(lesson.SourceAnchors.Select(a => LessonBlock.Field(a, "snippet")))
            .Concat(lesson.Blocks.SelectMany(b => b.SourceAnchors.Select(a => LessonBlock.Field(a, "snippet"))));
        foreach (var snippet in snippets)
        {
            // Exact textual identity only: similarity/containment must not
            // establish a valid source location.
            var compact = Compact(snippet ?? "");
            if (compact.Length >= 8 && compact == text) return true;
        }
        return false;
    }

    public static (string Category, string Reason) ClassifyCitation(BlueprintLesson lesson, BlueprintCitationEvidence citation)
    {
        var text = citation.Text?.Trim() ?? "";
        if (IsGeneratedPageId(text, lesson))
            return (BlueprintReviewCategories.NonSource,
                "Mã trang do hệ thống AI tạo, không phải số trang PDF gốc. Dùng trang PDF suy ra từ bằng chứng đối chiếu khi có.");
        if (citation.Status == "VERIFIED" && HasAudit(citation.ReviewedBy, citation.ReviewedAt, citation.Note)
            && !string.IsNullOrWhiteSpace(citation.Evidence))
            return (BlueprintReviewCategories.Resolved, "Quản lý học thuật đã xác minh kèm bằng chứng đối chiếu.");
        if (citation.Status == "ACCEPTED_UNRESOLVED" && HasAudit(citation.ReviewedBy, citation.ReviewedAt, citation.Note))
            return (BlueprintReviewCategories.Accepted, "Quản lý học thuật đã chấp nhận ngoại lệ chưa xác minh và ghi nhận lý do.");
        if (IsFormulaLikeCitation(text))
            return (BlueprintReviewCategories.NonSource,
                "Chuỗi công thức được sinh như trích dẫn. Nội dung công thức được giữ làm nội dung học liệu và liên kết tới nguồn gốc thật qua bằng chứng đối chiếu của bài.");
        if (IsAutoCheckedCitation(lesson, citation))
            return (BlueprintReviewCategories.AutoChecked,
                "Đối chiếu văn bản xác định được trích dẫn trong đoạn nguồn đã lưu của tài liệu này.");
        if (citation.Status == "VERIFIED")
            return (BlueprintReviewCategories.NeedsReview, "Trích dẫn ghi đã xác minh nhưng thiếu bằng chứng hoặc ghi chú kiểm toán.");
        return (BlueprintReviewCategories.NeedsReview,
            "Chưa đối chiếu được trích dẫn với đoạn nguồn. Mở tài liệu gốc để chọn bằng chứng hoặc ghi nhận ngoại lệ.");
    }

    public static bool IsAutoCheckedClaim(BlueprintClaimEvidence claim)
    {
        if (claim.AcademicGateStatus == "VERIFIED") return true;
        if (claim.MachineResult is "INCORRECT" or "INCONCLUSIVE") return false;
        // Only whole-claim exact source text (SOURCE_EXACT is assigned solely
        // when the entire claim text equals a manifest-verified source
        // snippet) may pass automatically. A matching excerpt inside a
        // paraphrase does not prove the whole claim correct.
        return claim.Origin == "SOURCE_EXACT" && claim.EvidencePointers.Any(p =>
                p.Kind is "PDF_PAGE" or "SOURCE_ANCHOR" or "LESSON_ANCHOR");
    }

    public static bool IsHumanResolvedClaim(BlueprintClaimEvidence claim) =>
        claim.AcademicGateStatus == "EXCEPTION"
        || (claim.Origin != "UNVERIFIED" && claim.ReviewerDecision == "SUPPORTED" && claim.VerificationStatus == "HUMAN_EXCEPTION"
            && HasAudit(claim.ReviewedBy, claim.ReviewedAt, claim.Note)
            && !string.IsNullOrWhiteSpace(claim.SourceReference)
            && !string.IsNullOrWhiteSpace(claim.SourcePage)
            && !string.IsNullOrWhiteSpace(claim.SourceExcerpt));

    public static (string Category, string Reason) ClassifyClaim(
        BlueprintClaimEvidence claim, IReadOnlyCollection<QualityIssue>? blockIssues = null)
    {
        if (string.IsNullOrWhiteSpace(claim.ClaimText))
            return (BlueprintReviewCategories.Blocking, "Nội dung bắt buộc trống.");
        if (claim.MachineResult == "INCORRECT")
            return (BlueprintReviewCategories.Blocking, "Kiểm tra máy xác định nội dung sai (INCORRECT).");
        if (claim.ReviewerDecision == "CONTRADICTED")
            return (BlueprintReviewCategories.Blocking, "Nội dung mâu thuẫn với bằng chứng nguồn; cần sửa nội dung hoặc tạo lại.");
        if (blockIssues is not null && blockIssues.Any(i => i.Severity == "BLOCKER"))
            return (BlueprintReviewCategories.Blocking,
                "Còn lỗi chặn ở khối này: " + string.Join(", ", blockIssues.Where(i => i.Severity == "BLOCKER").Select(i => i.Code).Distinct().Take(4)) + ".");
        if (IsAutoCheckedClaim(claim))
            return (BlueprintReviewCategories.AutoChecked,
                AcademicAutoValidator.ValidRecord(claim)
                    ? "Đã xác minh độc lập nội dung với bằng chứng nguồn trong phạm vi kiểm tra; không phát hiện mâu thuẫn."
                    : "Đã đối chiếu tự động với văn bản nguồn đúng nguyên văn trong phạm vi kiểm tra văn bản; không phát hiện mâu thuẫn.");
        if (IsHumanResolvedClaim(claim))
            return (BlueprintReviewCategories.Resolved, "Quản lý học thuật đã chấp nhận ngoại lệ có căn cứ và ghi chú riêng.");
        if (claim.ReviewerDecision is "INSUFFICIENT" or "NOT_VERIFIABLE")
            return (BlueprintReviewCategories.NeedsReview, "Bằng chứng được ghi nhận là chưa đủ hoặc không thể xác minh; cần bổ sung căn cứ.");
        if (claim.Origin == "UNVERIFIED" && !claim.EvidencePointers.Any(p => p.Kind != "BLOCK_TEXT"))
            return (BlueprintReviewCategories.NeedsReview, "Chưa xác định được nguồn gốc hay đoạn nguồn liên quan.");
        return (BlueprintReviewCategories.NeedsReview,
            "Máy chưa xác lập được hỗ trợ ngữ nghĩa từ nguồn; cần quản lý đối chiếu trực tiếp với tài liệu gốc.");
    }

    public static bool RegulationApplicable(string? sourceReference, IEnumerable<BlueprintLesson> rows)
    {
        if (!string.IsNullOrWhiteSpace(sourceReference)) return true;
        var lessons = rows.ToList();
        if (lessons.Count == 0) return true; // Unknown applicability must not bypass the gate.
        foreach (var lesson in lessons)
        {
            var text = lesson.Body + "\n" + string.Join("\n", lesson.Blocks.Select(b => b.EditedText ?? b.Text));
            if (RegulationClaimRegex().IsMatch(text)) return true;
        }
        return false;
    }

    public static bool RegulationSatisfied(BlueprintRuleSourceEvidence source, string schoolName, string? provinceCode, short year)
    {
        try { BlueprintPublicationPolicy.ValidateRuleSource(source, schoolName, provinceCode, year); return true; }
        catch (AcademicValidationException) { return false; }
    }

    public static BlueprintReviewSummary Build(
        BlueprintLesson[] rows,
        BlueprintRuleSourceEvidence? ruleSource,
        string schoolName,
        string? provinceCode,
        short year,
        bool provenanceV2 = true)
    {
        var exceptions = new List<ReviewExceptionItem>();
        // Legacy coverage targets are stored per lesson but describe one source
        // item; group them by verified identity so the same target is not
        // counted once per lesson.
        var coverageByKey = new Dictionary<string, ReviewExceptionItem>(StringComparer.Ordinal);
        var references = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var skills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int claimTotal = 0, claimAuto = 0, claimResolved = 0, claimNeeds = 0, claimBlocking = 0;
        int citationTotal = 0, citationAuto = 0, citationResolved = 0, citationAccepted = 0, citationNeeds = 0, citationBlocking = 0, nonSource = 0;

        foreach (var lesson in rows)
        {
            foreach (var skill in BlueprintBook.SkillsForLesson(lesson))
                if (!string.IsNullOrWhiteSpace(skill.Name))
                    skills.Add($"{lesson.Domain.Trim()}|{lesson.Topic.Trim()}|{skill.Name.Trim()}");

            var report = LessonQuality.Review(lesson, provenanceV2);
            var issuesByBlock = report.Issues
                .GroupBy(i => i.BlockId, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
            var claimsForLesson = BlueprintBook.ClaimsForReview(lesson);

            // Structure completeness is a blocking requirement; taxonomy
            // confirmation itself is subsumed by program-level approval.
            var structureMissing = new List<string>();
            if (string.IsNullOrWhiteSpace(lesson.Domain)) structureMissing.Add("mạch kiến thức");
            if (string.IsNullOrWhiteSpace(lesson.Topic)) structureMissing.Add("chủ đề");
            if (BlueprintBook.SkillsForLesson(lesson).All(s => string.IsNullOrWhiteSpace(s.Name))) structureMissing.Add("kỹ năng");
            if (string.IsNullOrWhiteSpace(lesson.Objective) && BlueprintBook.SkillsForLesson(lesson).All(s => s.Objectives.All(string.IsNullOrWhiteSpace)))
                structureMissing.Add("mục tiêu");
            if (structureMissing.Count > 0)
                exceptions.Add(new("STRUCTURE", lesson.Id, lesson.Title, lesson.Title,
                    BlueprintReviewCategories.Blocking, "Thiếu cấu trúc bắt buộc: " + string.Join(", ", structureMissing) + ".",
                    SourceFile: lesson.File));
            else if (lesson.SchemaVersion > 0 && (lesson.TaxonomyStatus != "APPROVED"
                     || lesson.TaxonomyReviewedBy is null || lesson.TaxonomyReviewedAt is null
                     || string.IsNullOrWhiteSpace(lesson.TaxonomyReviewNote)))
                exceptions.Add(new("TAXONOMY", lesson.Id, lesson.Title, lesson.Title,
                    BlueprintReviewCategories.NeedsReview,
                    "Taxonomy chưa có xác nhận riêng từng bài; quyết định này được bao hàm khi Quản lý học thuật phê duyệt toàn chương trình.",
                    SourceFile: lesson.File));

            if (lesson.SkillPrerequisiteProposals.Any(p => p.Status != "APPROVED"))
                exceptions.Add(new("PREREQUISITE", lesson.Id, lesson.Title, lesson.Title,
                    BlueprintReviewCategories.NeedsReview,
                    "Còn đề xuất liên kết tiên quyết giữa kỹ năng chưa được xác nhận riêng; chỉ liên kết đã xác nhận mới được áp dụng khi phê duyệt.",
                    SourceFile: lesson.File));

            foreach (var item in lesson.Coverage)
            {
                if (item.State == "COVERED") continue;
                var category = item.State == "BLOCKED"
                    ? BlueprintReviewCategories.Blocking : BlueprintReviewCategories.NeedsReview;
                var candidate = new ReviewExceptionItem("COVERAGE", Guid.Empty, "", item.Label,
                    category,
                    category == BlueprintReviewCategories.Blocking
                        ? "Mục độ phủ bị đánh giá mâu thuẫn hoặc sai so với nguồn."
                        : "Mục độ phủ chưa được đánh giá đầy đủ ba chiều đối chiếu nguồn, giảng dạy và tính đúng học thuật.",
                    PdfPage: item.PdfPage, Excerpt: item.Excerpt, SourceFile: lesson.File)
                    { SourceId = lesson.SourceId, CandidateBlockIds = item.Blocks };
                var key = $"{lesson.SourceId}|{item.PdfPage}|{item.Label}|{item.Excerpt}";
                if (!coverageByKey.TryGetValue(key, out var existing)
                    || existing.Category != BlueprintReviewCategories.Blocking && category == BlueprintReviewCategories.Blocking)
                    coverageByKey[key] = candidate;
            }

            foreach (var claim in claimsForLesson)
            {
                claimTotal++;
                if (claim.MachineResult != "INCORRECT" && claim.ReviewerDecision != "CONTRADICTED" &&
                    !AcademicAutoValidator.ValidRecord(claim) &&
                    lesson.AutomaticValidationDiagnostics.Any(d => d.StartsWith(claim.BlockId + ":", StringComparison.Ordinal)))
                    continue; // A provider/transport failure is a system diagnostic, not a human academic decision.
                var blockIssues = issuesByBlock.TryGetValue(claim.BlockId, out var found) ? found : null;
                var (category, reason) = ClassifyClaim(claim, blockIssues);
                switch (category)
                {
                    case BlueprintReviewCategories.AutoChecked: claimAuto++; break;
                    case BlueprintReviewCategories.Resolved: claimResolved++; break;
                    case BlueprintReviewCategories.Blocking: claimBlocking++; break;
                    default: claimNeeds++; break;
                }
                if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                {
                    var pointer = claim.EvidencePointers.FirstOrDefault(p => p.PdfPage is not null);
                    exceptions.Add(new("CLAIM", lesson.Id, lesson.Title, claim.BlockId, category, reason,
                        BlockId: claim.BlockId, SourceFile: lesson.File, PdfPage: pointer?.PdfPage,
                        Excerpt: pointer?.Quote ?? claim.SourceExcerpt, ClaimText: claim.ClaimText,
                        SourceReference: claim.SourceReference ?? lesson.File));
                }
            }

            foreach (var citation in BlueprintBook.CitationsForReview(lesson))
            {
                var (category, reason) = ClassifyCitation(lesson, citation);
                if (category == BlueprintReviewCategories.NonSource) { nonSource++; continue; }
                citationTotal++;
                references.Add(citation.Text.Trim());
                switch (category)
                {
                    case BlueprintReviewCategories.AutoChecked: citationAuto++; break;
                    case BlueprintReviewCategories.Resolved: citationResolved++; break;
                    case BlueprintReviewCategories.Accepted: citationAccepted++; break;
                    case BlueprintReviewCategories.Blocking: citationBlocking++; break;
                    default: citationNeeds++; break;
                }
                if (category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking)
                    exceptions.Add(new("CITATION", lesson.Id, lesson.Title, citation.Text, category, reason,
                        SourceFile: lesson.File, Excerpt: citation.Evidence));
            }

            // Remaining quality issues: blockers block; review-level issues
            // stay actionable unless a persisted lesson resolution exists.
            foreach (var issue in report.Issues)
            {
                if (SubsumedQualityCodes.Contains(issue.Code)) continue;
                if (issue.Severity != "BLOCKER" && lesson.AutomaticValidationDiagnostics.Any(d => d.StartsWith(issue.BlockId + ":", StringComparison.Ordinal))) continue;
                // A valid, source-bound semantic verdict resolves only the older
                // text-match warning for the same block. Keep the underlying
                // quality report and every independent or blocking issue intact.
                if (issue.Severity == "REVIEW" && (issue.Code is "NO_EVIDENCE" or "PARTIAL_SUPPORT") &&
                    claimsForLesson.FirstOrDefault(c => c.BlockId == issue.BlockId) is { } verified &&
                    (verified.ReviewerDecision is "UNREVIEWED" or "SUPPORTED") &&
                    AcademicAutoValidator.ValidRecord(verified) &&
                    AcademicAutoValidator.BoundTo(lesson, lesson.Blocks.FirstOrDefault(b => b.Id == issue.BlockId), verified) &&
                    (!issuesByBlock.TryGetValue(issue.BlockId, out var blockIssues) || blockIssues.All(i => i.Severity != "BLOCKER")))
                    continue;
                if (issue.Severity == "BLOCKER")
                    exceptions.Add(new("QUALITY", lesson.Id, lesson.Title, $"{issue.BlockId}/{issue.Code}",
                        BlueprintReviewCategories.Blocking, issue.Evidence, BlockId: issue.BlockId, SourceFile: lesson.File));
                else if (issue.Severity == "REVIEW" && lesson.Resolution is null)
                    exceptions.Add(new("QUALITY", lesson.Id, lesson.Title, $"{issue.BlockId}/{issue.Code}",
                        BlueprintReviewCategories.NeedsReview, issue.Evidence, BlockId: issue.BlockId, SourceFile: lesson.File));
            }
        }

        exceptions.AddRange(coverageByKey.Values);
        foreach (var source in rows.Where(r => r.SourceManifest is not null).GroupBy(r => r.SourceId))
        {
            var first = source.First();
            var manifest = first.SourceManifest!.Evaluate(source.ToArray());
            foreach (var item in manifest.Items.Where(i => i.ContentType is "EXERCISE" or "ANSWER" or "OBJECTIVE" or "EXAMPLE" &&
                         i.State != SourceCoverageManifest.Covered && i.State != SourceCoverageManifest.IntentionallyExcluded))
            {
                // Candidate text matches do not establish which lesson owns an obligation.
                // A unique, independently bound claim pointer can establish a relation;
                // otherwise keep the finding at document level.
                var related = source.Where(lesson => BlueprintBook.ClaimsForReview(lesson).Any(claim =>
                    AcademicAutoValidator.ValidRecord(claim) &&
                    AcademicAutoValidator.BoundTo(lesson, lesson.Blocks.FirstOrDefault(b => b.Id == claim.BlockId), claim) &&
                    claim.EvidencePointers.Any(p => p.Reference == item.ItemId && p.PdfPage == item.PdfPage))).ToArray();
                var owner = related.Length == 1 ? related[0] : null;
                exceptions.Add(new("SOURCE_COVERAGE", owner?.Id ?? Guid.Empty, owner?.Title ?? "", item.ItemId,
                    BlueprintReviewCategories.NeedsReview, $"Nghĩa vụ {item.ContentType}: {item.State}. Chưa xác lập đầy đủ độ phủ giảng dạy và tính đúng.",
                    SourceFile: first.File, PdfPage: item.PdfPage, Excerpt: item.RawText)
                    { SourceId = source.Key, CandidateBlockIds = item.CoveredByBlockIds });
            }
        }

        var applicable = RegulationApplicable(ruleSource?.Reference, rows);
        var satisfied = !applicable || (ruleSource is not null
            && RegulationSatisfied(ruleSource, schoolName, provinceCode, year));
        if (applicable && !satisfied)
            exceptions.Add(new("REGULATION", Guid.Empty, "", "Nguồn quy chế",
                BlueprintReviewCategories.Blocking,
                "Chương trình có căn cứ quy chế áp dụng nhưng chưa có rà soát nguồn quy chế hợp lệ."));

        var unresolved = exceptions.Where(e => e.Category is BlueprintReviewCategories.NeedsReview or BlueprintReviewCategories.Blocking).ToList();
        var blocking = unresolved.Where(e => e.Category == BlueprintReviewCategories.Blocking).ToList();
        // Advisory exceptions subsumed by the explicit program-level approval
        // action itself (taxonomy/prerequisite confirmations and legacy
        // coverage assessments whose manifest gate is enforced separately).
        var approvalAdvisory = new HashSet<string>(StringComparer.Ordinal) { "TAXONOMY", "PREREQUISITE", "COVERAGE" };
        var approvalBlockingExceptions = unresolved.Where(e =>
            e.Category == BlueprintReviewCategories.Blocking
            || (e.Category == BlueprintReviewCategories.NeedsReview && !approvalAdvisory.Contains(e.Kind))).ToList();
        var technical = rows.SelectMany(r => r.AutomaticValidationDiagnostics).Distinct().ToArray();
        var groups = unresolved.GroupBy(e => e.BlockId is { Length: > 0 }
            ? $"block:{e.LessonId}/{e.BlockId}" : $"{e.Kind}:{e.SourceFile}:{e.PdfPage}:{e.Reference}")
            .Select(g =>
            {
                var primary = g.OrderBy(e => e.Kind == "CLAIM" ? 0 : 1).First();
                return primary with { Category = g.Any(e => e.Category == BlueprintReviewCategories.Blocking)
                    ? BlueprintReviewCategories.Blocking : primary.Category,
                    RelatedChecks = g.Select(e => e.Kind + ":" + e.Reference + " — " + e.Reason).ToArray() };
            }).ToArray();

        return new BlueprintReviewSummary(
            LessonCount: rows.Length,
            SkillCount: skills.Count,
            UniqueReferenceCount: references.Count,
            ClaimTotal: claimTotal,
            ClaimAutoChecked: claimAuto,
            ClaimResolved: claimResolved,
            ClaimNeedsReview: claimNeeds,
            ClaimBlocking: claimBlocking,
            CitationTotal: citationTotal,
            CitationAutoChecked: citationAuto,
            CitationResolved: citationResolved,
            CitationAccepted: citationAccepted,
            CitationNeedsReview: citationNeeds,
            CitationBlocking: citationBlocking,
            NonSourceCount: nonSource,
            UnresolvedExceptionCount: unresolved.Count,
            BlockingCount: blocking.Count,
            RegulationApplicable: applicable,
            RegulationSatisfied: satisfied,
            CanApprove: rows.Length > 0 && approvalBlockingExceptions.Count == 0 && technical.Length == 0,
            CanPublish: rows.Length > 0 && approvalBlockingExceptions.Count == 0 && citationAccepted == 0 && technical.Length == 0,
            RequiredHumanDecisionCount: unresolved.Count - unresolved.Count(e =>
                e.Category == BlueprintReviewCategories.NeedsReview && approvalAdvisory.Contains(e.Kind)),
            AdvisoryCount: unresolved.Count(e =>
                e.Category == BlueprintReviewCategories.NeedsReview && approvalAdvisory.Contains(e.Kind)),
            Exceptions: unresolved)
        { ExceptionGroups = groups, TechnicalFailures = technical, RawFindingCount = unresolved.Count,
            AutomaticallyResolvedClaimCount = claimAuto, RequiredHumanDecisionGroupCount = groups.Count(e =>
                e.Category == BlueprintReviewCategories.Blocking || !approvalAdvisory.Contains(e.Kind)) };
    }

    /// <summary>Authoritative server gate for program approval / publication.</summary>
    public static void RequireReady(
        BlueprintLesson[] rows,
        BlueprintRuleSourceEvidence? ruleSource,
        string schoolName,
        string? provinceCode,
        short year,
        bool publish,
        bool provenanceV2 = true)
    {
        if (rows.Length == 0)
            throw new AcademicValidationException("Bản thiết kế chưa có bài học.");
        var summary = Build(rows, ruleSource, schoolName, provinceCode, year, provenanceV2);
        if (summary.TechnicalFailures.Length > 0)
            throw new AcademicValidationException("Kiểm định tự động còn lỗi kỹ thuật. Cần hệ thống xử lý trước khi phê duyệt.");
        var blocking = summary.Exceptions.Where(e => e.Category == BlueprintReviewCategories.Blocking).ToList();
        if (blocking.Count > 0)
            throw new AcademicValidationException(
                "Còn lỗi chặn học thuật: " + string.Join("; ", blocking.Take(4).Select(e =>
                    string.IsNullOrWhiteSpace(e.LessonTitle) ? e.Reference : $"{e.LessonTitle} · {e.Reference}")) + ".");
        var advisory = new HashSet<string>(StringComparer.Ordinal) { "TAXONOMY", "PREREQUISITE", "COVERAGE" };
        var unresolved = summary.Exceptions.Where(e =>
            e.Category == BlueprintReviewCategories.NeedsReview && !advisory.Contains(e.Kind)).ToList();
        if (unresolved.Count > 0)
            throw new AcademicValidationException(
                "Còn nội dung cần rà soát trước khi phê duyệt: " + string.Join("; ", unresolved.Take(4).Select(e =>
                    $"{e.LessonTitle} · {e.Reference}")) + ".");
        if (publish && summary.CitationAccepted > 0)
            throw new AcademicValidationException(
                "Còn trích dẫn được chấp nhận ở trạng thái chưa xác minh; cần xác minh hoặc đối chiếu đủ trước khi xuất bản.");
    }
}
