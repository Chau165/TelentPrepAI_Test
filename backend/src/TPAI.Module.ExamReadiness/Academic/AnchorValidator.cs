using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record NormalizedSourceAnchor(
    string AliasSource,
    JsonElement RawAnchor,
    string Quote,
    int? PdfPage,
    int? SpanStart,
    int? SpanEnd,
    string DocumentSha256,
    string ExtractionVersion);

public sealed record AnchorVerificationResult(
    string Status,
    double Confidence,
    int AmbiguityCount,
    string Reason);

/// <summary>
/// Validates source anchors against immutable extracted page text using explicit
/// Unicode code-point, page-local, 0-based half-open span semantics.
/// Never fabricates offsets for legacy end=0 spans.
/// </summary>
public static class AnchorValidator
{
    public const string SpanSemantics = "unicode_codepoint_page_local_0based_half_open";
    public const string DefaultExtractionVersion = "pymupdf-text-v1";

    public static IReadOnlyList<NormalizedSourceAnchor> NormalizeFromBlock(JsonElement block)
    {
        if (block.ValueKind != JsonValueKind.Object) return [];
        var result = new List<NormalizedSourceAnchor>();
        CollectAlias(block, "source_anchors", "source_anchors", result);
        CollectAlias(block, "sourceAnchors", "sourceAnchors", result);
        if (block.TryGetProperty("params", out var parameters) && parameters.ValueKind == JsonValueKind.Object)
            CollectAlias(parameters, "anchors", "params.anchors", result);
        return result;
    }

    private static void CollectAlias(JsonElement container, string key, string aliasLabel, List<NormalizedSourceAnchor> target)
    {
        if (!container.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array) return;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var quote = Str(item, "quote");
            if (quote.Length == 0) quote = Str(item, "snippet");
            var pdfPage = item.TryGetProperty("pdf_page", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var pn)
                ? pn : (int?)null;
            int? start = null, end = null;
            if (item.TryGetProperty("span", out var span) && span.ValueKind == JsonValueKind.Object)
            {
                if (span.TryGetProperty("start", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt32(out var sv))
                    start = sv;
                if (span.TryGetProperty("end", out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var ev))
                    end = ev;
            }
            var sha = Str(item, "source_document_sha256");
            if (sha.Length == 0) sha = Str(item, "document_sha256");
            var version = Str(item, "extraction_version");
            target.Add(new NormalizedSourceAnchor(aliasLabel, item.Clone(), quote, pdfPage, start, end, sha, version));
        }
    }

