using System.Text.Json;
using System.Text.RegularExpressions;
using static TPAI.Module.ExamReadiness.Academic.LessonBlock;

namespace TPAI.Module.ExamReadiness.Academic;

public record QualityIssue(string Code, string Severity, string BlockId, string Evidence);
public record BlockReview(string BlockId, string Origin, SourceMatch[] Evidence);
public record QualityReport(string State, QualityIssue[] Issues, BlockReview[] Claims);
public record AcademicResolution(Guid Reviewer, DateTime ReviewedAt, string Note);

public static class LessonQuality
{
    internal static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    public static QualityReport Review(BlueprintLesson row) =>
        Check(row.Body, row.Blocks, row.GradeNineMath, row.Kb,
            BlueprintBook.SkillsForLesson(row).Select(s => s.Name).ToArray(), row.Matches, row.Coverage,
            row.Domain, row.Topic);

    public static void RequireReview(BlueprintLesson row)
    {
        var report = Review(row);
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
                foreach (var (code, claim) in GradeNineMath.Errors(text)) Add(code,claim);
            }
            catch (RegexMatchTimeoutException) { Add("LIMIT","Biểu thức quá phức tạp"); }
        }

        if (coverage?.Any(x => x.State != "COVERED") == true)
            Add("COVERAGE","Đối chiếu các mục thiếu hoặc chưa xác minh","REVIEW");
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
            var evidence = (matches ?? []).Where(m => m.BlockId == id && block.EditedText == null).ToArray();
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
                    var content = p.TryGetProperty("code",out var c) ? Field(c,"content") : "";
                    if (content == "" || format is not ("chartjs" or "svg" or "mermaid")) Add("FIGURE","Thiếu hoặc sai định dạng hình");
                    else if (format == "chartjs" && !ValidChart(content)) Add("CHART","Cấu hình biểu đồ không hợp lệ");
                    else if (format != "chartjs" && Regex.IsMatch(content,@"(?i)<script|on\w+\s*=|javascript:|href\s*=|foreignObject|%%\{|click\s"))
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
        if (Items(root,"blocks").Any(b => Field(b,"editedText") != "") ||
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

    // Mirrors LessonFigure. Only data, never configuration, callbacks or provider code.
    static bool ValidChart(string content)
    {
        static bool Only(JsonElement obj, params string[] keys) =>
            obj.ValueKind == JsonValueKind.Object && obj.EnumerateObject().All(p => keys.Contains(p.Name));
        static bool Number(JsonElement v) => v.ValueKind == JsonValueKind.Number &&
            v.TryGetDouble(out var n) && double.IsFinite(n) && Math.Abs(n) <= 1e9;
        static bool Label(JsonElement v) => v.ValueKind == JsonValueKind.String &&
            v.GetString() is { Length: > 0 and <= 40 } text &&
            !Regex.IsMatch(text, @"[<>{}\[\]();:\x00-\x1f]|(?i:on\w+\s*=|javascript|__proto__)");
        static bool Point(JsonElement v) => Only(v,"x","y") &&
            v.TryGetProperty("x", out var x) && Number(x) && v.TryGetProperty("y", out var y) && Number(y);

        if (content.Length > 128000) return false;
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            if (!Only(root,"type","data") || !root.TryGetProperty("type",out var kind) ||
                kind.ValueKind != JsonValueKind.String || kind.GetString() is not ("line" or "bar" or "scatter") ||
                !root.TryGetProperty("data",out var data) || !Only(data,"labels","datasets")) return false;
            var category = data.TryGetProperty("labels",out var labels);
            if (category ? kind.GetString() == "scatter" || labels.ValueKind != JsonValueKind.Array ||
                labels.GetArrayLength() is < 1 or > 100 || !labels.EnumerateArray().All(l => Number(l) || Label(l))
                : kind.GetString() == "bar") return false;
            if (!data.TryGetProperty("datasets",out var sets) || sets.ValueKind != JsonValueKind.Array ||
                sets.GetArrayLength() is < 1 or > 8) return false;
            foreach (var set in sets.EnumerateArray())
            {
                if (!Only(set,"label","data") || set.TryGetProperty("label",out var label) && !Label(label) ||
                    !set.TryGetProperty("data",out var points) || points.ValueKind != JsonValueKind.Array ||
                    points.GetArrayLength() is < 1 or > 100) return false;
                if (category ? points.GetArrayLength() != labels.GetArrayLength() || !points.EnumerateArray().All(Number)
                    : !points.EnumerateArray().All(Point)) return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return false; }
    }
}
