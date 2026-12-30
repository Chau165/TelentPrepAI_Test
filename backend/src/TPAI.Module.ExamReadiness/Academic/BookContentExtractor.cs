using System.Text;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record PageRef(string PageId, string Title, string? ChapterTitle, string? ChapterId = null);
public sealed record ExtractedLesson(string PageId, string Title, string BodyText, IReadOnlyList<string> Citations)
{
    public LessonBlock[] Blocks { get; init; } = [];
    public JsonElement[] SourceAnchors { get; init; } = [];
    public bool Complete { get; init; } = true;
}

/// <summary>
/// Defensive extraction of substantive lesson bodies from DeepTutor Book/Spine/Page JSON.
/// Title-only payloads are intentionally NOT substantive: IsSubstantive requires real body text.
/// Field names follow common DeepTutor block shapes; the live payload captured in Gate F is authoritative.
/// </summary>
public static class BookContentExtractor
{
    private static readonly string[] BodyKeys = ["text", "content", "body", "markdown", "latex", "html", "value", "intro", "caption", "key_takeaway", "question", "explanation", "front", "back", "bridge_text"];
    private static readonly string[] TitleKeys = ["title", "name", "heading"];
    private static readonly string[] CitationKeys = ["citation", "citations", "source", "sources", "reference", "references", "source_refs", "sourceRefs", "anchors", "source_anchors"];
    private static readonly string[] IdKeys = ["page_id", "pageId", "id"];

    public static IReadOnlyList<PageRef> EnumeratePages(JsonElement root)
    {
        var pages = new List<PageRef>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        WalkPages(root, null, 0, pages, seen);
        return pages;
    }

