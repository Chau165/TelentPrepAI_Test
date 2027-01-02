using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using static TPAI.Module.ExamReadiness.Academic.LessonBlock;

namespace TPAI.Module.ExamReadiness.Academic;

public record CoverageItem(int? PdfPage, string Label, string Excerpt, string State, string[] Blocks)
{
    public string TextMatch { get; init; } = "NONE";
    public string SourceAlignment { get; init; } = "UNASSESSED";
    public string InstructionalCoverage { get; init; } = "UNASSESSED";
    public string AcademicCorrectness { get; init; } = "UNASSESSED";
    public Guid? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? ReviewNote { get; init; }
    public MachineCoverageVerification? MachineVerification { get; init; }
    public CoverageVerificationDiagnostic? LastDiagnostic { get; init; }
}
public record SourceMatch(string BlockId, int PdfPage, string Snippet);

public sealed class SourceCoverage(string[] pages)
{
    static string Compact(string s) => Regex.Replace(s.Normalize().ToLowerInvariant(), @"\s+", "");
    static readonly HashSet<string> Negators = new(StringComparer.OrdinalIgnoreCase)
    {
        "không", "chưa", "chẳng", "not", "never", "no", "without", "cannot"
    };
    readonly string[] index = pages.Select(Compact).ToArray();

    public static bool IsHeadingOnlyTarget(CoverageItem item) =>
        !string.IsNullOrWhiteSpace(item.Excerpt) &&
        string.Equals(item.Excerpt.Trim(), item.Label.Trim(), StringComparison.OrdinalIgnoreCase);

    public static SourceCoverage Read(string file, CancellationToken ct)
    {
        if (!file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) return new([]);
        try
        {
            using var pdf = PdfDocument.Open(file);
            if (pdf.NumberOfPages > 150) return new([]);
            var pages = new List<string>();
            foreach (var page in pdf.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                var text = ContentOrderTextExtractor.GetText(page);
                pages.Add(text.Length <= 40000 ? text : "");
            }
            return new(pages.ToArray());
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException)
        {
            // An unreadable PDF is a review gap, never evidence.
            return new([]);
        }
    }

    public SourceMatch[] Match(LessonBlock[] blocks, string kb, int minimumLength = 16)
    {
        var matches = new List<SourceMatch>();
        foreach (var block in blocks)
        foreach (var anchor in block.SourceAnchors)
        {
            if (Field(anchor,"kind") != "kb" || Field(anchor,"kb_name") != kb) continue;
            var raw = Field(anchor,"snippet");
            var snippet = Compact(raw);
            if (snippet.Length < minimumLength || !Compact(block.Text).Contains(snippet)) continue;
            var found = Array.FindIndex(index, p => p.Contains(snippet));
            if (found >= 0 && Array.FindIndex(index, found+1, p => p.Contains(snippet)) < 0)
                matches.Add(new(block.Id, found+1, raw));
        }
        return matches.ToArray();
    }

