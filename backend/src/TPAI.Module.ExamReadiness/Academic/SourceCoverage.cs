using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using static TPAI.Module.ExamReadiness.Academic.LessonBlock;

namespace TPAI.Module.ExamReadiness.Academic;

public record CoverageItem(int? PdfPage, string Label, string Excerpt, string State, string[] Blocks);
public record SourceMatch(string BlockId, int PdfPage, string Snippet);

public sealed class SourceCoverage(string[] pages)
{
    static string Compact(string s) => Regex.Replace(s.Normalize().ToLowerInvariant(), @"\s+", "");
    readonly string[] index = pages.Select(Compact).ToArray();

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
                rows.Add(new(i+1, lines[j][..Math.Min(80,lines[j].Length)], excerpt[..Math.Min(450,excerpt.Length)], "MISSING", []));
                if (rows.Count >= 80) return [.. rows, new(null,"Vượt giới hạn đối chiếu", "", "NOT_VERIFIABLE", [])];
            }
        }
        return rows.Count > 0 ? rows.ToArray() : [new(null,"Không trích được mục tiêu từ PDF", "", "NOT_VERIFIABLE", [])];
    }

    public static CoverageItem[] Evaluate(CoverageItem[] targets, IEnumerable<BlueprintLesson> lessons)
    {
        var blocks = lessons.SelectMany(l => l.Blocks.Select(b => (Id: $"{l.Page}/{b.Id}", Text: Compact(b.EditedText ?? b.Text)))).ToArray();
        return targets.Select(t =>
        {
            if (t.Excerpt == "") return t;
            var exact = blocks.Where(b => b.Text.Contains(Compact(t.Excerpt))).Select(b => b.Id).ToArray();
            if (exact.Length > 0) return t with { State = "COVERED", Blocks = exact };
            var fragments = t.Excerpt.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var parts = Enumerable.Range(0,Math.Max(0,fragments.Length-5))
                .Select(i => Compact(string.Join("",fragments.Skip(i).Take(6)))).Where(x => x.Length >= 16).ToArray();
            var partial = blocks.Where(b => parts.Any(p => b.Text.Contains(p))).Select(b => b.Id).ToArray();
            return t with { State = partial.Length > 0 ? "PARTIAL" : "MISSING", Blocks = partial };
        }).ToArray();
    }
}
