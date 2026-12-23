using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

public enum DeepTutorFieldState
{
    Missing,
    Null,
    Empty,
    Populated,
    Malformed,
    Unsupported
}

public sealed record DeepTutorObjective(string? Id, string Text);
public sealed record DeepTutorObjectives(DeepTutorFieldState State, DeepTutorObjective[] Values);
public sealed record DeepTutorContractIssue(string Code, string Message);
public sealed record DeepTutorPageProvenance(
    string ContractVersion,
    string SpineResponseSha256,
    string PageResponseSha256,
    string ContentSpineResponseSha256 = "",
    string ContentPageResponseSha256 = "");
public sealed record DeepTutorSkill(string Name, string[] Objectives);
public sealed record DeepTutorTaxonomy(bool Explicit, bool Resolved, string Domain, string Topic, DeepTutorSkill[] Skills);

public sealed record DeepTutorChapterContract(
    JsonElement Payload,
    string Id,
    string Title,
    string ContentType,
    string[] PageIds,
    DeepTutorObjectives LearningObjectives);

public sealed record DeepTutorSpineContract(
    JsonElement Payload,
    string ContractVersion,
    string ResponseSha256,
    string BookId,
    DeepTutorFieldState ChaptersState,
    DeepTutorChapterContract[] Chapters);

public sealed record DeepTutorBookContract(
    JsonElement Payload,
    string ContractVersion,
    string ResponseSha256,
    string Id,
    string Status);

public sealed record DeepTutorPageContract(
    JsonElement Payload,
    string ContractVersion,
    string ResponseSha256,
    string Id,
    string BookId,
    string ChapterId,
    string Title,
    string Status,
    DeepTutorObjectives LearningObjectives,
    DeepTutorTaxonomy Taxonomy,
    JsonElement[] SourceAnchors,
    bool HasValidSourceAnchor,
    DeepTutorContractIssue[] Issues);

public sealed class DeepTutorContractException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class DeepTutorPageFailureException(string message, bool retryable) : AcademicValidationException(message)
{
    public bool Retryable { get; } = retryable;
}

/// <summary>Chuẩn hóa wrapper DeepTutor Book API v1.7.7 mà không tự suy diễn metadata học thuật.</summary>
public static class DeepTutorContractNormalizer
{
    public const string ContractVersion = "1.7.7";

    public static DeepTutorBookContract NormalizeBook(JsonElement response)
    {
        var payload = Unwrap(response, "book", "id");
        return new(payload, ContractVersion, Hash(response), Text(payload, "id"), Text(payload, "status"));
    }

    public static DeepTutorSpineContract NormalizeSpine(JsonElement response, string expectedBookId)
    {
        var payload = Unwrap(response, "spine", "chapters");
        var bookId = Text(payload, "book_id");
        if (bookId.Length > 0 && bookId != expectedBookId)
            throw new DeepTutorContractException("SPINE_BOOK_ID_MISMATCH", "Cấu trúc DeepTutor không khớp sách được yêu cầu.");

        var state = ReadArrayState(payload, "chapters", out var items);
        var chapters = new List<DeepTutorChapterContract>();
        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                state = DeepTutorFieldState.Malformed;
                continue;
            }