    public static AnchorVerificationResult VerifyAgainstPages(
        JsonElement anchor,
        IReadOnlyList<string> pages,
        string expectedDocumentSha256,
        string? expectedExtractionVersion = null)
    {
        if (anchor.ValueKind != JsonValueKind.Object || !anchor.EnumerateObject().Any())
            return new("MISSING_ANCHOR", 0, 0, "Anchor is missing or empty.");

        var quote = Str(anchor, "quote");
        if (quote.Length == 0) quote = Str(anchor, "snippet");
        if (quote.Length == 0)
            return new("MISSING_ANCHOR", 0, 0, "Anchor contains neither quote nor snippet.");

        var anchorSha = Str(anchor, "source_document_sha256");
        if (anchorSha.Length == 0) anchorSha = Str(anchor, "document_sha256");
        if (anchorSha.Length == 0 || !string.Equals(anchorSha, expectedDocumentSha256, StringComparison.OrdinalIgnoreCase))
            return new("WRONG_DOCUMENT_HASH", 0, 0, "Anchor document SHA-256 does not match the source document.");

        var anchorVer = Str(anchor, "extraction_version");
        if (!string.IsNullOrWhiteSpace(expectedExtractionVersion) && anchorVer.Length > 0 &&
            !string.Equals(anchorVer, expectedExtractionVersion, StringComparison.Ordinal))
            return new("WRONG_EXTRACTION_VERSION", 0, 0, $"Anchor extraction version '{anchorVer}' != '{expectedExtractionVersion}'.");

        if (!anchor.TryGetProperty("pdf_page", out var pageEl) || pageEl.ValueKind != JsonValueKind.Number ||
            !pageEl.TryGetInt32(out var pdfPage) || pdfPage < 1 || pdfPage > pages.Count)
            return new("INVALID_SPAN", 0, 0, "pdf_page is missing or out of range.");

        var pageText = pages[pdfPage - 1] ?? "";
        var normalizedQuote = NormalizeEvidence(quote);

        if (anchor.TryGetProperty("span", out var spanEl) && spanEl.ValueKind == JsonValueKind.Object)
        {
            var hasStart = spanEl.TryGetProperty("start", out var sEl) && sEl.ValueKind == JsonValueKind.Number && sEl.TryGetInt32(out var sVal);
            var hasEnd = spanEl.TryGetProperty("end", out var eEl) && eEl.ValueKind == JsonValueKind.Number && eEl.TryGetInt32(out var eVal);
            if (!hasStart || !hasEnd)
                return new("INVALID_SPAN", 0, 0, "Span object must include integer start and end.");
            if (spanEl.GetProperty("end").GetInt32() == 0)
                return new("LEGACY_UNBOUNDED_END_ZERO", 0, 0, "Legacy manifest span uses end=0; requires re-extraction or human review.");
            var start = spanEl.GetProperty("start").GetInt32();
            var end = spanEl.GetProperty("end").GetInt32();
            if (start < 0 || end <= start || end > pageText.Length)
                return new("INVALID_SPAN", 0, 0, $"Span [{start}, {end}) out of bounds for page length {pageText.Length}.");
            var sliced = NormalizeEvidence(pageText[start..end]);
            if (sliced == normalizedQuote || (normalizedQuote.Length >= 16 && (sliced.Contains(normalizedQuote, StringComparison.Ordinal) || normalizedQuote.Contains(sliced, StringComparison.Ordinal))))
                return new("VERIFIED_EXACT", 1.0, 1, "Normalized quote matches page slice at recorded span.");
            return new("TEXT_MISMATCH", 0, 0, "Page slice at recorded span does not match anchor quote.");
        }

        var normalizedPage = NormalizeEvidence(pageText);
        var count = CountOccurrences(normalizedPage, normalizedQuote);
        if (count == 1) return new("VERIFIED_EXACT", 0.95, 1, "Unique normalized match on page.");
        if (count > 1) return new("AMBIGUOUS_MATCH", 0.4, count, $"Quote appears {count} times on page {pdfPage}.");

        var qTokens = Regex.Matches(normalizedQuote, @"[\p{L}\p{N}]{2,}").Select(m => m.Value).Distinct().ToArray();
        if (qTokens.Length > 0)
        {
            var hits = qTokens.Count(t => normalizedPage.Contains(t, StringComparison.Ordinal));
            var ratio = (double)hits / qTokens.Length;
            if (ratio >= 0.75)
                return new("APPROXIMATE_MATCH", Math.Round(ratio, 3), 0, $"Approximate overlap ({ratio:F2}); needs human review.");
        }
        return new("TEXT_MISMATCH", 0, 0, "Quote not found on specified page.");
    }

    public static string NormalizeEvidence(string text)
    {
        var s = (text ?? "").Normalize(NormalizationForm.FormKC);
        s = Regex.Replace(s, @"-\s*\r?\n\s*", "");
        s = s.Replace('−', '-').Replace('–', '-').Replace('—', '-')
             .Replace("²", "^2").Replace("³", "^3")
             .Replace(@"\Omega", "Ω").Replace("≠", "!=");
        return Regex.Replace(s, @"\s+", " ").Trim().ToLowerInvariant();
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        if (needle.Length == 0) return 0;
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }
        return count;
    }

    private static string Str(JsonElement el, string key) =>
        el.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() ?? "" : "";
}
