using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record SourceSpan(double Left, double Bottom, double Right, double Top);

/// <summary>Versioned item in the source coverage manifest. Raw textbook text is kept only in
/// server-side staging/history JSON and is never written to logs or committed fixtures.</summary>
public sealed record SourceManifestItem(
    string ItemId,
    int PdfPage,
    string ContentType,
    string RawText,
    string NormalizedText,
    string NormalizedMath,
    string ContentHash,
    SourceSpan[] Spans,
    string[] ProtectedTokens,
    string State = "MISSING")
{
    public string[] CoveredByBlockIds { get; init; } = [];
    public string[] MissingProtectedTokens { get; init; } = [];
    public Guid? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewNote { get; init; }
    public MachineCoverageVerification? MachineVerification { get; init; }
    public CoverageVerificationDiagnostic? LastDiagnostic { get; init; }
}

public sealed record SourceExtractedLine(int PdfPage, string Text, SourceSpan[]? Spans = null);

public sealed record CoverageRegenerateProposal(
    string ItemId,
    int PdfPage,
    string ContentType,
    string Reason,
    string SuggestedAction,
    string[] MissingProtectedTokens,
    string[] CandidateBlockIds,
    bool RequiresManagerApproval = true,
    string Status = "PROPOSED");

/// <summary>
/// Source-grounded manifest built from the original uploaded PDF (page, bbox span, content type,
/// normalized text/math, hash and protected numbers/units/equations/answers). Manifest versions are
/// immutable for a given source hash; evaluation never mutates the manifest itself.
/// </summary>
public sealed class SourceCoverageManifest
{
    public const string CurrentVersion = "1.1";
    public const string LegacyVersion = "1.0";
    public static bool IsSupportedVersion(string version) => version is CurrentVersion or LegacyVersion;
    public const string Covered = "COVERED";
    public const string Partial = "PARTIAL";
    public const string Missing = "MISSING";
    public const string Transformed = "TRANSFORMED";
    public const string NotVerifiable = "NOT_VERIFIABLE";
    public const string IntentionallyExcluded = "INTENTIONALLY_EXCLUDED";
    public static readonly string[] AllStates =
        [Covered, Partial, Missing, Transformed, NotVerifiable, IntentionallyExcluded];
    public static readonly string[] ContentTypes =
        ["OBJECTIVE", "CONCEPT", "DEFINITION", "THEOREM", "EXAMPLE", "EXERCISE", "ANSWER", "TABLE", "FIGURE", "EQUATION"];
    private static readonly HashSet<string> ObjectivePhraseStopWords = new(StringComparer.Ordinal)
    {
        "và", "có", "là", "được", "các", "một", "này", "đến", "trong", "về", "cho", "khi", "từ", "với", "theo"
    };