    public CoverageItem[] Targets()
    {
        var rows = new List<CoverageItem>();
        for (int i = 0; i < pages.Length; i++)
        {
            var lines = pages[i].Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) rows.Add(new(i+1,"Thiếu văn bản", "", "NOT_VERIFIABLE", []));
            for (int j = 0; j < lines.Length; j++)
            {
                if (!Regex.IsMatch(lines[j], @"^(Bài\s+(?:[A-Z]|\d+)\s*[—–-]|Ví dụ\s*\d+|Mục tiêu\b|\d{2}\s*/)", RegexOptions.IgnoreCase)) continue;
                var excerpt = string.Join(" ", lines.Skip(j).Take(4).TakeWhile((s,k) =>
                    k == 0 || !Regex.IsMatch(s, @"^(Bài |Ví dụ |Đáp án|Lời giải|Bước |Kết quả)")));
                // A section heading followed immediately by an answer/solution marker is
                // metadata, not an instructional obligation. Sending it to the coverage
                // verifier creates a false technical failure with no teachable content.
                if (string.Equals(excerpt.Trim(), lines[j].Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add(new(i+1, lines[j][..Math.Min(80,lines[j].Length)], excerpt[..Math.Min(450,excerpt.Length)], "NEEDS_REVIEW", []));
                if (rows.Count >= 80) return [.. rows, new(null,"Vượt giới hạn đối chiếu", "", "NOT_VERIFIABLE", [])];
            }
        }
        return rows.Count > 0 ? rows.ToArray() : [new(null,"Không trích được mục tiêu từ PDF", "", "NOT_VERIFIABLE", [])];
    }

    public static CoverageItem[] Evaluate(CoverageItem[] targets, IEnumerable<BlueprintLesson> lessons)
    {
        var allLessons = lessons.ToArray();
        var blocks = allLessons.SelectMany(l => l.Blocks.Select(b =>
        {
            var text = (b.EditedText ?? b.Text).Normalize().ToLowerInvariant();
            return (Id: $"{l.Page}/{b.Id}", RawText: text, Text: Compact(text));
        })).ToArray();
        return targets.Select(t =>
        {
            if (t.MachineVerification is { } machine && machine.Valid(t.Excerpt, allLessons))
                return t with { State = "COVERED", SourceAlignment = "SUPPORTED", InstructionalCoverage = "COVERED",
                    AcademicCorrectness = "CORRECT", Blocks = machine.BlockIds };
            if (t.Excerpt == "") return t with { State = "NOT_VERIFIABLE", TextMatch = "NONE", Blocks = [] };
            var excerpt = Compact(t.Excerpt);
            var exact = blocks.Where(b => ContainsUnnegated(b.RawText, b.Text, excerpt)).Select(b => b.Id).ToArray();
            var fragments = t.Excerpt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var parts = Enumerable.Range(0,Math.Max(0,fragments.Length-5))
                .Select(i => Compact(string.Join("",fragments.Skip(i).Take(6)))).Where(x => x.Length >= 16).ToArray();
            var partial = blocks.Where(b => parts.Any(p => ContainsUnnegated(b.RawText, b.Text, p))).Select(b => b.Id).ToArray();
            var textMatch = exact.Length > 0 ? "EXACT" : partial.Length > 0 ? "PARTIAL" : "NONE";
            var suggestions = exact.Length > 0 ? exact : partial;
            var currentBlockIds = blocks.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
            var reviewed = t.ReviewedBy is { } reviewer && reviewer != Guid.Empty &&
                t.ReviewedAt is { } reviewedAt && reviewedAt <= DateTime.UtcNow.AddMinutes(1) &&
                !string.IsNullOrWhiteSpace(t.ReviewNote);
            var evidenceBlocks = reviewed
                ? t.Blocks.Where(currentBlockIds.Contains).Distinct(StringComparer.Ordinal).ToArray()
                : suggestions;
            if (reviewed && evidenceBlocks.Length != t.Blocks.Distinct(StringComparer.Ordinal).Count()) reviewed = false;
            var rejected = t.SourceAlignment is "CONTRADICTED" or "INSUFFICIENT" or "NOT_VERIFIABLE" ||
                t.InstructionalCoverage is "NOT_COVERED" or "NOT_VERIFIABLE" ||
                t.AcademicCorrectness is "INCORRECT" or "NOT_VERIFIABLE";
            var covered = reviewed && evidenceBlocks.Length > 0 && t.SourceAlignment == "SUPPORTED" &&
                t.InstructionalCoverage == "COVERED" && t.AcademicCorrectness == "CORRECT";
            var state = covered ? "COVERED" : reviewed && rejected ? "BLOCKED" : "NEEDS_REVIEW";
            return t with { State = state, TextMatch = textMatch, Blocks = evidenceBlocks };
        }).ToArray();
    }

    private static bool ContainsUnnegated(string rawText, string compactText, string phrase)
    {
        if (phrase.Length == 0) return false;
        var at = compactText.IndexOf(phrase, StringComparison.Ordinal);
        while (at >= 0)
        {
            var rawStart = RawOffset(rawText, at);
            var rawEnd = RawOffset(rawText, at + phrase.Length - 1) + 1;
            if (!HasNegationBefore(rawText, rawStart) && !HasNegationAfter(rawText, rawEnd)) return true;
            at = compactText.IndexOf(phrase, at + 1, StringComparison.Ordinal);
        }
        return false;
    }

    private static int RawOffset(string rawText, int compactOffset)
    {
        var current = 0;
        for (var i = 0; i < rawText.Length; i++)
        {
            if (char.IsWhiteSpace(rawText[i])) continue;
            if (current++ == compactOffset) return i;
        }
        return rawText.Length;
    }

    private static bool HasNegationBefore(string text, int matchStart)
    {
        var boundary = text.LastIndexOfAny(['.', '!', '?', ';', '\r', '\n'], Math.Max(0, matchStart - 1));
        var prefix = text[(boundary + 1)..matchStart];
        var words = Regex.Matches(prefix, @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            .ToArray();
        var first = Math.Max(0, words.Length - 8);
        for (var i = first; i < words.Length; i++)
        {
            if (!Negators.Contains(words[i])) continue;
            var next = i + 1 < words.Length ? words[i + 1] : "";
            if (words[i].Equals("không", StringComparison.OrdinalIgnoreCase) && next.Equals("chỉ", StringComparison.OrdinalIgnoreCase)) continue;
            if (words[i].Equals("not", StringComparison.OrdinalIgnoreCase) && next.Equals("only", StringComparison.OrdinalIgnoreCase)) continue;
            return true;
        }
        return false;
    }

    private static bool HasNegationAfter(string text, int matchEnd)
    {
        var boundary = text.IndexOfAny(['.', '!', '?', ';', '\r', '\n'], matchEnd);
        var suffix = text[matchEnd..(boundary < 0 ? text.Length : boundary)];
        var words = Regex.Matches(suffix, @"[\p{L}\p{N}]+")
            .Select(match => match.Value)
            .Take(8)
            .ToArray();
        for (var i = 0; i < words.Length; i++)
        {
            if (!Negators.Contains(words[i])) continue;
            var next = i + 1 < words.Length ? words[i + 1] : "";
            if (words[i].Equals("không", StringComparison.OrdinalIgnoreCase) && next.Equals("chỉ", StringComparison.OrdinalIgnoreCase)) continue;
            if (words[i].Equals("not", StringComparison.OrdinalIgnoreCase) && next.Equals("only", StringComparison.OrdinalIgnoreCase)) continue;
            return true;
        }
        return false;
    }
}
