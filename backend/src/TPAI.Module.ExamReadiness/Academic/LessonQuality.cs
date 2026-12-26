using System.Text.Json;
using System.Text.RegularExpressions;
using static TPAI.Module.ExamReadiness.Academic.LessonBlock;

namespace TPAI.Module.ExamReadiness.Academic;

public record QualityIssue(string Code, string Severity, string BlockId, string Evidence);
public record BlockReview(string BlockId, string Origin, SourceMatch[] Evidence)
{
    public string? ProvenanceOrigin { get; init; }
    public string? VerificationStatus { get; init; }
    public string? ProviderName { get; init; }
    public string? ProviderVersion { get; init; }
    public double? Confidence { get; init; }
    public ClaimEvidencePointer[] EvidencePointers { get; init; } = [];
}
public record QualityReport(string State, QualityIssue[] Issues, BlockReview[] Claims);
public record AcademicResolution(Guid Reviewer, DateTime ReviewedAt, string Note);

public static class LessonQuality
{
    internal static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static QualityReport Review(BlueprintLesson row, bool provenanceV2 = true)
    {
        var report = Check(row.Body, row.Blocks, row.GradeNineMath, row.Kb,
            BlueprintBook.SkillsForLesson(row).Select(s => s.Name).ToArray(), row.Matches, row.Coverage,
            row.Domain, row.Topic);
        var conflated = BlueprintBook.SkillsForLesson(row)
            .Where(skill => skill.Objectives is { Length: 1 } objectives &&
                string.Equals(NormalizedLabel(skill.Name), NormalizedLabel(objectives[0]), StringComparison.OrdinalIgnoreCase))
            .Select(skill => skill.Name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var issues = report.Issues.ToList();
        var quizClaims = BlueprintBook.ClaimsForReview(row);
        foreach (var block in row.Blocks.Where(b => b.Type == "quiz" ||
                     (b.Payload.ValueKind == JsonValueKind.Object && b.Payload.TryGetProperty("questions", out _))))
        {
            // Deterministic structural validation first: every question needs
            // text and an answer that exists among its options (when options
            // are present). Structurally invalid quizzes always block.
            if (!QuizStructureValid(block))
            {
                issues.Add(new("QUIZ_UNVERIFIED", "BLOCKER", block.Id,
                    "Câu hỏi thiếu nội dung, đáp án hoặc đáp án không nằm trong các lựa chọn."));
                continue;
            }
            // Structurally valid quizzes still need independent answer
            // verification, resolved through the block's claim evidence
            // (automatic exact-source check or a recorded human exception).
            var quizClaim = quizClaims.FirstOrDefault(c => c.BlockId == block.Id);
            var quizResolved = quizClaim is not null
                && (BlueprintReviewPolicy.IsAutoCheckedClaim(quizClaim)
                    || BlueprintReviewPolicy.IsHumanResolvedClaim(quizClaim));
            if (!quizResolved)
                issues.Add(new("QUIZ_UNVERIFIED", "REVIEW", block.Id,
                    "Câu hỏi đạt cấu trúc nhưng đáp án chưa được kiểm định độc lập với nguồn."));
        }
        foreach (var issue in row.ContractIssues)
            if (!issues.Any(existing => existing.Code == issue.Code && existing.BlockId == issue.BlockId))
                issues.Add(issue);
        var approvedTaxonomyHasAudit = row.TaxonomyStatus == "APPROVED" && row.TaxonomyReviewedBy is not null &&
            row.TaxonomyReviewedBy != Guid.Empty && row.TaxonomyReviewedAt is not null &&
            !string.IsNullOrWhiteSpace(row.TaxonomyReviewNote);
        if (row.SchemaVersion > 0 && (row.TaxonomyStatus is "UNRESOLVED" or "PROPOSED" ||
            row.TaxonomyStatus == "APPROVED" && !approvedTaxonomyHasAudit))
            issues.Add(new("TAXONOMY_UNRESOLVED", "BLOCKER", "lesson",
                $"Cần Quản lý học thuật xác nhận Domain, Topic và Skill. Trạng thái hiện tại: {row.TaxonomyStatus}."));
        else if (row.SchemaVersion > 0 && row.TaxonomyStatus == "LEGACY_REVIEW")
            issues.Add(new("TAXONOMY_LEGACY_REVIEW", "REVIEW", "lesson",
                "Bản cũ chưa có dấu vết duyệt taxonomy; cần người quản lý xác nhận trước khi tiếp tục."));
        if (row.SkillPrerequisiteProposals.Any(proposal => proposal.Status != "APPROVED" || proposal.ReviewedBy is null ||
                proposal.ReviewedBy == Guid.Empty || proposal.ReviewedAt is null || proposal.ReviewedAt > DateTime.UtcNow.AddMinutes(1) ||
                string.IsNullOrWhiteSpace(proposal.Note) || string.IsNullOrWhiteSpace(proposal.Evidence)))
            issues.Add(new("SKILL_PREREQUISITE_REVIEW", "BLOCKER", "lesson",
                "Skill prerequisite cần ánh xạ tường minh, căn cứ và xác nhận của Quản lý học thuật."));
        var claims = BlueprintBook.ClaimsForReview(row);
        if (row.SchemaVersion > 0 && (claims.Length == 0 || claims.Any(claim => claim.ReviewerDecision != "SUPPORTED" ||
                claim.ReviewedBy is null || claim.ReviewedBy == Guid.Empty || claim.ReviewedAt is null ||
                string.IsNullOrWhiteSpace(claim.Note) || string.IsNullOrWhiteSpace(claim.SourceReference) ||
                string.IsNullOrWhiteSpace(claim.SourcePage) || string.IsNullOrWhiteSpace(claim.SourceExcerpt))))
            issues.Add(new("CLAIM_EVIDENCE", "BLOCKER", "lesson",
                "Mỗi claim/block cần evidence gắn với nguồn và quyết định SUPPORTED riêng của Quản lý học thuật."));
        if (provenanceV2 && row.SchemaVersion > 0 && claims.Any(claim => claim.Origin == "UNVERIFIED"))
            issues.Add(new("CLAIM_PROVENANCE", "BLOCKER", "lesson",
                "Có claim/block chưa xác định được nguồn gốc (UNVERIFIED). Không thể phê duyệt hoặc xuất bản."));
        if (claims.Length == 0 || claims.Any(claim => claim.AcademicGateStatus == "BLOCKED"))
            issues.Add(new("CLAIM_VERIFICATION", "BLOCKER", "lesson",
                "Cần xác minh độc lập hoặc ngoại lệ có ghi nhận cho từng nội dung."));
        if (conflated.Length > 0)
            issues.Add(new("SKILL_OBJECTIVE_CONFLATION", "BLOCKER", "lesson",
                $"Skill và learning objective phải được phân tách trước khi phê duyệt: {string.Join(", ", conflated)}"));
        var enrichedClaims = provenanceV2
            ? report.Claims.Select(claim =>
            {
                var evidence = claims.FirstOrDefault(item => item.BlockId == claim.BlockId);
                return evidence is null ? claim : claim with
                {
                    ProvenanceOrigin = evidence.Origin,
                    VerificationStatus = evidence.VerificationStatus,
                    ProviderName = evidence.ProviderName,
                    ProviderVersion = evidence.ProviderVersion,
                    Confidence = evidence.Confidence,
                    EvidencePointers = evidence.EvidencePointers
                };
            }).ToArray()
            : report.Claims;
        if (issues.Count == report.Issues.Length && enrichedClaims.SequenceEqual(report.Claims)) return report;
        return report with
        {
            State = issues.Any(issue => issue.Severity == "BLOCKER") ? "BLOCKED" : "NEEDS_REVIEW",
            Issues = issues.ToArray(),
            Claims = enrichedClaims
        };
    }

    private static string NormalizedLabel(string? value) => Regex.Replace(value ?? "", @"\s+", " ").Trim();

    /// <summary>Deterministic structural check only; it never proves the answer correct.</summary>
    private static bool QuizStructureValid(LessonBlock block)
    {
        if (block.Payload.ValueKind != JsonValueKind.Object
            || !block.Payload.TryGetProperty("questions", out var questions)
            || questions.ValueKind != JsonValueKind.Array || questions.GetArrayLength() == 0)
            return false;
        foreach (var question in questions.EnumerateArray())
        {
            if (question.ValueKind != JsonValueKind.Object) return false;
            if (Field(question, "question").Length == 0) return false;
            var answer = Field(question, "correct_answer");
            if (answer.Length == 0) return false;
            if (question.TryGetProperty("options", out var options) && options.ValueKind == JsonValueKind.Object
                && options.EnumerateObject().Any() && !options.TryGetProperty(answer, out _))
                return false;
        }
        return true;
    }

    public static void RequireReview(BlueprintLesson row, bool provenanceV2 = true)
    {
        var report = Review(row, provenanceV2);
        if (row.SchemaVersion == 0 && GradeNineMath.Errors(row.Body).Any())
            throw new AcademicValidationException("Cần sửa lời giải trước khi duyệt.");
        if (report.State == "BLOCKED" || (report.State == "NEEDS_REVIEW" && row.Resolution == null))
            throw new AcademicValidationException($"Bài {row.Title} cần xử lý: " +
                string.Join(", ", report.Issues.Where(i => i.Severity != "INFO").Select(i => $"{i.BlockId}/{i.Code}").Take(6)));
    }

    public static QualityReport Check(string body, LessonBlock[] blocks, bool math, string? kb = null,
        string[]? skills = null, SourceMatch[]? matches = null, CoverageItem[]? coverage = null, string? domain = null, string? topic = null)
    {
        var issues = new List<QualityIssue>();
        var claims = new List<BlockReview>();
        string id = "lesson";
        void Add(string code, string evidence, string severity = "BLOCKER")
        {
            if (!issues.Any(x => x.Code == code && x.BlockId == id))
                issues.Add(new(code, severity, id, evidence[..Math.Min(240,evidence.Length)]));
        }

        void Prose(string text)
        {
            if (Artifact(text)) Add("RAW_CODE","Lẫn mã kỹ thuật");
            if (Regex.IsMatch(text, @"(?i)(?:pdf\s*(?:trang|p\.?)|trang\s*\d+\s*(?:của\s*)?pdf)\s*\d*"))
                Add("PAGE_UNVERIFIED","Số trang trong lời giảng chưa được xác minh", "REVIEW");
            if (text.Count(c => c == '$') % 2 != 0 || text.Count(c => c == '{') != text.Count(c => c == '}') ||
                Regex.Matches(text, @"\\\(").Count != Regex.Matches(text, @"\\\)").Count ||
                Regex.Matches(text, @"\\\[").Count != Regex.Matches(text, @"\\\]").Count ||
                Regex.IsMatch(text, @"\\frac\s*\{[^{}]*\}(?!\s*\{)|\\(?:undefined|badcommand)\b"))
                Add("LATEX","Kiểm tra dấu phân cách và lệnh LaTeX");
            if (!math) return;
            if (Regex.IsMatch(text, @"(?i)\b(this is|this section unpacks|hold on to the definition|worked example|we (?:can|have)|the (?:equation|solution)|let us|therefore|for example)\b"))
                Add("LANGUAGE","Kiểm tra lời giảng tiếng Anh","REVIEW");
            if (Regex.IsMatch(text, @"(?i)vi[- ]?(?:è|é|e)t(?:e)?\b|x[₁1]\s*\+\s*x[₂2]\s*=\s*-b/a") &&
                (!Regex.IsMatch(text, @"a\s*(?:≠|!=|\\ne[q]?|khác)\s*0") ||
                 !Regex.IsMatch(text, @"(?i)(?:Δ|\\delta)\s*(?:≥|>=|\\ge[q]?)\s*0|(?:có|hai)\s+nghiệm")))
                Add("VIETE_CONDITIONS","Kiểm tra a khác 0 và điều kiện có nghiệm thực","REVIEW");
            if (Regex.IsMatch(text, @"(?i)điểm chuẩn|chỉ tiêu tuyển sinh|quy chế tuyển sinh"))
                Add("OFFICIAL_SOURCE","Cần văn bản chính thức","REVIEW");
            if (Regex.IsMatch(text, @"(?i)(sai rồi|đính chính|sửa lại|thực ra|đáp án sai)"))
                Add("CONTRADICTION","Đọc lại phần lời giải và đính chính", "REVIEW");
            if (Regex.IsMatch(text, @"(?i)(?:nghìn|ngàn)\s*đồng.{0,120}\b\d{1,3} đồng\b"))
                Add("UNITS","Kiểm tra hệ số nghìn đồng","REVIEW");
            try
            {
                foreach (var (code, claim) in GradeNineMath.Errors(text))
                    Add(code, claim, code == "ARITHMETIC_UNVERIFIED" ? "REVIEW" : "BLOCKER");
            }
            catch (RegexMatchTimeoutException) { Add("LIMIT","Biểu thức quá phức tạp"); }
        }

        if (coverage?.Any(x => x.State == "BLOCKED") == true)
            Add("COVERAGE_ACADEMIC_ERROR","Có mục coverage bị đánh giá sai hoặc mâu thuẫn với nguồn");
        else if (coverage?.Any(x => x.State != "COVERED") == true)
            Add("COVERAGE_ASSESSMENT","Mỗi yêu cầu cần đánh giá riêng source alignment, instructional coverage và academic correctness");
        if (math && domain != null && (domain.Equals("Toán",StringComparison.OrdinalIgnoreCase) || domain == topic))
            Add("DOMAIN","Mạch kiến thức trùng môn hoặc chủ đề. Kiểm tra phân loại trước khi duyệt.","REVIEW");
        foreach (var skill in skills ?? [])
        {
            if (Regex.IsMatch(skill, @"(?i)\b(metadata|siêu dữ liệu|lập chỉ mục|prompt|deepTutor|ghi nguồn|trích dẫn tài liệu)\b"))
                Add("SKILL",skill);
            else if (math && !Regex.IsMatch(skill, @"(?i)^(xác định|mô tả|giải|tính|vẽ|chứng minh|lập|kiểm tra|so sánh|nhận biết|vận dụng|phân tích|tìm|áp dụng|biểu diễn)\b"))
                Add("AMBIGUOUS_SKILL",skill,"REVIEW");
        }
        if (blocks.Length == 0) Prose(body);
        if (math && blocks.Length > 1 && body.Length <= 100000)
        {
            // Check workings that continue in the next prose block.
            foreach (var pair in blocks.Zip(blocks.Skip(1)))
            {
                var first = pair.First.EditedText ?? pair.First.Text;
                var second = pair.Second.EditedText ?? pair.Second.Text;
                if (first.Contains("y") && second.Contains("x") && second.Contains('='))
                {
                    id = pair.Second.Id;
                    foreach (var (code, claim) in GradeNineMath.Errors(first[^Math.Min(first.Length,180)..] + "\n" + second[..Math.Min(second.Length,180)]))
                        if (code == "SYSTEM") Add(code,claim);
                }
            }
        }
        foreach (var block in blocks)
        {
            id = block.Id;
            if (block.Status != "ready" || block.Error != null) Add("FAILED",block.Error ?? block.Status);
            var text = block.EditedText ?? block.Text;
            var evidence = (matches ?? []).Where(m => m.BlockId == id && block.EditedText == null && block.EditedFigureContent == null).ToArray();
            foreach (var a in block.SourceAnchors)
            {
                var name = Field(a,"kb_name");
                if (Field(a,"kind") == "kb" && kb != null && (name != "" && name != kb ||
                    Field(a,"ref").StartsWith("tpai-",StringComparison.Ordinal) && Field(a,"ref") != kb))
                    Add("KB","Sai kho tri thức");
            }
            var origin = evidence.Length > 0 ? "SOURCE_DERIVED" :
                text.Contains("AI_ENRICHMENT",StringComparison.Ordinal) ? "AI_ENRICHMENT" : "UNSUPPORTED";
            claims.Add(new(id,origin,evidence));
            if (evidence.Length == 0) Add("NO_EVIDENCE","Không có đoạn đối chiếu chính xác trong tài liệu","REVIEW");
            else if (!evidence.Any(m => m.Snippet.Trim() == text.Trim()))
                Add("PARTIAL_SUPPORT","Đoạn trích chỉ chứng minh phần trùng khớp","REVIEW");
            var p = block.Payload;
            switch (block.Type)
            {
                case "quiz":
                    foreach (var q in Items(p,"questions"))
                    {
                        var answer = Field(q,"correct_answer");
                        if (answer == "" || Field(q,"question") == "") Add("QUESTION_ANSWER","Thiếu câu hỏi hoặc đáp án","REVIEW");
                        else if (q.TryGetProperty("options",out var options) && options.ValueKind == JsonValueKind.Object &&
                            options.EnumerateObject().Any() && !options.TryGetProperty(answer, out _) && Regex.IsMatch(answer,"^[A-Z]$"))
                            Add("QUESTION_ANSWER",answer);
                    }
                    goto case "text";
                case "text": case "section": case "callout": case "markdown": case "flash_cards": case "flashcards": case "user_note":
                    if (text.Length == 0) Add("EMPTY","Khối trống");
                    Prose(text);
                    break;
                case "interactive": Add("DISABLED","Đã vô hiệu HTML tương tác","INFO"); break;
                case "code": Add("CODE","Chỉ đọc mã","INFO"); break;
                case "figure":
                    var format = Field(p,"render_type");
                    var content = block.EditedFigureContent ?? (p.TryGetProperty("code",out var c) ? Field(c,"content") : "");
                    if (content == "" || format is not ("chartjs" or "svg" or "mermaid")) Add("FIGURE","Thiếu hoặc sai định dạng hình");
                    else if (format == "chartjs")
                    {
                        var chart = ChartNormalizer.Normalize(content);
                        if (!chart.IsSupported)
                            Add(chart.QualityCode, $"[{chart.ErrorCode}] {chart.Message}");
                        else
                        {
                            if (chart.Chart!.RenderLimitations.Length > 0)
                                Add("CHART_RENDER_LIMIT", string.Join(" ", chart.Chart.RenderLimitations), "REVIEW");
                            Add("VISUAL", chart.Chart.SemanticMode == ChartNormalizer.ModeQuadraticFunction
                                ? "Đối chiếu đồ thị hàm số bậc hai và bảng mẫu với tài liệu gốc"
                                : "Đối chiếu hình với dữ liệu", "REVIEW");
                        }
                    }
                    else if (Regex.IsMatch(content,@"(?i)<script|on\w+\s*=|javascript:|href\s*=|foreignObject|%%\{|click\s"))
                        Add("UNSAFE_FIGURE","Hình có nội dung chủ động");
                    else Add("VISUAL","Đối chiếu hình với dữ liệu","REVIEW");
                    break;
                default: Add("UNKNOWN","Chưa hỗ trợ loại khối này","REVIEW"); break;
            }
        }
        var state = issues.Any(i => i.Severity == "BLOCKER") ? "BLOCKED" :
            issues.Any(i => i.Severity == "REVIEW") ? "NEEDS_REVIEW" : "PASS";
        return new(state,issues.ToArray(),claims.ToArray());
    }

    public static void ValidateLegacy(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new AcademicValidationException("Cần kiểm tra cấu trúc bài học.");
        var body = Field(root,"body");
        var blocks = Read(root);
        if (Items(root,"blocks").Any(b => Field(b,"editedText") != "" || Field(b,"editedFigureContent") != "") ||
            blocks.Any(b => b.Error != null)) throw new AcademicValidationException("Khối lỗi hoặc chưa xác thực.");
        if (root.TryGetProperty("provenance",out var source))
        {
            var kbs = Items(source,"knowledgeBases").Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()).ToArray();
            if (kbs.Length > 0 && blocks.SelectMany(b => b.SourceAnchors).Concat(Items(root,"sourceAnchors")).Any(a =>
                Field(a,"kind") == "kb" && !kbs.Contains(Field(a,"kb_name"))))
                throw new AcademicValidationException("Sai kho tri thức.");
        }
        if (blocks.Length > 0 && Body(blocks) != body || root.TryGetProperty("schemaVersion", out _) && body.Length < 150)
            throw new AcademicValidationException("Nội dung và các khối không khớp.");
        var skills = Items(root,"skillProposals").Select(s => Field(s,"name")).ToArray();
        if (Check(body,blocks,true,null,skills).State == "BLOCKED")
            throw new AcademicValidationException("Cần sửa lỗi học thuật hoặc định dạng trước khi xuất bản.");
    }

}