    public string ManifestVersion { get; set; } = CurrentVersion;
    public string SourceHash { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string BookId { get; set; } = "";
    public int PageCount { get; set; }
    public bool Truncated { get; set; }
    public SourceManifestItem[] Items { get; set; } = [];
    public string ManifestHash { get; set; } = "";
    public CoverageRegenerateProposal[] RegenerateProposals { get; set; } = [];

    public static string ComputeManifestHash(string version, string sourceHash, IEnumerable<SourceManifestItem> items)
    {
        var builder = new StringBuilder();
        builder.Append(version).Append('|').Append(sourceHash).Append('|');
        foreach (var item in items.OrderBy(item => item.ItemId, StringComparer.Ordinal))
        {
            builder.Append(item.ItemId).Append(':').Append(item.ContentHash).Append(':')
                .Append(item.PdfPage).Append(':').Append(item.ContentType).Append('|');
            // Legacy hashes did not bind protected tokens. Bind them in 1.1 so
            // changed normalization cannot reuse evidence from another manifest.
            if (version == CurrentVersion)
                foreach (var token in item.ProtectedTokens)
                    builder.Append(token.Length).Append(':').Append(token).Append('|');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()))).ToLowerInvariant();
    }

    public SourceCoverageManifest Seal()
    {
        ManifestHash = ComputeManifestHash(ManifestVersion, SourceHash, Items);
        return this;
    }

    /// <summary>Reads the original PDF, preserving page numbers and word bounding boxes.</summary>
    public static SourceCoverageManifest BuildFromPdf(string file, string sourceHash, CancellationToken ct,
        string sourceId = "", string bookId = "")
    {
        if (!File.Exists(file) || !file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BuildFromPages([], sourceHash, ct, sourceId, bookId);
        try
        {
            using var pdf = PdfDocument.Open(file);
            if (pdf.NumberOfPages > 150) return BuildFromPages([], sourceHash, ct, sourceId, bookId);
            var lines = new List<SourceExtractedLine>();
            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                var words = page.GetWords().ToArray();
                var grouped = words.GroupBy(word => Math.Round(word.BoundingBox.Bottom, 0))
                    .OrderByDescending(group => group.Key);
                foreach (var group in grouped)
                {
                    var ordered = group.OrderBy(word => word.BoundingBox.Left).ToArray();
                    var text = string.Join(" ", ordered.Select(word => word.Text)).Trim();
                    if (text.Length == 0) continue;
                    var span = new SourceSpan(
                        ordered.Min(word => word.BoundingBox.Left),
                        ordered.Min(word => word.BoundingBox.Bottom),
                        ordered.Max(word => word.BoundingBox.Right),
                        ordered.Max(word => word.BoundingBox.Top));
                    lines.Add(new SourceExtractedLine(page.Number, text, [span]));
                }
                var extracted = ContentOrderTextExtractor.GetText(page);
                if (lines.All(line => line.PdfPage != page.Number) && !string.IsNullOrWhiteSpace(extracted))
                    foreach (var line in extracted.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                        lines.Add(new SourceExtractedLine(page.Number, line, []));
            }
            return BuildFromLines(lines, pdf.NumberOfPages, sourceHash, sourceId, bookId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            return BuildFromPages([], sourceHash, ct, sourceId, bookId);
        }
    }

    public static SourceCoverageManifest BuildFromPages(IEnumerable<string> pages, string sourceHash,
        CancellationToken ct = default, string sourceId = "", string bookId = "")
    {
        var all = new List<SourceExtractedLine>();
        var pageNumber = 0;
        foreach (var page in pages)
        {
            ct.ThrowIfCancellationRequested();
            pageNumber++;
            foreach (var line in (page ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                all.Add(new SourceExtractedLine(pageNumber, line, null));
        }
        return BuildFromLines(all, pageNumber, sourceHash, sourceId, bookId);
    }

    public static SourceCoverageManifest BuildFromLines(IReadOnlyCollection<SourceExtractedLine> lines,
        int pageCount, string sourceHash, string sourceId = "", string bookId = "")
    {
        var items = new List<SourceManifestItem>();
        foreach (var pageGroup in lines.GroupBy(line => line.PdfPage).OrderBy(group => group.Key))
        {
            var pageLines = pageGroup.OrderBy(line => line.Spans?.FirstOrDefault()?.Top > 0
                ? -line.Spans!.First().Top : 0).ToArray();
            var occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
            SourceManifestItem Add(string contentType, IEnumerable<SourceExtractedLine> segment)
            {
                var segmentLines = segment.ToArray();
                var raw = string.Join("\n", segmentLines.Select(line => line.Text.Trim())
                    .Where(text => text.Length > 0));
                if (raw.Length == 0) return null!;
                return BuildItem(pageGroup.Key, contentType, raw, segmentLines.SelectMany(line => line.Spans ?? []).ToArray(),
                    sourceHash, occurrences);
            }

            var currentType = "";
            var current = new List<SourceExtractedLine>();
            void Flush()
            {
                if (current.Count == 0 || currentType.Length == 0) return;
                var item = Add(currentType, current);
                if (item is not null) items.Add(item);
                current.Clear();
                currentType = "";
            }

            foreach (var line in pageLines)
            {
                var text = line.Text.Trim();
                if (text.Length == 0) continue;
                var type = ClassifyLine(text);
                var isHeading = (IsOperationalMetadataHeading(text) || IsSectionMetadataOrFooter(text) || IsHeadingLine(text, type)) && !(type == "EQUATION" && current.Count == 1 &&
                    !current[0].Text.Contains('=') &&
                    currentType is "EXAMPLE" or "EXERCISE" or "ANSWER");
                if (isHeading)
                {
                    Flush();
                    currentType = type;
                    current.Add(line);
                    continue;
                }
                if (current.Count == 0)
                {
                    currentType = type;
                    current.Add(line);
                }
                else if (currentType == "EQUATION" && type == "CONCEPT" && IsNonEquationBreak(text))
                {
                    Flush();
                    currentType = type;
                    current.Add(line);
                }
                else if (currentType is "OBJECTIVE" or "EXAMPLE" or "EXERCISE" or "ANSWER" or "THEOREM" or "DEFINITION" or "EQUATION")
                {
                    current.Add(line);
                }
                else
                {
                    Flush();
                    currentType = type;
                    current.Add(line);
                }
            }
            Flush();
            if (items.All(item => item.PdfPage != pageGroup.Key))
                items.Add(BuildItem(pageGroup.Key, "CONCEPT", "", [], sourceHash, occurrences));
        }
        if (items.Count == 0 && pageCount > 0)
            for (var page = 1; page <= pageCount; page++)
                items.Add(BuildItem(page, "CONCEPT", "", [], sourceHash, new Dictionary<string, int>()));
        var manifest = new SourceCoverageManifest
        {
            ManifestVersion = CurrentVersion,
            SourceHash = sourceHash,
            SourceId = sourceId,
            BookId = bookId,
            PageCount = pageCount,
            Truncated = items.Count > 400,
            Items = items.Take(400).ToArray()
        };
        return manifest.Seal();
    }

    private static SourceManifestItem BuildItem(int page, string contentType, string raw, SourceSpan[] spans,
        string sourceHash, Dictionary<string, int> occurrences)
    {
        var normalizedText = NormalizeText(raw);
        var normalizedMath = NormalizeMath(raw);
        var occurrencesKey = $"{page}|{contentType}|{normalizedText}";
        occurrences.TryGetValue(occurrencesKey, out var count);
        occurrences[occurrencesKey] = count + 1;
        var contentHash = Sha256($"{sourceHash}|{page}|{contentType}|{normalizedText}|{count}");
        var itemId = "src-" + contentHash[..16];
        var tokens = ProtectedTokens(raw);
        return new SourceManifestItem(itemId, page, contentType, raw, normalizedText, normalizedMath,
            contentHash, spans, tokens, raw.Length == 0 ? NotVerifiable : Missing);
    }

    public static string ClassifyLine(string text)
    {
        var trimmed = text.Trim();
        if (IsOperationalMetadataHeading(trimmed)) return "CONCEPT";
        // Labels introduce a collection; they do not themselves teach or ask anything.
        // Keep their text in the manifest as CONCEPT instead of deleting source content.
        if (Regex.IsMatch(trimmed, @"^Bài tập\s+Đáp án(?:\s+đúng)?\s*:?$", RegexOptions.IgnoreCase)) return "ANSWER";
        if (Regex.IsMatch(trimmed, @"^(?:Bài tập(?:\s*\([^)]*\))?|Bài tập\s+Đáp án(?:\s+đúng)?|Đáp án(?:\s+kèm\s+lập\s+luận)?|Lời giải|Exercises?|Answers?)\s*:?$", RegexOptions.IgnoreCase)) return "CONCEPT";
        if (Regex.IsMatch(trimmed, @"^Bài\s+(?:[A-Z]|\d+)\s*:", RegexOptions.IgnoreCase)) return "ANSWER";
        if (Regex.IsMatch(trimmed, @"^(?:Mục tiêu|Objective)\b|^Skill\s+\d+\s*[:–—-]", RegexOptions.IgnoreCase)) return "OBJECTIVE";
        if (Regex.IsMatch(trimmed, @"^(?:Định nghĩa|Khái niệm|Definition|Concept)\b", RegexOptions.IgnoreCase)) return "DEFINITION";
        if (Regex.IsMatch(trimmed, @"^(?:Định lý|Tính chất|Hệ quả|Theorem|Property|Corollary)\b", RegexOptions.IgnoreCase)) return "THEOREM";
        if (Regex.IsMatch(trimmed, @"^(?:Ví dụ|Example)\b", RegexOptions.IgnoreCase)) return "EXAMPLE";
        if (Regex.IsMatch(trimmed, @"^(?:Bài tập|Luyện tập|Exercise|Bài\s+(?:[A-Z]|\d+))\b", RegexOptions.IgnoreCase)) return "EXERCISE";
        if (Regex.IsMatch(trimmed, @"^(?:Đáp án|Lời giải|Kết quả|Answer|Solution)\b", RegexOptions.IgnoreCase)) return "ANSWER";
        if (Regex.IsMatch(trimmed, @"^(?:Bảng|Table)\b", RegexOptions.IgnoreCase)) return "TABLE";
        if (Regex.IsMatch(trimmed, @"^(?:Hình|Figure|Đồ thị)\b", RegexOptions.IgnoreCase)) return "FIGURE";
        if (trimmed.Contains('=') || Regex.IsMatch(trimmed, @"\\(?:frac|sqrt|Delta|sum)\b")) return "EQUATION";
        return "CONCEPT";
    }

    // Only explicit test-output headings or author-attribution table rows.
    // Preserve the text and source span as CONCEPT; never infer that an
    // ordinary worked example is metadata from its topic or title alone.
    private static bool IsOperationalMetadataHeading(string text) =>
        Regex.IsMatch(text, @"^Kết quả mong đợi khi kiểm thử(?:\s|$)", RegexOptions.IgnoreCase) ||
        (!Regex.IsMatch(text, @"[0-9=<>]") &&
         Regex.IsMatch(text, @"^Ví dụ(?:\s+toán)?\s*,\s*bài tập\s*,\s*(?:tình huống|đáp án)\b.*\b(?:do\s+tác giả|tự\s+biên\s+soạn|kiểm\s+tra)\b", RegexOptions.IgnoreCase));

    private static bool IsSectionMetadataOrFooter(string text) =>
        Regex.IsMatch(text, @"^(?:Dữ liệu nguồn và phạm vi sử dụng|Cách học đề xuất|Nguồn thực tế và giới hạn sử dụng|Tài liệu tham khảo|Hướng dẫn sử dụng|Phạm vi sử dụng)\b", RegexOptions.IgnoreCase) ||
        Regex.IsMatch(text, @"\|\s*(?:Trang|Page)\s+\d+\s*$", RegexOptions.IgnoreCase);

    private static bool IsNonEquationBreak(string text) =>
        IsSectionMetadataOrFooter(text) ||
        Regex.IsMatch(text, @"^(?:Bước\s+[A-Z]\.|Khi cần kiểm tra\b)", RegexOptions.IgnoreCase);

    private static bool IsHeadingLine(string text, string type) => type != "CONCEPT" ||
        Regex.IsMatch(text, @"^(?:Mục tiêu|Ghi chú|Chú ý|Lưu ý|Tóm tắt)\b", RegexOptions.IgnoreCase);

    public static string NormalizeText(string value)
    {
        var normalized = (value ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant();
        return Regex.Replace(normalized, @"\s+", " ").Trim();
    }

    public static string Compact(string value) => Regex.Replace(NormalizeText(value), @"\s+", "");

    private static string NormalizeTexFractions(string value)
    {
        var normalized = value;
        for (var pass = 0; pass < 16; pass++)
        {
            var start = Regex.Match(normalized, @"\\(?:d?frac)\b", RegexOptions.IgnoreCase);
            if (!start.Success) break;
            var cursor = start.Index + start.Length;
            while (cursor < normalized.Length && char.IsWhiteSpace(normalized[cursor])) cursor++;
            if (cursor >= normalized.Length || normalized[cursor] != '{') break;
            var numeratorEnd = BalancedGroupEnd(normalized, cursor);
            if (numeratorEnd < 0) break;
            cursor = numeratorEnd + 1;
            while (cursor < normalized.Length && char.IsWhiteSpace(normalized[cursor])) cursor++;
            if (cursor >= normalized.Length || normalized[cursor] != '{') break;
            var denominatorEnd = BalancedGroupEnd(normalized, cursor);
            if (denominatorEnd < 0) break;
            var numerator = normalized[(start.Index + start.Length + 1)..numeratorEnd];
            var denominator = normalized[(cursor + 1)..denominatorEnd];
            if (numerator.Contains('{') || numerator.Contains('}') ||
                denominator.Contains('{') || denominator.Contains('}')) break;
            normalized = normalized[..start.Index] + numerator + "/" + denominator + normalized[(denominatorEnd + 1)..];
        }
        return normalized;
    }

    private static int BalancedGroupEnd(string value, int start)
    {
        var depth = 0;
        for (var i = start; i < value.Length; i++)
        {
            if (value[i] == '{') depth++;
            else if (value[i] == '}' && --depth == 0) return i;
        }
        return -1;
    }

    public static string NormalizeMath(string value)
    {
        var normalized = (value ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant();
        // Keep subscripted variables distinct while making Unicode, plain text,
        // and the supported TeX presentation forms comparable. In particular,
        // 1/R₁ + 1/R₂ must remain 1/r1+1/r2; dropping either reciprocal makes
        // the source formula unverifiable.
        normalized = normalized
            .Replace('₀', '0').Replace('₁', '1').Replace('₂', '2').Replace('₃', '3')
            .Replace('₄', '4').Replace('₅', '5').Replace('₆', '6').Replace('₇', '7')
            .Replace('₈', '8').Replace('₉', '9');
        normalized = Regex.Replace(normalized, @"(?<=[a-zà-ỹ])_\{([a-z0-9à-ỹ]+)\}", "$1",
            RegexOptions.IgnoreCase);
        normalized = Regex.Replace(normalized, @"(?<=[a-zà-ỹ])_([a-z0-9à-ỹ])", "$1",
            RegexOptions.IgnoreCase);
        normalized = NormalizeTexFractions(normalized);
        normalized = normalized
            .Replace('−', '-').Replace('–', '-').Replace('—', '-')
            .Replace('×', '*').Replace('·', '*').Replace('÷', '/')
            .Replace("ω", "ohm");
        normalized = Regex.Replace(normalized, @"(?<=\d),(?=\d)", ".");
        return normalized;
    }

    public static string CompactMath(string value) =>
        Regex.Replace(NormalizeMath(value), @"\s+", "");

    public static string[] ProtectedTokens(string text)
    {
        var tokens = new List<string>();
        var normalized = NormalizeMath(text);
        // Equations (including answer lines such as "x = 60; y = 30"). Each '=' is expanded
        // token-wise so surrounding prose or punctuation never pollutes the protected equation.
        foreach (var rawLine in normalized.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var lineTokens = rawLine.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (var index = 0; index < lineTokens.Length; index++)
            {
                var token = lineTokens[index].Trim(';', ',', ':', '.', '(', ')');
                if (token != "=" && token != "≈" && token != "<=" && token != ">=" && token != "<" && token != ">") continue;
                if (token != "=") continue;
                var left = new List<string>();
                for (var cursor = index - 1; cursor >= 0; cursor--)
                {
                    var rawLeft = lineTokens[cursor];
                    // In a labeled answer line, '(a)' immediately preceding the
                    // expression is a subpart label, not a multiplication by a.
                    // Without the answer-line context '(a) y' remains ambiguous.
                    if (left.Count > 0 && Regex.IsMatch(rawLeft, @"^\([a-d]\)$") &&
                        Regex.IsMatch(rawLine, @"^bài\s+(?:[a-z]|\d+)\s*:", RegexOptions.IgnoreCase)) break;
                    if (left.Count > 0 && (rawLeft.EndsWith(';') || rawLeft.EndsWith(',') || rawLeft.EndsWith(':') ||
                        rawLeft.EndsWith('.'))) break;
                    if (!IsMathToken(rawLeft, allowEquals: false)) break;
                    left.Insert(0, rawLeft.Trim(';', ',', ':', '.', '(', ')'));
                    if (rawLeft.StartsWith('(') || rawLeft.StartsWith(";") || rawLeft.StartsWith(",")) break;
                }
                var right = new List<string>();
                for (var cursor = index + 1; cursor < lineTokens.Length; cursor++)
                {
                    var rawRight = lineTokens[cursor];
                    if (!IsMathToken(rawRight, allowEquals: false)) break;
                    right.Add(rawRight.Trim(';', ',', ':', '.', ')'));
                    if (rawRight.EndsWith(';') || rawRight.EndsWith(',') || rawRight.EndsWith('.') || rawRight.EndsWith(')'))
                        break;
                }
                if (left.Count == 0 || right.Count == 0) continue;
                var compact = Regex.Replace(string.Join("", left) + "=" + string.Join("", right), @"\s+", "");
                if (compact.Length is >= 3 and <= 160 && Regex.IsMatch(compact, @"[0-9]"))
                    tokens.Add("EQ:" + compact);
            }
        }
        // Numbers with units (including units inside equations such as U = 8 V, R = 40 Ω).
        // Preserve case for single-letter electrical/SI units (A, V, W, J, N) so algebraic
        // terms like "2a" in "-b/(2a)" and clock literals like "8:00 a.m." are never tagged
        // as physical units.
        var casePreserved = (text ?? "").Normalize(NormalizationForm.FormC)
            .Replace("Ω", "ohm", StringComparison.Ordinal)
            .Replace("ω", "ohm", StringComparison.Ordinal);
        casePreserved = Regex.Replace(casePreserved, @"(?<=\d),(?=\d)", ".");
        foreach (Match match in Regex.Matches(casePreserved,
                     @"(?<![A-Za-z0-9:])(\d+(?:\.\d+)?)\s*(A|V|W|J|N)\b(?![.]m\b)"))
            tokens.Add("UNIT:" + match.Groups[1].Value + ":" + match.Groups[2].Value.ToLowerInvariant());
        foreach (Match match in Regex.Matches(normalized,
                     @"(?<![A-Za-z0-9:])(\d+(?:\.\d+)?)\s*(kWh|kW|kVND|ohm|m|cm|mm|km|kg|g|s|h|mol|Pa|Hz|°C|đồng|nghìn đồng|đ)\b",
                     RegexOptions.IgnoreCase))
            tokens.Add("UNIT:" + match.Groups[1].Value + ":" + match.Groups[2].Value.ToLowerInvariant());
        foreach (Match match in Regex.Matches(normalized, @"\\(?:frac|sqrt|Delta|sum)\b"))
            tokens.Add("LATEX:" + match.Value);
        return tokens.Distinct(StringComparer.Ordinal).ToArray();
    }

    private static bool IsMathToken(string raw, bool allowEquals)
    {
        var token = raw.Trim(';', ',', ':', '.', '(', ')');
        if (token.Length == 0) return false;
        if (token is "=" or "+" or "-" or "*" or "/" or "^" or "<=" or ">=" or "<" or ">" or "≈" or "±")
            return allowEquals || token != "=";
        if (Regex.IsMatch(token, @"^[0-9.,]+$")) return true;
        if (Regex.IsMatch(token, @"^[0-9A-Za-zÀ-ỹΔ_^*/+\-().,]*[0-9][0-9A-Za-zÀ-ỹΔ_^*/+\-().,]*$")) return true;
        return Regex.IsMatch(token, @"^[A-Za-zÀ-ỹΔ]$");
    }

    /// <summary>
    /// Evaluates manifest items against generated lesson blocks without mutating the sealed manifest.
    /// Any protected token (number, unit, equation, answer) changed or dropped marks TRANSFORMED.
    /// </summary>
    public SourceCoverageManifest Evaluate(BlueprintLesson[] lessons) => Evaluate(lessons, includeAnchors: true);

    internal SourceCoverageManifest EvaluateTextCandidates(BlueprintLesson[] lessons) => Evaluate(lessons, includeAnchors: false);

    private SourceCoverageManifest Evaluate(BlueprintLesson[] lessons, bool includeAnchors)
    {
        var blocks = lessons.SelectMany(lesson => lesson.Blocks.Select(block =>
        {
            var text = block.EditedText ?? block.Text;
            var anchors = includeAnchors && lesson.SourceId.ToString("D") == SourceId && lesson.Hash == SourceHash &&
                lesson.Book == BookId && !string.IsNullOrWhiteSpace(lesson.Kb)
                ? block.SourceAnchors.Where(anchor => LessonBlock.Field(anchor, "kind") == "kb" &&
                    LessonBlock.Field(anchor, "kb_name") == lesson.Kb && anchor.ValueKind == JsonValueKind.Object &&
                    anchor.TryGetProperty("pdf_page", out var page) && page.ValueKind == JsonValueKind.Number &&
                    page.TryGetInt32(out var number) && number > 0)
                    .Select(anchor => (Page: anchor.GetProperty("pdf_page").GetInt32(),
                        Snippet: Compact(LessonBlock.Field(anchor, "snippet"))))
                    .Where(anchor => anchor.Snippet.Length >= 20).ToArray()
                : [];
            return new EvalBlock($"{lesson.Page}/{block.Id}", text, Compact(text), CompactMath(text), anchors);
        })).ToArray();
        var evaluated = Items.Select(item =>
        {
            if (item.State == IntentionallyExcluded) return item;
            if (item.MachineVerification is { } machine && machine.SourceHash == SourceHash &&
                machine.SourceId.ToString("D") == SourceId && machine.Valid(item.RawText, lessons))
                return item with { State = Covered, CoveredByBlockIds = machine.BlockIds, MissingProtectedTokens = [] };
            if (string.IsNullOrWhiteSpace(item.RawText))
                return item with { State = NotVerifiable, CoveredByBlockIds = [], MissingProtectedTokens = [] };
            var excerpt = Compact(item.RawText);
            if (excerpt.Length < 8)
                return item with { State = NotVerifiable, CoveredByBlockIds = [], MissingProtectedTokens = [] };
            var exact = blocks.Where(block => block.CompactText.Contains(excerpt, StringComparison.Ordinal)).ToArray();
            var fragmentParts = item.RawText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var shingles = Enumerable.Range(0, Math.Max(0, fragmentParts.Length - 4))
                .Select(index => Compact(string.Join(" ", fragmentParts.Skip(index).Take(5))))
                .Where(shingle => shingle.Length >= 10).Distinct().ToArray();
            var partial = exact.Length > 0 ? [] : blocks.Where(block =>
                shingles.Any(shingle => block.CompactText.Contains(shingle, StringComparison.Ordinal))).ToArray();
            var objectivePhrases = item.ContentType == "OBJECTIVE" ? ObjectivePhrases(item.RawText) : [];
            var objectiveCandidates = objectivePhrases.Length == 0 ? [] : blocks.Where(block =>
                objectivePhrases.Any(phrase => block.CompactText.Contains(phrase, StringComparison.Ordinal))).ToArray();
            var answerPairs = item.ContentType == "ANSWER" ? AnswerEntryPairs(item.RawText) : [];
            var answerCandidates = answerPairs.Length == 0 ? [] : blocks.Where(block =>
                answerPairs.Any(pair =>
                    Regex.IsMatch(block.Text, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(pair.Label)}(?![\p{{L}}\p{{N}}])", RegexOptions.IgnoreCase) &&
                    block.CompactText.Contains(Compact(pair.Answer), StringComparison.Ordinal))).ToArray();
            // A page-bound source anchor can locate a transformed example, but is never proof
            // that the generated block actually teaches it.
            var anchored = blocks.Where(block => block.Anchors.Any(anchor => anchor.Page == item.PdfPage &&
                (anchor.Snippet.Contains(excerpt, StringComparison.Ordinal) ||
                 excerpt.Length >= 20 && excerpt.Contains(anchor.Snippet, StringComparison.Ordinal))));
            var primaryCandidates = (exact.Length > 0 ? exact : partial).Concat(anchored)
                .DistinctBy(block => block.Key).ToArray();
            var candidates = primaryCandidates.Concat(objectiveCandidates).Concat(answerCandidates)
                .DistinctBy(block => block.Key).ToArray();
            if (primaryCandidates.Length == 0 && (objectiveCandidates.Length > 0 || answerCandidates.Length > 0))
                return item with
                {
                    // A phrase or labelled sub-answer match helps locate composite coverage
                    // candidates, but cannot establish complete instructional coverage.
                    State = Partial,
                    CoveredByBlockIds = candidates.Select(block => block.Key).ToArray(),
                    MissingProtectedTokens = []
                };
            var combined = CompactMath(string.Join("\n", primaryCandidates.Select(block => block.Text)));
            var missing = item.ProtectedTokens.Where(token => !TokenPresent(token, combined, primaryCandidates)).ToArray();
            if (candidates.Length == 0)
            {
                if (missing.Length > 0 && item.ProtectedTokens.Length > 0)
                {
                    var tokenMatches = blocks.Where(block =>
                        item.ProtectedTokens.Any(token => TokenPresent(token, block.CompactMath, [block]))).ToArray();
                    if (tokenMatches.Length > 0)
                        return item with
                        {
                            // Protected tokens are present, but token-only
                            // retrieval is insufficient proof of instructional
                            // coverage. Keep the item partial and let the
                            // independent verifier supply the academic verdict.
                            State = Partial,
                            CoveredByBlockIds = tokenMatches.Select(block => block.Key).ToArray(),
                            MissingProtectedTokens = []
                        };
                }
                return item with { State = Missing, CoveredByBlockIds = [], MissingProtectedTokens = missing };
            }
            if (missing.Length > 0)
                return item with
                {
                    State = Transformed,
                    CoveredByBlockIds = candidates.Select(block => block.Key).ToArray(),
                    MissingProtectedTokens = missing
                };
            return item with
            {
                // A verbatim excerpt is a retrieval candidate, not proof that
                // the complete obligation is taught correctly in context.
                // Only the bound independent coverage verdict above can pass.
                State = Partial,
                CoveredByBlockIds = candidates.Select(block => block.Key).ToArray(),
                MissingProtectedTokens = []
            };
        }).ToArray();
        var result = new SourceCoverageManifest
        {
            ManifestVersion = ManifestVersion,
            SourceHash = SourceHash,
            SourceId = SourceId,
            BookId = BookId,
            Truncated = Truncated,
            PageCount = PageCount,
            Items = evaluated,
            ManifestHash = ManifestHash
        };
        result.RegenerateProposals = SuggestRegeneration(result);
        return result;
    }

    private static string NormalizeUnitNotation(string value)
    {
        var normalized = Regex.Replace(NormalizeMath(value), @"\\[,;!:]", "");
        normalized = Regex.Replace(normalized, @"\\(?:mathrm|text)\s*\{\s*([^{}]*?)\s*\}", "$1",
            RegexOptions.IgnoreCase);
        normalized = Regex.Replace(normalized, @"\\omega\b", "ohm", RegexOptions.IgnoreCase);
        return Regex.Replace(normalized, @"(?<=\d)\{,\}(?=\d)", ".");
    }

    internal static (string Label, string Answer)[] AnswerEntryPairs(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return [];
        var pairs = new List<(string Label, string Answer)>();
        foreach (Match m in Regex.Matches(rawText, @"(?<![\p{L}\p{N}])([A-Z]\d+|\d+[.)]):\s*([^\r\n.;]{2,40})"))
        {
            var label = m.Groups[1].Value.Trim().TrimEnd('.', ')');
            var answer = m.Groups[2].Value.Trim();
            if (label.Length >= 1 && Compact(answer).Length >= 3)
                pairs.Add((label, answer));
        }
        return pairs.Distinct().ToArray();
    }

    private static string[] ObjectivePhrases(string text)
    {
        var objective = Regex.Replace(NormalizeText(text), @"^(?:mục tiêu|objective)\s*[:\-]?\s*", "");
        var words = Regex.Matches(objective, @"[\p{L}\p{N}]{2,}").Select(match => match.Value).ToArray();
        return Enumerable.Range(0, Math.Max(0, words.Length - 1))
            .Where(index => !ObjectivePhraseStopWords.Contains(words[index]) &&
                !ObjectivePhraseStopWords.Contains(words[index + 1]))
            .Select(index => Compact(words[index] + " " + words[index + 1]))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static bool TokenPresent(string token, string combinedMath, EvalBlock[] candidates)
    {
        if (token.StartsWith("EQ:", StringComparison.Ordinal))
        {
            var equation = token[3..];
            return combinedMath.Contains(equation, StringComparison.Ordinal) ||
                candidates.Any(block => CompactMath(block.Text).Contains(equation, StringComparison.Ordinal));
        }
        if (token.StartsWith("UNIT:", StringComparison.Ordinal))
        {
            var parts = token.Split(':', 3);
            if (parts.Length != 3) return true;
            var pattern = $@"(?<![0-9]){Regex.Escape(parts[1])}\s*{Regex.Escape(parts[2])}(?![A-Za-z])";
            return candidates.Any(block => Regex.IsMatch(NormalizeUnitNotation(block.Text), pattern, RegexOptions.IgnoreCase));
        }
        if (token.StartsWith("LATEX:", StringComparison.Ordinal))
            return candidates.Any(block => block.Text.Contains(token[6..], StringComparison.Ordinal));
        return true;
    }

    public static CoverageRegenerateProposal[] SuggestRegeneration(SourceCoverageManifest evaluated) =>
        evaluated.Items.Where(item => item.State is Missing or Partial or Transformed)
            .Select(item => new CoverageRegenerateProposal(
                item.ItemId, item.PdfPage, item.ContentType,
                item.State switch
                {
                    Missing => "Mục nguồn chưa được dạy trong bài hiện tại.",
                    Partial => "Có nội dung ứng viên nhưng chưa xác minh đầy đủ độ phủ giảng dạy và tính đúng.",
                    _ => "Số, đơn vị, phương trình hoặc đáp án đã bị thay đổi so với nguồn."
                },
                "Đề xuất tạo bản nháp bổ sung/sửa từ đúng mục nguồn; cần Quản lý học thuật duyệt trước khi thay thế. Không tự động ghi đè.",
                item.MissingProtectedTokens,
                item.CoveredByBlockIds))
            .ToArray();

    public static SourceCoverageManifest MarkIntentionalExclusion(SourceCoverageManifest manifest, string itemId,
        Guid reviewer, DateTime reviewedAt, string note)
    {
        if (reviewer == Guid.Empty || reviewedAt > DateTime.UtcNow.AddMinutes(1) || string.IsNullOrWhiteSpace(note))
            throw new AcademicValidationException("Loại trừ mục nguồn cần người duyệt, thời điểm và ghi chú.");
        var index = Array.FindIndex(manifest.Items, item => item.ItemId == itemId);
        if (index < 0) throw new AcademicValidationException("Không tìm thấy mục nguồn cần loại trừ.");
        var items = manifest.Items.ToArray();
        items[index] = items[index] with
        {
            State = IntentionallyExcluded, ReviewedBy = reviewer, ReviewedAt = reviewedAt, ReviewNote = note.Trim()
        };
        var copy = new SourceCoverageManifest
        {
            ManifestVersion = manifest.ManifestVersion, SourceHash = manifest.SourceHash,
            SourceId = manifest.SourceId, BookId = manifest.BookId, Truncated = manifest.Truncated,
            PageCount = manifest.PageCount,
            Items = items, ManifestHash = manifest.ManifestHash
        };
        copy.RegenerateProposals = SuggestRegeneration(copy);
        return copy;
    }

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    public static SourceCoverageManifest? FromJson(string json) =>
        JsonSerializer.Deserialize<SourceCoverageManifest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private sealed record EvalBlock(string Key, string Text, string CompactText, string CompactMath,
        (int Page, string Snippet)[] Anchors);
}