    private static void WalkPages(JsonElement el, string? chapter, int depth, List<PageRef> pages, HashSet<string> seen, bool inPagesArray = false)
    {
        if (depth > 8) return;
        if (el.ValueKind == JsonValueKind.Array) { foreach (var item in el.EnumerateArray()) WalkPages(item, chapter, depth + 1, pages, seen, inPagesArray); return; }
        if (el.ValueKind != JsonValueKind.Object) return;

        var title = FirstString(el, TitleKeys);
        var hasPagesArray = el.EnumerateObject().Any(p => p.Name.Equals("pages", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Array);
        var currentChapter = hasPagesArray && !string.IsNullOrWhiteSpace(title) ? title : chapter;

        var pageId = FirstString(el, IdKeys);
        var isPageEntry = !string.IsNullOrWhiteSpace(pageId)
            && (inPagesArray || HasPageLikeContext(el))
            && !hasPagesArray;
        if (isPageEntry && seen.Add(pageId!))
        {
            pages.Add(new PageRef(pageId!, string.IsNullOrWhiteSpace(title) ? "Trang học" : title!, currentChapter, FirstString(el, ["chapter_id", "chapterId"])));
        }
        foreach (var prop in el.EnumerateObject())
        {
            var childInPages = prop.Name.Equals("pages", StringComparison.OrdinalIgnoreCase);
            WalkPages(prop.Value, currentChapter, depth + 1, pages, seen, childInPages);
        }
    }

    private static bool HasPageLikeContext(JsonElement obj)
    {
        // Page entries typically carry blocks/content or sit under a "pages" key (handled by caller recursion via property name check in WalkPagesObjects).
        return obj.EnumerateObject().Any(p =>
            p.Name.Equals("blocks", StringComparison.OrdinalIgnoreCase)
            || p.Name.Equals("content", StringComparison.OrdinalIgnoreCase)
            || p.Name.Equals("page_id", StringComparison.OrdinalIgnoreCase)
            || p.Name.Equals("pageId", StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<ExtractedLesson> ExtractLessons(JsonElement pageInput)
    {
        // Live GET/compile payloads wrap the page: {page:{...}, generation:{...}} — unwrap first.
        var page = pageInput.ValueKind == JsonValueKind.Object && pageInput.TryGetProperty("page", out var inner) && inner.ValueKind == JsonValueKind.Object ? inner : pageInput;
        var pageId = FirstString(page, IdKeys) ?? FirstString(pageInput, IdKeys) ?? "";
        var title = FirstString(page, TitleKeys) ?? "Bài học";
        var body = new StringBuilder();
        var blocks = LessonBlock.Read(page);
        if (page.TryGetProperty("blocks", out _)) body.Append(LessonBlock.Body(blocks));
        else CollectBody(page, 0, body);
        var prose = body.ToString().Trim();
        var complete = !LessonBlock.Artifact(prose) && blocks.All(b => b.Error == null) &&
            LessonBlock.Field(page, "status") is not ("partial" or "error" or "failed" or "pending" or "generating");
        var citations = new List<string>();
        CollectCitations(page, 0, citations);
        return [new ExtractedLesson(pageId, title, complete ? prose : "", citations.Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
        {
            Blocks = blocks, Complete = complete,
            SourceAnchors = LessonBlock.Anchors(page)
        }];
    }

    /// <summary>Collect one ExtractedLesson per page-like object found under "pages" arrays (or the root page itself).</summary>
    public static IReadOnlyList<ExtractedLesson> ExtractLessonsFromBook(JsonElement root)
    {
        var lessons = new List<ExtractedLesson>();
        var pages = EnumeratePages(root);
        if (pages.Count == 0)
        {
            lessons.AddRange(ExtractLessons(root));
            return lessons;
        }
        var byId = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        CollectPageObjects(root, 0, byId);
        foreach (var pageRef in pages)
        {
            if (byId.TryGetValue(pageRef.PageId, out var pageEl))
            {
                var extracted = ExtractLessons(pageEl)[0];
                lessons.Add(extracted with { Title = string.IsNullOrWhiteSpace(extracted.Title) ? pageRef.Title : extracted.Title });
            }
            else
            {
                lessons.Add(new ExtractedLesson(pageRef.PageId, pageRef.Title, "", []));
            }
        }
        return lessons;
    }

    private static void CollectPageObjects(JsonElement el, int depth, Dictionary<string, JsonElement> byId, bool inPagesArray = false)
    {
        if (depth > 8) return;
        if (el.ValueKind == JsonValueKind.Array) { foreach (var i in el.EnumerateArray()) CollectPageObjects(i, depth + 1, byId, inPagesArray); return; }
        if (el.ValueKind != JsonValueKind.Object) return;
        var id = FirstString(el, IdKeys);
        if (!string.IsNullOrWhiteSpace(id) && (inPagesArray || HasPageLikeContext(el))) byId.TryAdd(id!, el.Clone());
        foreach (var p in el.EnumerateObject()) CollectPageObjects(p.Value, depth + 1, byId, p.Name.Equals("pages", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsSubstantive(IReadOnlyList<ExtractedLesson> lessons)
    {
        if (lessons.Count == 0 || lessons.Any(l => !l.Complete)) return false;
        var total = lessons.Sum(l => l.BodyText.Split('\n').Where(s => !s.TrimStart().StartsWith('#')).Sum(s => s.Length));
        var max = lessons.Count == 0 ? 0 : lessons.Max(l => l.BodyText.Length);
        return total >= 300 && max >= 150;
    }

    private static void CollectBody(JsonElement el, int depth, StringBuilder body)
    {
        if (depth > 10) return;
        if (el.ValueKind == JsonValueKind.Array) { foreach (var item in el.EnumerateArray()) CollectBody(item, depth + 1, body); return; }
        if (el.ValueKind != JsonValueKind.Object) return;

        var type = FirstString(el, ["type", "kind"]);
        if (type is "figure" or "interactive" or "code" or "animation") return;
        var isHeadingBlock = type is not null && type.Contains("heading", StringComparison.OrdinalIgnoreCase);
        foreach (var prop in el.EnumerateObject())
        {
            var key = prop.Name.ToLowerInvariant();
            if (key is "code" or "html" or "script" || TitleKeys.Contains(key) || CitationKeys.Contains(key) || key == "id" || key == "page_id" || key == "type" || key == "kind") continue;
            if (BodyKeys.Contains(key) && prop.Value.ValueKind == JsonValueKind.String)
            {
                var text = prop.Value.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    if (body.Length > 0) body.Append('\n');
                    body.Append(isHeadingBlock ? "" : text);
                }
                continue;
            }
            CollectBody(prop.Value, depth + 1, body);
        }
    }

    private static void CollectCitations(JsonElement el, int depth, List<string> citations)
    {
        if (depth > 8) return;
        if (el.ValueKind == JsonValueKind.Array) { foreach (var item in el.EnumerateArray()) CollectCitations(item, depth + 1, citations); return; }
        if (el.ValueKind != JsonValueKind.Object) return;
        foreach (var prop in el.EnumerateObject())
        {
            if (CitationKeys.Contains(prop.Name.ToLowerInvariant()))
            {
                CollectStrings(prop.Value, citations);
                continue;
            }
            CollectCitations(prop.Value, depth + 1, citations);
        }
    }

    private static void CollectStrings(JsonElement el, List<string> values)
    {
        if (values.Count >= 500) throw new AcademicValidationException("Quá nhiều trích dẫn.");
        if (el.ValueKind == JsonValueKind.String)
        {
            var v = el.GetString()?.Trim();
            if (!string.IsNullOrWhiteSpace(v)) values.Add(v);
            return;
        }
        if (el.ValueKind == JsonValueKind.Array) { foreach (var i in el.EnumerateArray()) CollectStrings(i, values); return; }
        if (el.ValueKind == JsonValueKind.Object)
        {
            // Producer-declared evidence roles are untrusted retrieval or
            // ownership context, not independently established citations.
            // The original anchor remains on the lesson/block for audit and
            // for the independent verifier. Legacy anchors have no role.
            if (el.TryGetProperty("evidence_role", out var role) &&
                role.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(role.GetString())) return;
            foreach (var p in el.EnumerateObject())
            {
                if (p.Name.Equals("name", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("file", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("path", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("title", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("text", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("snippet", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("ref", StringComparison.OrdinalIgnoreCase))
                    CollectStrings(p.Value, values);
            }
        }
    }

    private static string? FirstString(JsonElement obj, string[] keys)
    {
        if (obj.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in keys)
        {
            foreach (var prop in obj.EnumerateObject())
            {
                if (prop.Name.Equals(key, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                {
                    var v = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(v)) return v;
                }
            }
        }
        return null;
    }
}
