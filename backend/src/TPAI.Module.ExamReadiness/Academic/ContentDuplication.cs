using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static TPAI.Module.ExamReadiness.Academic.LessonBlock;

namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>
/// Deterministic duplicate candidate. Candidates are advisory only: the pipeline never deletes,
/// rewrites or silently collapses content. Pedagogically intentional repetition (recap, spaced
/// review, scaffolding, cross-skill reuse) is preserved and marked Exempt.
/// </summary>
public sealed record DuplicateCandidate(
    string Id,
    string Scope,
    string Kind,
    string LeftKey,
    string RightKey,
    string Reason,
    double Similarity,
    bool Exempt = false,
    string? ExemptionReason = null,
    string Status = "NEEDS_REVIEW");

/// <summary>
/// Deterministic, explainable duplicate detection across blocks, pages, chapters and books.
/// Runs before any AI-based assessment and always fails open (review flags, never auto-delete).
/// </summary>
public static class DeterministicDuplicateDetector
{
    private const int MinimumExactLength = 60;
    private const int MinimumNearLength = 80;
    private const double NearSimilarityThreshold = 0.82;

    private static readonly Regex MathFragment = new(
        @"(?:[A-Za-zÀ-ỹΔ][A-Za-zÀ-ỹ0-9_]{0,11}\s*)?(?:[=≈≤≥<>+\-−–*/^²³()0-9.,;:\s]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static BlueprintLesson[] Annotate(BlueprintLesson[] rows)
    {
        var candidates = Analyze(rows);
        return rows.Select(row =>
        {
            var pageKey = $"{row.Book}|{row.Page}";
            var chapterKey = $"chapter:{row.Chapter.Trim()}";
            var bookKey = $"book:{row.Book}:{row.Hash}:{row.SourceId:D}";
            var rowCandidates = candidates.Where(candidate =>
                candidate.Scope switch
                {
                    "BLOCK" => candidate.LeftKey.StartsWith($"{row.Page}/", StringComparison.Ordinal) ||
                        candidate.RightKey.StartsWith($"{row.Page}/", StringComparison.Ordinal),
                    "PAGE" => candidate.LeftKey == pageKey || candidate.RightKey == pageKey,
                    "CHAPTER" => string.Equals(candidate.LeftKey, chapterKey, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(candidate.RightKey, chapterKey, StringComparison.OrdinalIgnoreCase),
                    "BOOK" => candidate.LeftKey == bookKey || candidate.RightKey == bookKey,
                    _ => false
                })
                .DistinctBy(candidate => candidate.Id)
                .ToArray();
            return rowCandidates.Length == 0 ? row with { DuplicateCandidates = [] } : row with { DuplicateCandidates = rowCandidates };
        }).ToArray();
    }

    public static DuplicateCandidate[] Analyze(BlueprintLesson[] rows)
    {
        if (rows.Length == 0) return [];
        var results = new List<DuplicateCandidate>();

        var blocks = rows.SelectMany(row => row.Blocks.Select(block =>
        {
            var text = block.EditedText ?? block.Text;
            var normalized = NormalizeText(text);
            var signature = ExtractMathSignature(text);
            return new BlockEntry(row, block, $"{row.Page}/{block.Id}", normalized,
                string.Join(" ", Tokens(normalized)), signature.CompactMath, signature.Numbers,
                Tokens(normalized), IsExemptBlock(row, block));
        })).Where(entry => entry.Normalized.Length > 0).ToArray();

        for (var i = 0; i < blocks.Length; i++)
        for (var j = i + 1; j < blocks.Length; j++)
        {
            var left = blocks[i];
            var right = blocks[j];
            if (left.Key == right.Key) continue;

            var reason = "";
            var kind = "";
            double similarity = 0;
            if (left.Normalized.Length >= MinimumExactLength && left.Normalized == right.Normalized)
            {
                kind = "EXACT";
                reason = "Nội dung khối trùng khớp chính xác sau chuẩn hóa.";
                similarity = 1;
            }
            else if (left.CompactMath.Length > 0 && left.CompactMath == right.CompactMath &&
                     left.Numbers.Length > 0 && left.Numbers.SequenceEqual(right.Numbers))
            {
                kind = "SOLVED_EXAMPLE";
                reason = "Cùng công thức, cùng dữ kiện số và cùng kết quả sau chuẩn hóa.";
                similarity = 1;
            }
            else if (left.Normalized.Length >= MinimumNearLength && right.Normalized.Length >= MinimumNearLength &&
                     !(left.Numbers.Length > 0 && right.Numbers.Length > 0 && !left.Numbers.SequenceEqual(right.Numbers)))
            {
                similarity = Jaccard(left.Tokens, right.Tokens);
                if (similarity >= NearSimilarityThreshold)
                {
                    kind = "NEAR";
                    reason = $"Nội dung khối gần trùng ({similarity:0.00} độ tương đồng token).";
                }
            }

            if (kind.Length == 0) continue;
            var exempt = left.Exempt || right.Exempt;
            var exemption = exempt ? "Khối được đánh dấu ôn tập/củng cố/giàn giáo/tái sử dụng có chủ đích." : null;
            results.Add(Candidate("BLOCK", kind, left.Key, right.Key, reason, similarity, exempt, exemption));
        }

        results.AddRange(DetectPageDuplicates(rows));
        results.AddRange(DetectChapterDuplicates(rows));
        results.AddRange(DetectBookDuplicates(rows));

        return results
            .GroupBy(candidate => candidate.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(candidate => candidate.Scope, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Kind, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.LeftKey, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.RightKey, StringComparer.Ordinal)
            .ToArray();
    }

    private static IEnumerable<DuplicateCandidate> DetectPageDuplicates(BlueprintLesson[] rows)
    {
        var pages = rows.Select(row => new PageEntry(
            $"{row.Book}|{row.Page}",
            row,
            NormalizeText(string.Join("\n", row.Blocks.Select(block => block.EditedText ?? block.Text))),
            row.Blocks.Length > 0 && row.Blocks.All(block => IsExemptBlock(row, block)))).ToArray();
        for (var i = 0; i < pages.Length; i++)
        for (var j = i + 1; j < pages.Length; j++)
        {
            var left = pages[i];
            var right = pages[j];
            if (left.Normalized.Length < MinimumExactLength || right.Normalized.Length < MinimumExactLength) continue;
            if (left.Key == right.Key) continue;
            var exact = left.Normalized == right.Normalized;
            var similarity = exact ? 1 : Jaccard(Tokens(left.Normalized), Tokens(right.Normalized));
            if (!exact && similarity < 0.9) continue;
            var exempt = left.Exempt || right.Exempt;
            yield return Candidate("PAGE", exact ? "EXACT" : "NEAR", left.Key, right.Key,
                exact ? "Toàn bộ nội dung trang trùng khớp sau chuẩn hóa." : $"Nội dung hai trang gần trùng ({similarity:0.00}).",
                similarity, exempt, exempt ? "Trang được đánh dấu ôn tập/khung hướng dẫn." : null);
        }
    }

    private static IEnumerable<DuplicateCandidate> DetectChapterDuplicates(BlueprintLesson[] rows)
    {
        var chapters = rows.GroupBy(row => row.Chapter.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new ChapterEntry(
                group.Key,
                NormalizeText(group.Key + "\n" + string.Join("\n", group.Select(row => row.Title + "\n" +
                    string.Join("\n", row.Blocks.Select(block => block.EditedText ?? block.Text))))),
                group.All(row => row.Blocks.Length > 0 && row.Blocks.All(block => IsExemptBlock(row, block)))))
            .ToArray();
        for (var i = 0; i < chapters.Length; i++)
        for (var j = i + 1; j < chapters.Length; j++)
        {
            var left = chapters[i];
            var right = chapters[j];
            if (left.Normalized.Length < MinimumExactLength || right.Normalized.Length < MinimumExactLength) continue;
            var exact = left.Normalized == right.Normalized;
            var similarity = exact ? 1 : Jaccard(Tokens(left.Normalized), Tokens(right.Normalized));
            if (!exact && similarity < 0.92) continue;
            var exempt = left.Exempt || right.Exempt;
            yield return Candidate("CHAPTER", exact ? "EXACT" : "NEAR",
                $"chapter:{left.Name}", $"chapter:{right.Name}",
                exact ? "Nội dung hai chương trùng khớp sau chuẩn hóa." : $"Nội dung hai chương gần trùng ({similarity:0.00}).",
                similarity, exempt, exempt ? "Chương ôn tập/củng cố được giữ lại." : null);
        }
    }

    private static IEnumerable<DuplicateCandidate> DetectBookDuplicates(BlueprintLesson[] rows)
    {
        var books = rows.GroupBy(row => (row.Book, row.Hash, row.SourceId))
            .Select(group => new BookEntry(
                $"{group.Key.Book}:{group.Key.Hash}:{group.Key.SourceId:D}",
                NormalizeText(string.Join("\n", group.Select(row => string.Join("\n",
                    row.Blocks.Select(block => block.EditedText ?? block.Text))))),
                group.All(row => row.Blocks.Length > 0 && row.Blocks.All(block => IsExemptBlock(row, block)))))
            .Where(book => book.Normalized.Length >= MinimumExactLength)
            .ToArray();
        for (var i = 0; i < books.Length; i++)
        for (var j = i + 1; j < books.Length; j++)
        {
            var left = books[i];
            var right = books[j];
            if (left.Key == right.Key) continue;
            var exact = left.Normalized == right.Normalized;
            var similarity = exact ? 1 : Jaccard(Tokens(left.Normalized), Tokens(right.Normalized));
            if (!exact && similarity < 0.95) continue;
            var exempt = left.Exempt || right.Exempt;
            yield return Candidate("BOOK", exact ? "EXACT" : "NEAR",
                $"book:{left.Key}", $"book:{right.Key}",
                exact ? "Hai sách có nội dung trùng khớp sau chuẩn hóa." : $"Hai sách có nội dung gần trùng ({similarity:0.00}).",
                similarity, exempt, exempt ? "Sách ôn tập được giữ lại." : null);
        }
    }

    private static DuplicateCandidate Candidate(string scope, string kind, string left, string right,
        string reason, double similarity, bool exempt, string? exemption)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{scope}|{kind}|{left}|{right}")))
            .ToLowerInvariant()[..16];
        return new DuplicateCandidate(id, scope, kind, left, right, reason, Math.Round(similarity, 4),
            exempt, exemption, exempt ? "EXEMPT_PRESERVED" : "NEEDS_REVIEW");
    }

    public static bool IsExemptBlock(BlueprintLesson lesson, LessonBlock block)
    {
        var payload = block.Payload;
        var role = (Field(payload, "purpose") + " " + Field(payload, "role") + " " +
            Field(payload, "pedagogicalRole") + " " + Field(payload, "intent") + " " + Field(payload, "reuseReason"))
            .ToLowerInvariant();
        if (Regex.IsMatch(role, @"\b(recap|review|spaced|scaffold|warm[_-]?up|cross[_-]?skill|reuse)\b") ||
            role.Contains("ôn tập") || role.Contains("củng cố") || role.Contains("nhắc lại") || role.Contains("giàn giáo"))
            return true;
        if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("cross_skill_reuse", out var reuse) &&
            (reuse.ValueKind == JsonValueKind.True || reuse.ValueKind == JsonValueKind.String &&
             !string.IsNullOrWhiteSpace(reuse.GetString())))
            return true;
        var text = (block.EditedText ?? block.Text).TrimStart().ToLowerInvariant();
        if (Regex.IsMatch(text, @"^(?:\[?(?:recap|ôn tập|nhắc lại|củng cố|spaced review|scaffold|khung hướng dẫn|kiến thức nền)\]?\s*[:：\-–])"))
            return true;
        return false;
    }

    private static string NormalizeText(string value)
    {
        var normalized = (value ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant();
        normalized = Regex.Replace(normalized, @"\s+", " ").Trim();
        return normalized;
    }

    private static string Compact(string value) =>
        Regex.Replace(NormalizeText(value), @"\s+", "");

    private static string[] Tokens(string normalized) =>
        Regex.Matches(normalized, @"[\p{L}\p{N}]+").Select(match => match.Value).ToArray();

    private static double Jaccard(string[] left, string[] right)
    {
        var a = left.ToHashSet(StringComparer.Ordinal);
        var b = right.ToHashSet(StringComparer.Ordinal);
        if (a.Count == 0 || b.Count == 0) return 0;
        var intersection = a.Count(b.Contains);
        var union = a.Count + b.Count - intersection;
        return union == 0 ? 0 : (double)intersection / union;
    }

    private static readonly HashSet<string> UnitTokens = new(StringComparer.Ordinal)
    {
        "a", "v", "ω", "ohm", "w", "j", "n", "m", "cm", "mm", "km", "kg", "g", "s", "h", "mol", "pa", "hz", "đồng"
    };

    private static (string CompactMath, string[] Numbers) ExtractMathSignature(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ("", []);
        var equations = ExtractEquations(text);
        if (equations.Length == 0) return ("", []);
        var numbers = Regex.Matches(string.Join("|", equations), @"\d+(?:\.\d+)?")
            .Select(match => match.Value.TrimStart('0'))
            .Select(value => value.StartsWith('.') ? "0" + value : value)
            .Where(value => value.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        return (string.Join("|", equations.OrderBy(equation => equation, StringComparer.Ordinal)), numbers);
    }

    internal static string NormalizeMath(string value)
    {
        var normalized = (value ?? "").Normalize(NormalizationForm.FormC).ToLowerInvariant();
        normalized = normalized
            .Replace('−', '-').Replace('–', '-').Replace('—', '-')
            .Replace('×', '*').Replace('·', '*').Replace('÷', '/');
        normalized = Regex.Replace(normalized, @"(?<=\d),(?=\d)", ".");
        // A dot outside a decimal number is a multiplication operator (I.R, 0,2.40) or a
        // sentence terminator; both are stripped when a run boundary is reached.
        normalized = Regex.Replace(normalized, @"(?<!\d)\.|\.(?!\d)", " * ");
        normalized = Regex.Replace(normalized, @"[,;:]", " | ");
        return Regex.Replace(normalized, @"\s+", " ").Trim();
    }

    internal static string[] ExtractEquations(string text)
    {
        var normalized = NormalizeMath(text);
        var tokens = Regex.Matches(normalized, @"[a-zà-ỹ0-9²³]+(?:\.[0-9]+)?|[=+\-*/^()|]")
            .Select(match => match.Value).ToArray();
        var equations = new HashSet<string>(StringComparer.Ordinal);
        var run = new List<string>();
        void Flush()
        {
            var segments = new List<string>();
            var current = new List<string>();
            foreach (var token in run)
            {
                if (token == "=")
                {
                    AddSegment(segments, current);
                    current = [];
                }
                else current.Add(token);
            }
            AddSegment(segments, current);
            if (segments.Count < 2) { run.Clear(); return; }
            var first = segments[0];
            var second = segments[1];
            var last = segments[^1];
            var firstIsVariable = Regex.IsMatch(first, @"^[a-zà-ỹ]$");
            if (firstIsVariable && !Regex.IsMatch(second, @"\d") && second.Length > 0)
                equations.Add(first + "=" + second);
            if (firstIsVariable && Regex.IsMatch(last, @"\d") && last != first)
                equations.Add(first + "=" + last);
            else if (segments.Count == 2 && Regex.IsMatch(second, @"\d") && first.Length > 0)
                equations.Add(first + "=" + second);
            run.Clear();
        }

        foreach (var token in tokens)
        {
            if (MathToken(token)) run.Add(token);
            else Flush();
        }
        Flush();
        return equations.OrderBy(value => value, StringComparer.Ordinal).ToArray();
    }

    private static bool MathToken(string token)
    {
        if (token is "=" or "+" or "-" or "*" or "/" or "^" or "(" or ")") return true;
        if (token.Length == 0) return false;
        if (token.Any(ch => ch is '²' or '³')) return true;
        if (token.Any(char.IsDigit)) return true;
        if (token.Length == 1 && char.IsLetter(token[0])) return true;
        return UnitTokens.Contains(token);
    }

    private static void AddSegment(List<string> segments, List<string> tokens)
    {
        while (tokens.Count > 0 && tokens[^1] is "+" or "-" or "*" or "/" or "^" or "(") tokens.RemoveAt(tokens.Count - 1);
        while (tokens.Count > 0 && tokens[0] is "*" or "/" or "^" or ")") tokens.RemoveAt(0);
        if (tokens.Count > 1 && UnitTokens.Contains(tokens[^1]) && tokens.Any(token => token.Any(char.IsDigit)))
            tokens.RemoveAt(tokens.Count - 1);
        var compact = string.Concat(tokens);
        if (compact.Length is >= 1 and <= 80) segments.Add(compact);
        else segments.Add("");
    }

    private sealed record BlockEntry(BlueprintLesson Row, LessonBlock Block, string Key, string Normalized,
        string CompactText, string CompactMath, string[] Numbers, string[] Tokens, bool Exempt);

    private sealed record PageEntry(string Key, BlueprintLesson Row, string Normalized, bool Exempt);
    private sealed record ChapterEntry(string Name, string Normalized, bool Exempt);
    private sealed record BookEntry(string Key, string Normalized, bool Exempt);
}
