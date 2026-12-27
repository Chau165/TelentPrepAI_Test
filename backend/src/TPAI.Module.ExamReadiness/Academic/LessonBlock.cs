using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

public record LessonBlock(string Id, string Type, string Status, string Title, JsonElement Payload,
    JsonElement[] SourceAnchors, string Text, string? Error, string? EditedText = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EditedFigureContent = null)
{
    // Original producer payload retained when a deterministic local repair changes structure-preserving content.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? OriginalPayload { get; init; }
    public static string Field(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!.Trim() : "";

    public static JsonElement[] Items(JsonElement e, string key) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(x => x.Clone()).ToArray() : [];

    public static JsonElement[] Anchors(JsonElement element)
    {
        var direct = Items(element, "source_anchors").Concat(Items(element, "sourceAnchors"));
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("params", out var parameters))
            direct = direct.Concat(Items(parameters, "anchors"));
        return direct.Select(NormalizeAnchor).DistinctBy(a => a.GetRawText()).ToArray();
    }

    /// <summary>
    /// Upstream sometimes places the knowledge-base name in `ref` with an empty
    /// `kb_name`. Copy it over deterministically; never invent a value.
    /// </summary>
    public static JsonElement NormalizeAnchor(JsonElement anchor)
    {
        if (anchor.ValueKind != JsonValueKind.Object) return anchor;
        var kbName = Field(anchor, "kb_name");
        var reference = Field(anchor, "ref");
        if (kbName.Length > 0 || reference.Length == 0) return anchor;
        var node = System.Text.Json.Nodes.JsonNode.Parse(anchor.GetRawText()) as System.Text.Json.Nodes.JsonObject;
        if (node is null) return anchor;
        node["kb_name"] = reference;
        return JsonSerializer.Deserialize<JsonElement>(node.ToJsonString());
    }

    public static bool Artifact(string s) => Regex.IsMatch(s,
        """(?im)^\s*(?:[{\[]\s*["']|["']?(?:type|datasets|data|options|labels)["']?\s*:|(?:const|let|var|function)\s+\w+|(?:document|window)\.|new Chart\b|\x60{3}(?:html|javascript|js|json|mermaid|svg)\b)|<\s*(?:!doctype|/?[a-z][\w:-]*(?:\s[^<>]*)?/?)>|["']?datasets["']?\s*:""",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(300));

    public static LessonBlock[] Read(JsonElement page)
    {
        if (!page.TryGetProperty("blocks", out var list)) return [];
        if (list.ValueKind != JsonValueKind.Array || list.GetArrayLength() > 100 || list.GetRawText().Length > 512_000)
            throw new AcademicValidationException("Danh sách khối không hợp lệ hoặc vượt giới hạn.");
        var result = list.EnumerateArray().Select((b, i) =>
        {
            if (b.ValueKind != JsonValueKind.Object || b.GetRawText().Length > 128_000)
                throw new AcademicValidationException($"Khối {i+1} không hợp lệ hoặc quá lớn.");
            var id = Field(b, "id");
            var type = Field(b, "type");
            var status = b.TryGetProperty("status", out _) ? Field(b, "status") : "ready";
            var p = b.TryGetProperty("payload", out var payload) ? payload.Clone() : b.Clone();
            if (type == "" && Field(p, "text") != "") type = "text";
            var anchors = Anchors(b);
            var error = Field(b, "error");
            if (p.ValueKind != JsonValueKind.Object || anchors.Length > 100 || anchors.Any(a => a.ValueKind != JsonValueKind.Object) ||
                status != "ready" || Field(page, "status") is "error" or "partial" or "pending" or "generating")
                error = "Khối hoặc trang chưa hoàn tất.";
            var text = string.Join("\n", Prose(type, p).Where(s => s.Length > 0));
            if (Artifact(text)) { error = "Mã kỹ thuật trong lời giảng."; text = ""; }
            return new LessonBlock(id.Length == 0 ? $"block-{i+1}" : id, type, status, Field(b, "title"),
                p, anchors, text, error.Length == 0 ? null : error);
        }).ToArray();
        if (result.Any(b => b.Id.Length > 200) || result.DistinctBy(b => b.Id).Count() != result.Length)
            throw new AcademicValidationException("Mã khối quá dài hoặc trùng.");
        return result;
    }

    static IEnumerable<string> Prose(string type, JsonElement p)
    {
        switch (type)
        {
            case "text": case "callout": case "user_note": case "markdown":
                yield return new[] { "body", "content", "markdown", "text" }.Select(k => Field(p,k)).FirstOrDefault(s => s.Length > 0) ?? "";
                break;
            case "section":
                yield return Field(p,"intro");
                foreach (var s in Items(p,"subsections")) yield return Field(s,"body");
                yield return Field(p,"key_takeaway");
                break;
            case "quiz":
                foreach (var q in Items(p,"questions"))
                    foreach (var k in new[] { "question", "stem", "correct_answer", "answer", "explanation" }) yield return Field(q,k);
                break;
            case "flash_cards": case "flashcards":
                foreach (var c in Items(p,"cards")) { yield return Field(c,"front"); yield return Field(c,"back"); }
                break;
        }
    }

    public static string Body(IEnumerable<LessonBlock> blocks) =>
        string.Join("\n", blocks.Select(b => b.EditedText ?? b.Text).Where(x => x.Length > 0));
}
