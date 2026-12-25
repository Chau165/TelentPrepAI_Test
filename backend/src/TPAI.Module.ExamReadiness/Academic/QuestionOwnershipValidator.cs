using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record QuestionOwnershipIssue(string Code, string Severity, string Pointer, string Message);

public sealed record QuestionOwnershipAuditResult(
    bool IsValid,
    int TotalQuestions,
    int UniqueQuestionIds,
    IReadOnlyList<QuestionOwnershipIssue> Issues);

/// <summary>
/// Validates canonical question ownership, instance identity, duplicate prompts,
/// ID/content collisions, and justified cross-chapter reuse inside nested quiz blocks.
/// Intentional spaced practice / cumulative review is permitted when explicitly tagged
/// with a distinct instance ID, valid reuse_type, and non-empty reuse_reason.
/// </summary>
public static class QuestionOwnershipValidator
{
    public static readonly HashSet<string> ValidReuseTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "PRIMARY", "REVISION", "PREREQUISITE_RECALL", "CUMULATIVE_ASSESSMENT"
    };

    public static readonly HashSet<string> AllowedCrossChapterReuseTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "REVISION", "PREREQUISITE_RECALL", "CUMULATIVE_ASSESSMENT"
    };

    public static QuestionOwnershipAuditResult ValidateLessons(
        IEnumerable<BlueprintLesson> lessons,
        IReadOnlyCollection<string>? requiredSourceItemIds = null)
    {
        var issues = new List<QuestionOwnershipIssue>();
        var seenInstanceIds = new Dictionary<string, string>(StringComparer.Ordinal);
        var qidHashes = new Dictionary<string, (string Hash, string Pointer)>(StringComparer.Ordinal);
        var promptToQid = new Dictionary<string, (string Qid, string Pointer)>(StringComparer.Ordinal);
        var itemOwners = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var seenSourceItems = new HashSet<string>(StringComparer.Ordinal);
        var totalQuestions = 0;

        foreach (var lesson in lessons)
        {
            foreach (var block in lesson.Blocks)
            {
                if (block.Payload.ValueKind != JsonValueKind.Object ||
                    !block.Payload.TryGetProperty("questions", out var questions) ||
                    questions.ValueKind != JsonValueKind.Array)
                    continue;

                var idx = 0;
                foreach (var q in questions.EnumerateArray())
                {
                    var pointer = $"{lesson.Page}/{block.Id}/q{idx}";
                    idx++;
                    if (q.ValueKind != JsonValueKind.Object) continue;
                    totalQuestions++;

                    var qid = Field(q, "question_id", "questionId");
                    var instanceId = Field(q, "question_instance_id", "questionInstanceId");
                    var srcItemId = Field(q, "source_item_id", "sourceItemId");
                    if (srcItemId.Length == 0 && q.TryGetProperty("source_item_ids", out var sids) &&
                        sids.ValueKind == JsonValueKind.Array && sids.GetArrayLength() > 0 &&
                        sids[0].ValueKind == JsonValueKind.String)
                        srcItemId = sids[0].GetString()?.Trim() ?? "";

                    var ownerChapter = Field(q, "primary_owner_chapter_id", "primaryOwnerChapterId");
                    var placementChapter = Field(q, "placement_chapter_id", "placementChapterId");
                    if (placementChapter.Length == 0) placementChapter = lesson.Chapter;

                    var reuseType = Field(q, "reuse_type", "reuseType").ToUpperInvariant();
                    var reuseReason = Field(q, "reuse_reason", "reuseReason");
                    var stem = Field(q, "question", "stem");
                    var answer = Field(q, "correct_answer", "correctAnswer");
                    var contentHash = Field(q, "content_hash", "contentHash");
                    var promptNorm = NormalizePrompt(stem);
                    if (contentHash.Length == 0)
                        contentHash = ComputeSha256($"{promptNorm}|{NormalizePrompt(answer)}");

                    if (instanceId.Length > 0)
                    {
                        if (!seenInstanceIds.TryAdd(instanceId, pointer))
                            issues.Add(new("DUPLICATE_QUESTION_INSTANCE_ID", "BLOCKER", pointer,
                                $"question_instance_id '{instanceId}' duplicates '{seenInstanceIds[instanceId]}'."));
                    }

                    if (qid.Length > 0)
                    {
                        if (qidHashes.TryGetValue(qid, out var existing))
                        {
                            if (!string.Equals(existing.Hash, contentHash, StringComparison.OrdinalIgnoreCase))
                                issues.Add(new("QUESTION_ID_CONTENT_DIVERGENCE", "BLOCKER", pointer,
                                    $"question_id '{qid}' has divergent content between '{existing.Pointer}' and '{pointer}'."));
                        }
                        else qidHashes[qid] = (contentHash, pointer);
                    }

                    if (promptNorm.Length > 0)
                    {
                        if (promptToQid.TryGetValue(promptNorm, out var existingPrompt))
                        {
                            if (!string.Equals(existingPrompt.Qid, qid, StringComparison.Ordinal))
                                issues.Add(new("DUPLICATE_PROMPT_DIFFERENT_ID", "BLOCKER", pointer,
                                    $"Prompt matches '{existingPrompt.Pointer}' but uses different question_id ('{existingPrompt.Qid}' vs '{qid}')."));
                        }
                        else promptToQid[promptNorm] = (qid, pointer);
                    }

                    if (srcItemId.Length > 0)
                    {
                        seenSourceItems.Add(srcItemId);
                        if (ownerChapter.Length > 0)
                        {
                            if (!itemOwners.TryGetValue(srcItemId, out var owners))
                                itemOwners[srcItemId] = owners = new(StringComparer.Ordinal);
                            owners.Add(ownerChapter);
                        }
                        else if (requiredSourceItemIds?.Contains(srcItemId) == true)
                        {
                            issues.Add(new("MISSING_PRIMARY_OWNER", "BLOCKER", pointer,
                                $"Source item '{srcItemId}' is missing primary_owner_chapter_id."));
                        }

                        if (ownerChapter.Length > 0 && placementChapter.Length > 0 &&
                            !string.Equals(ownerChapter, placementChapter, StringComparison.Ordinal))
                        {
                            if (!AllowedCrossChapterReuseTypes.Contains(reuseType) || string.IsNullOrWhiteSpace(reuseReason))
                                issues.Add(new("UNJUSTIFIED_CROSS_CHAPTER_REUSE", "BLOCKER", pointer,
                                    $"Source item '{srcItemId}' owned by '{ownerChapter}' is placed in '{placementChapter}' without valid reuse_type and reuse_reason."));
                        }
                    }

                    if (q.TryGetProperty("provenance", out var prov) && prov.ValueKind == JsonValueKind.Object)
                    {
                        var origin = Field(prov, "origin").ToUpperInvariant();
                        if (origin == "AI_ADDED" && srcItemId.Length > 0)
                            issues.Add(new("CONFLICTING_PROVENANCE", "BLOCKER", pointer,
                                $"Question '{qid}' is tagged AI_ADDED while claiming source_item_id '{srcItemId}'."));
                    }
                }
            }
        }

        foreach (var (itemId, owners) in itemOwners)
        {
            if (owners.Count > 1)
                issues.Add(new("MULTIPLE_PRIMARY_OWNERS", "BLOCKER", itemId,
                    $"Source item '{itemId}' declares conflicting owners: {string.Join(", ", owners.OrderBy(x => x))}."));
        }

        if (seenInstanceIds.Count == 0 && totalQuestions > qidHashes.Count && qidHashes.Count > 0)
            issues.Add(new("LEGACY_DUPLICATE_QUESTION_ID", "BLOCKER", "cohort",
                $"{totalQuestions} question placements share only {qidHashes.Count} unique question_id values without question_instance_id metadata."));

        if (requiredSourceItemIds is not null)
        {
            foreach (var required in requiredSourceItemIds.Where(id => !seenSourceItems.Contains(id)))
                issues.Add(new("ORPHAN_SOURCE_EXERCISE", "BLOCKER", required,
                    $"Required source item '{required}' is not mapped to any quiz placement."));
        }

        return new QuestionOwnershipAuditResult(issues.Count == 0, totalQuestions, qidHashes.Count, issues);
    }

    private static string Field(JsonElement el, params string[] names)
    {
        foreach (var name in names)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
            {
                var val = prop.GetString()?.Trim();
                if (!string.IsNullOrEmpty(val)) return val;
            }
        }
        return "";
    }

    private static string NormalizePrompt(string value) =>
        Regex.Replace((value ?? "").Normalize(NormalizationForm.FormKC).ToLowerInvariant(), @"\s+", " ").Trim();

    private static string ComputeSha256(string input) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
}