            chapters.Add(NormalizeChapter(item));
        }

        if (state == DeepTutorFieldState.Populated && chapters.Count == 0)
            state = DeepTutorFieldState.Malformed;
        return new(payload, ContractVersion, Hash(response), bookId, state, chapters.ToArray());
    }

    public static DeepTutorChapterContract NormalizeChapter(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            throw new DeepTutorContractException("CHAPTER_SHAPE_UNSUPPORTED", "Chương DeepTutor không đúng định dạng được hỗ trợ.");
        var pageIds = ReadStrings(payload, "page_ids", out _);
        return new(payload.Clone(), Text(payload, "id"), Text(payload, "title"), Text(payload, "content_type"), pageIds,
            ReadObjectives(payload, "learning_objectives"));
    }

    public static DeepTutorPageContract NormalizePage(
        JsonElement response,
        DeepTutorChapterContract chapter,
        string expectedPageId,
        string expectedBookId,
        string expectedKnowledgeBase)
    {
        var payload = Unwrap(response, "page", "id");
        var id = Text(payload, "id");
        var bookId = Text(payload, "book_id");
        var chapterId = Text(payload, "chapter_id");
        if (id != expectedPageId || bookId != expectedBookId || chapterId != chapter.Id)
            throw new DeepTutorContractException("PAGE_IDENTITY_INVALID", "Trang không khớp sách hoặc chương DeepTutor.");

        var objectives = ReadObjectives(payload, "learning_objectives");
        var issues = new List<DeepTutorContractIssue>();
        AddObjectiveIssues(issues, "PAGE", objectives);
        AddObjectiveIssues(issues, "CHAPTER", chapter.LearningObjectives);
        if (objectives.State == DeepTutorFieldState.Populated && chapter.LearningObjectives.State == DeepTutorFieldState.Populated &&
            !ObjectivesAlign(objectives.Values, chapter.LearningObjectives.Values))
            issues.Add(new("OBJECTIVE_ALIGNMENT_UNRESOLVED", "Mục tiêu trang chưa được nối với mục tiêu chương bằng nội dung trùng khớp hoặc mã mục tiêu ổn định. Cần Quản lý học thuật đối chiếu nguồn."));

        var title = Text(payload, "title");
        if (!NonEmpty(title, 250) || !NonEmpty(chapter.Title, 150))
            issues.Add(new("TITLE_INVALID", "Tên trang hoặc chương bị thiếu hay vượt giới hạn. Cần kiểm tra đề cương DeepTutor."));

        var taxonomy = ReadTaxonomy(payload);
        if (!taxonomy.Resolved)
            issues.Add(new("TAXONOMY_UNRESOLVED", "DeepTutor chưa cung cấp Domain, Topic và Skill tường minh, hợp lệ. Cần Quản lý học thuật đối chiếu danh mục chuẩn."));

        var (anchors, hasValidAnchor, anchorState) = ReadAnchors(payload, chapter.Payload, expectedKnowledgeBase);
        if (anchorState == DeepTutorFieldState.Missing || anchors.Length == 0)
            issues.Add(new("SOURCE_ANCHOR_MISSING", "Trang chưa có trích đoạn nguồn gắn với Knowledge Base đã chọn. Cần kiểm tra tài liệu gốc."));
        else if (!hasValidAnchor || anchorState == DeepTutorFieldState.Malformed)
            issues.Add(new("SOURCE_ANCHOR_INVALID", "Anchor nguồn thiếu Knowledge Base hợp lệ hoặc trích đoạn. Cần kiểm tra nguồn trước khi duyệt."));

        return new(payload, ContractVersion, Hash(response), id, bookId, chapterId, title,
            Text(payload, "status"), objectives, taxonomy, anchors, hasValidAnchor, issues.ToArray());
    }

    public static JsonElement UnwrapPage(JsonElement response) => Unwrap(response, "page", "id");
    public static JsonElement UnwrapBook(JsonElement response) => Unwrap(response, "book", "id");

    private static JsonElement Unwrap(JsonElement response, string wrapper, string directMarker)
    {
        if (response.ValueKind != JsonValueKind.Object)
            throw new DeepTutorContractException("RESPONSE_SHAPE_UNSUPPORTED", "DeepTutor trả về định dạng phản hồi không được hỗ trợ.");

        if (response.TryGetProperty(wrapper, out var nested))
        {
            if (nested.ValueKind == JsonValueKind.Object) return nested;
            throw new DeepTutorContractException("RESPONSE_SHAPE_UNSUPPORTED", "DeepTutor trả về wrapper rỗng hoặc sai kiểu dữ liệu.");
        }
        if (response.TryGetProperty(directMarker, out _)) return response;
        if (response.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
            return Unwrap(data, wrapper, directMarker);

        throw new DeepTutorContractException("RESPONSE_SHAPE_UNSUPPORTED", "DeepTutor trả về cấu trúc chưa được hỗ trợ. Không thể xác minh sách, chương hoặc trang.");
    }

    private static DeepTutorObjectives ReadObjectives(JsonElement payload, string key)
    {
        var state = ReadArrayState(payload, key, out var values);
        if (state is DeepTutorFieldState.Missing or DeepTutorFieldState.Null or DeepTutorFieldState.Empty)
            return new(state, []);
        if (state != DeepTutorFieldState.Populated) return new(state, []);

        var result = new List<DeepTutorObjective>();
        foreach (var value in values)
        {
            if (value.ValueKind == JsonValueKind.String)
            {
                var text = value.GetString()?.Trim() ?? "";
                if (text.Length == 0) return new(DeepTutorFieldState.Malformed, result.ToArray());
                result.Add(new(null, text));
                continue;
            }
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("text", out var textValue) &&
                textValue.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(textValue.GetString()))
            {
                var id = value.TryGetProperty("id", out var idValue) && idValue.ValueKind == JsonValueKind.String
                    ? idValue.GetString()?.Trim() : null;
                result.Add(new(string.IsNullOrWhiteSpace(id) ? null : id, textValue.GetString()!.Trim()));
                continue;
            }
            return new(DeepTutorFieldState.Malformed, result.ToArray());
        }
        return result.Count == 0 ? new(DeepTutorFieldState.Empty, []) : new(DeepTutorFieldState.Populated, result.ToArray());
    }

    private static DeepTutorTaxonomy ReadTaxonomy(JsonElement page)
    {
        var explicitFields = HasAny(page, "taxonomy", "domain", "knowledge_domain", "topic", "knowledge_topic", "skills");
        var hasNestedTaxonomy = page.TryGetProperty("taxonomy", out var nested) && nested.ValueKind == JsonValueKind.Object;
        var taxonomy = hasNestedTaxonomy ? nested : page;
        var domain = FirstText(taxonomy, "domain", "knowledge_domain");
        var topic = FirstText(taxonomy, "topic", "knowledge_topic");
        var skillsElement = taxonomy.TryGetProperty("skills", out var nestedSkills) ? nestedSkills : default;
        if (skillsElement.ValueKind == JsonValueKind.Undefined && hasNestedTaxonomy)
            skillsElement = page.TryGetProperty("skills", out var directSkills) ? directSkills : default;

        var skills = new List<DeepTutorSkill>();
        var skillState = skillsElement.ValueKind == JsonValueKind.Array ? DeepTutorFieldState.Populated :
            skillsElement.ValueKind == JsonValueKind.Undefined ? DeepTutorFieldState.Missing :
            skillsElement.ValueKind == JsonValueKind.Null ? DeepTutorFieldState.Null : DeepTutorFieldState.Malformed;
        if (skillsElement.ValueKind == JsonValueKind.Array)
        {
            if (skillsElement.GetArrayLength() == 0) skillState = DeepTutorFieldState.Empty;
            foreach (var skill in skillsElement.EnumerateArray())
            {
                if (skill.ValueKind != JsonValueKind.Object)
                {
                    skillState = DeepTutorFieldState.Malformed;
                    continue;
                }
                var skillName = Text(skill, "name");
                var objectives = ReadObjectives(skill, "objectives");
                if (objectives.State == DeepTutorFieldState.Missing && skill.TryGetProperty("objective", out var objective) &&
                    objective.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(objective.GetString()))
                    objectives = new(DeepTutorFieldState.Populated, [new(null, objective.GetString()!.Trim())]);
                if (!NonEmpty(skillName, 200) || objectives.State != DeepTutorFieldState.Populated)
                    skillState = DeepTutorFieldState.Malformed;
                skills.Add(new(skillName, objectives.Values.Select(x => x.Text).ToArray()));
            }
        }

        var resolved = explicitFields && NonEmpty(domain, 150) && NonEmpty(topic, 150) &&
            skillState == DeepTutorFieldState.Populated && skills.Count > 0;
        return new(explicitFields, resolved, domain, topic, skills.ToArray());
    }

    private static (JsonElement[] Anchors, bool HasValid, DeepTutorFieldState State) ReadAnchors(
        JsonElement page, JsonElement chapter, string expectedKnowledgeBase)
    {
        var anchors = new List<JsonElement>();
        var malformed = false;
        CollectAnchors(chapter, anchors, ref malformed);
        CollectAnchors(page, anchors, ref malformed);
        if (page.TryGetProperty("blocks", out var blocks))
        {
            if (blocks.ValueKind == JsonValueKind.Array)
            {
                foreach (var block in blocks.EnumerateArray())
                    if (block.ValueKind == JsonValueKind.Object) CollectAnchors(block, anchors, ref malformed);
                    else malformed = true;
            }
            else malformed = true;
        }

        var valid = false;
        foreach (var anchor in anchors)
        {
            if (Text(anchor, "kind") == "kb" && Text(anchor, "kb_name") == expectedKnowledgeBase &&
                NonEmpty(Text(anchor, "snippet"), 4000))
                valid = true;
            else
                malformed = true;
        }
        var state = malformed ? DeepTutorFieldState.Malformed : anchors.Count == 0 ? DeepTutorFieldState.Missing :
            valid ? DeepTutorFieldState.Populated : DeepTutorFieldState.Malformed;
        return (anchors.ToArray(), valid, state);
    }

    private static void CollectAnchors(JsonElement owner, List<JsonElement> anchors, ref bool malformed)
    {
        if (!owner.TryGetProperty("source_anchors", out var value)) return;
        if (value.ValueKind != JsonValueKind.Array)
        {
            malformed = true;
            return;
        }
        foreach (var anchor in value.EnumerateArray())
        {
            if (anchor.ValueKind == JsonValueKind.Object) anchors.Add(anchor.Clone());
            else malformed = true;
        }
    }

    private static bool ObjectivesAlign(DeepTutorObjective[] page, DeepTutorObjective[] chapter) =>
        page.Any(p => chapter.Any(c =>
            !string.IsNullOrWhiteSpace(p.Id) && string.Equals(p.Id, c.Id, StringComparison.Ordinal) ||
            string.Equals(p.Text, c.Text, StringComparison.Ordinal)));

    private static void AddObjectiveIssues(List<DeepTutorContractIssue> issues, string owner, DeepTutorObjectives value)
    {
        if (value.State is DeepTutorFieldState.Missing or DeepTutorFieldState.Null or DeepTutorFieldState.Empty)
            issues.Add(new($"{owner}_OBJECTIVES_MISSING", $"DeepTutor trả learning_objectives ở trạng thái {value.State.ToString().ToLowerInvariant()}. Không tự điền mục tiêu. Cần đối chiếu nguồn gốc."));
        else if (value.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            issues.Add(new($"{owner}_OBJECTIVES_MALFORMED", "learning_objectives không đúng cấu trúc được hỗ trợ. Cần kiểm tra dữ liệu DeepTutor."));
    }

    private static DeepTutorFieldState ReadArrayState(JsonElement owner, string key, out JsonElement[] values)
    {
        values = [];
        if (!owner.TryGetProperty(key, out var value)) return DeepTutorFieldState.Missing;
        if (value.ValueKind == JsonValueKind.Null) return DeepTutorFieldState.Null;
        if (value.ValueKind != JsonValueKind.Array) return DeepTutorFieldState.Malformed;
        values = value.EnumerateArray().ToArray();
        return values.Length == 0 ? DeepTutorFieldState.Empty : DeepTutorFieldState.Populated;
    }

    private static string[] ReadStrings(JsonElement owner, string key, out DeepTutorFieldState state)
    {
        state = ReadArrayState(owner, key, out var values);
        if (state is DeepTutorFieldState.Missing or DeepTutorFieldState.Null or DeepTutorFieldState.Empty) return [];
        if (state != DeepTutorFieldState.Populated || values.Any(value => value.ValueKind != JsonValueKind.String))
        {
            state = DeepTutorFieldState.Malformed;
            return [];
        }
        return values.Select(value => value.GetString()!).ToArray();
    }

    private static string FirstText(JsonElement payload, string first, string second)
    {
        var value = Text(payload, first);
        return value.Length > 0 ? value : Text(payload, second);
    }

    private static bool HasAny(JsonElement payload, params string[] names) =>
        names.Any(name => payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out _));

    private static string Text(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim() ?? "" : "";

    private static bool NonEmpty(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maximum;

    private static string Hash(JsonElement response) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(response.GetRawText()))).ToLowerInvariant();
}
