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
public sealed record DeepTutorObjectiveSuggestion(string Text, string EvidenceSnippet, string Status = "UNAPPROVED_SUGGESTION");
public sealed record DeepTutorContractIssue(string Code, string Message);
public sealed record DeepTutorPageProvenance(
    string ContractVersion,
    string SpineResponseSha256,
    string PageResponseSha256,
    string ContentSpineResponseSha256 = "",
    string ContentPageResponseSha256 = "")
{
    public string ProviderName { get; init; } = "DeepTutor";
    public string ProviderVersion { get; init; } = "";
    public string SourceId { get; init; } = "";
    public string BookId { get; init; } = "";
    public string PageId { get; init; } = "";
    public string ChapterId { get; init; } = "";
    public string Revision { get; init; } = "";
    public DeepTutorFieldState ChapterObjectivesState { get; init; }
    public DeepTutorFieldState PageObjectivesState { get; init; }
    public DeepTutorFieldState ChapterAnchorsState { get; init; }
    public DeepTutorFieldState PageAnchorsState { get; init; }
    public DeepTutorFieldState BlockAnchorsState { get; init; }
    public string[] ValidationDiagnostics { get; init; } = [];
}
public sealed record DeepTutorAnchorSet(DeepTutorFieldState State, JsonElement[] Values, int ValidCount, int InvalidCount)
{
    public bool HasValid => ValidCount > 0;
}
public sealed record DeepTutorBlockAnchorState(string BlockId, DeepTutorAnchorSet Anchors);
public sealed record DeepTutorSkill(string Name, string[] Objectives);
public sealed record DeepTutorTaxonomy(bool Explicit, bool Resolved, string Domain, string Topic, DeepTutorSkill[] Skills);

public sealed record DeepTutorChapterContract(
    JsonElement Payload,
    string Id,
    string Title,
    string ContentType,
    string[] PageIds,
    DeepTutorObjectives LearningObjectives)
{
    public DeepTutorAnchorSet SourceAnchors { get; init; } = new(DeepTutorFieldState.Missing, [], 0, 0);
    public DeepTutorContractIssue[] ValidationIssues { get; init; } = [];
}

public sealed record DeepTutorChapterDiagnostic(string ChapterId, DeepTutorFieldState ObjectivesState,
    DeepTutorFieldState AnchorsState, int PageCount);

public sealed record DeepTutorSpineContract(
    JsonElement Payload,
    string ContractVersion,
    string ResponseSha256,
    string BookId,
    DeepTutorFieldState ChaptersState,
    DeepTutorChapterContract[] Chapters)
{
    public DeepTutorChapterDiagnostic[] Diagnostics { get; init; } = [];
    public DeepTutorContractIssue[] ValidationIssues { get; init; } = [];
}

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
    DeepTutorContractIssue[] Issues)
{
    public DeepTutorAnchorSet ChapterSourceAnchors { get; init; } = new(DeepTutorFieldState.Missing, [], 0, 0);
    public DeepTutorAnchorSet PageSourceAnchors { get; init; } = new(DeepTutorFieldState.Missing, [], 0, 0);
    public DeepTutorFieldState BlockSourceAnchorsState { get; init; } = DeepTutorFieldState.Missing;
    public DeepTutorBlockAnchorState[] BlockSourceAnchors { get; init; } = [];
    public DeepTutorObjectives[] BlockObjectives { get; init; } = [];
    public DeepTutorObjectiveSuggestion[] ObjectiveSuggestions { get; init; } = [];
}

public sealed class DeepTutorContractException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public string? Diagnostic { get; init; }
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
        var diagnostics = new List<DeepTutorChapterDiagnostic>();
        var issues = new List<DeepTutorContractIssue>();
        var chapterIds = new HashSet<string>(StringComparer.Ordinal);
        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                state = DeepTutorFieldState.Malformed;
                issues.Add(new("CHAPTER_SHAPE_UNSUPPORTED", "Có phần tử chương DeepTutor không đúng định dạng."));
                continue;
            }

            var chapter = NormalizeChapter(item);
            chapters.Add(chapter);
            diagnostics.Add(new(chapter.Id, chapter.LearningObjectives.State, chapter.SourceAnchors.State, chapter.PageIds.Length));
            if (chapter.Id.Length == 0 || !chapterIds.Add(chapter.Id))
            {
                state = DeepTutorFieldState.Malformed;
                issues.Add(new("CHAPTER_ID_INVALID", "Chương DeepTutor thiếu mã hoặc bị trùng mã."));
            }
            if (chapter.ContentType != "overview" && !NonEmpty(chapter.Title, 150))
                issues.Add(new("CHAPTER_TITLE_INVALID", $"Chương {chapter.Id} thiếu tên hợp lệ."));
            if (chapter.PageIds.Any(pageId => pageId.Length == 0 || !pageIds.Add(pageId)))
            {
                state = DeepTutorFieldState.Malformed;
                issues.Add(new("SPINE_PAGE_ID_INVALID", $"Chương {chapter.Id} có page_ids rỗng hoặc bị trùng."));
            }
            issues.AddRange(chapter.ValidationIssues);
        }

        if (state == DeepTutorFieldState.Populated && chapters.Count == 0)
            state = DeepTutorFieldState.Malformed;
        return new(payload, ContractVersion, Hash(response), bookId, state, chapters.ToArray())
        {
            Diagnostics = diagnostics.ToArray(),
            ValidationIssues = issues.Distinct().ToArray()
        };
    }

    /// <summary>
    /// Validates a proposed spine returned after confirm-proposal (before confirm-spine).
    /// DeepTutor V3 only creates page shells and populates chapter page_ids during confirm-spine,
    /// so empty page_ids are expected at this stage; if page_ids are already present, duplicates
    /// and empty entries are still rejected.
    /// </summary>
    public static void ValidateProposedSpine(DeepTutorSpineContract spine) =>
        ValidateSpineCore(spine, requirePageIds: false);

    /// <summary>
    /// Validates spine structure after confirmation (or when page shells are required). Missing learning
    /// objectives are preserved as reviewable diagnostics (blocked draft) instead of being fabricated
    /// or silently discarded.
    /// </summary>
    public static void ValidateSpineForConfirmation(DeepTutorSpineContract spine) =>
        ValidateSpineCore(spine, requirePageIds: true);

    /// <summary>
    /// Validates chapter prerequisite references, self-references, and cycles before confirming the spine
    /// (when target page IDs do not exist yet).
    /// </summary>
    public static void ValidateChapterPrerequisites(DeepTutorSpineContract spine) =>
        _ = ResolveChapterPrerequisitesCore(spine, chapterPages: null);

    /// <summary>
    /// Deterministically resolves chapter prerequisite references into target page IDs, rejecting
    /// missing, ambiguous, overview-targeting, self-referencing, cyclic, or page-less targets.
    /// Precedence: exact canonical chapter ID -> exact trimmed title -> explicit covers alias ->
    /// exact normalized title (diacritic/case/separator folding). No fuzzy or first-match fallback.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> ResolveChapterPrerequisites(
        DeepTutorSpineContract spine,
        IReadOnlyCollection<(string ChapterId, string PageId)> chapterPages) =>
        ResolveChapterPrerequisitesCore(spine, chapterPages);

    private static IReadOnlyDictionary<string, string[]> ResolveChapterPrerequisitesCore(
        DeepTutorSpineContract spine,
        IReadOnlyCollection<(string ChapterId, string PageId)>? chapterPages)
    {
        var substantive = spine.Chapters.Where(c => c.ContentType != "overview").ToArray();
        var overviewIds = spine.Chapters.Where(c => c.ContentType == "overview")
            .Select(c => c.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);
        var validSummary = string.Join(", ", substantive.Select(c => $"{c.Id} ({c.Title})"));
        var coversByChapter = substantive.ToDictionary(
            c => c.Id,
            c => ReadStrings(c.Payload, "covers", out _)
                .Select(v => v.Trim())
                .Where(v => v.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            StringComparer.Ordinal);
        var pagesByChapter = chapterPages?
            .GroupBy(p => p.ChapterId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(p => p.PageId).ToArray(), StringComparer.Ordinal);

        var nodeIds = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var labelByNode = new Dictionary<Guid, string>();
        for (var i = 0; i < substantive.Length; i++)
        {
            var nodeId = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"spine-chapter:{i}:{substantive[i].Id}")).AsSpan(0, 16));
            nodeIds[substantive[i].Id] = nodeId;
            labelByNode[nodeId] = string.IsNullOrWhiteSpace(substantive[i].Title)
                ? substantive[i].Id
                : $"{substantive[i].Title} ({substantive[i].Id})";
        }

        var edges = new List<(Guid SkillId, Guid PrerequisiteSkillId)>();
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var chapter in substantive)
        {
            var prereqIds = ReadStrings(chapter.Payload, "prerequisite_ids", out _);
            var rawRefs = prereqIds.Length > 0
                ? prereqIds
                : ReadStrings(chapter.Payload, "prerequisites", out _);

            var resolvedTargets = new List<string>();
            var seenTargetChapters = new HashSet<string>(StringComparer.Ordinal);

            foreach (var rawRef in rawRefs)
            {
                var reference = rawRef?.Trim() ?? "";
                if (reference.Length == 0)
                    throw new DeepTutorContractException("CHAPTER_PREREQUISITE_INVALID",
                        $"Chương \"{chapter.Title}\" có tham chiếu tiên quyết rỗng.")
                    {
                        Diagnostic = $"chapterId={chapter.Id}; reason=empty_reference"
                    };

                var (target, matchKind) = MatchPrerequisiteChapter(reference, chapter, substantive, overviewIds, coversByChapter, validSummary);
                if (target.Id == chapter.Id)
                    throw new DeepTutorContractException("CHAPTER_PREREQUISITE_SELF",
                        $"Chương \"{chapter.Title}\" không thể tự tham chiếu chính mình làm chương tiên quyết ({reference}).")
                    {
                        Diagnostic = $"chapterId={chapter.Id}; ref={reference}; matchKind={matchKind}; reason=self_reference"
                    };

                if (!seenTargetChapters.Add(target.Id)) continue;

                var cycle = SkillGraph.FindCyclePath(nodeIds[chapter.Id], nodeIds[target.Id], edges);
                if (cycle.Length > 0)
                {
                    var pathText = SkillGraph.DescribePath(cycle, id => labelByNode[id]);
                    throw new DeepTutorContractException("CHAPTER_PREREQUISITE_CYCLE",
                        $"Phát hiện vòng phụ thuộc giữa các chương tiên quyết: {pathText}.")
                    {
                        Diagnostic = $"chapterId={chapter.Id}; targetChapterId={target.Id}; ref={reference}; matchKind={matchKind}; cycle={pathText}"
                    };
                }
                edges.Add((nodeIds[chapter.Id], nodeIds[target.Id]));

                if (pagesByChapter is not null)
                {
                    if (!pagesByChapter.TryGetValue(target.Id, out var targetPages) || targetPages.Length == 0 || string.IsNullOrWhiteSpace(targetPages[^1]))
                        throw new DeepTutorContractException("CHAPTER_PREREQUISITE_PAGE_MISSING",
                            $"Chương tiên quyết \"{target.Title}\" chưa có trang bài học hợp lệ.")
                        {
                            Diagnostic = $"chapterId={chapter.Id}; targetChapterId={target.Id}; ref={reference}; matchKind={matchKind}; reason=missing_target_page"
                        };
                    resolvedTargets.Add(targetPages[^1]);
                }
                else
                {
                    resolvedTargets.Add(target.Id);
                }
            }

            result[chapter.Id] = resolvedTargets.Distinct(StringComparer.Ordinal).ToArray();
        }

        return result;
    }

    private static (DeepTutorChapterContract Chapter, string MatchKind) MatchPrerequisiteChapter(
        string reference,
        DeepTutorChapterContract owner,
        DeepTutorChapterContract[] substantive,
        HashSet<string> overviewIds,
        Dictionary<string, string[]> coversByChapter,
        string validSummary)
    {
        if (overviewIds.Contains(reference))
            throw new DeepTutorContractException("CHAPTER_PREREQUISITE_INVALID",
                $"Chương tiên quyết của \"{owner.Title}\" không thể trỏ đến trang hướng dẫn tổng quan ({reference}).")
            {
                Diagnostic = $"chapterId={owner.Id}; ref={reference}; reason=overview_target"
            };

        var byId = substantive.Where(c => string.Equals(c.Id, reference, StringComparison.Ordinal)).ToArray();
        if (byId.Length == 1) return (byId[0], "id");
        if (byId.Length > 1)
            throw AmbiguousPrerequisite(owner, reference, byId, "id");

        var byTitle = substantive.Where(c => c.Title.Trim().Equals(reference, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (byTitle.Length == 1) return (byTitle[0], "title");
        if (byTitle.Length > 1)
            throw AmbiguousPrerequisite(owner, reference, byTitle, "title");

        var byCovers = substantive
            .Where(c => coversByChapter.TryGetValue(c.Id, out var covers) &&
                        covers.Contains(reference, StringComparer.OrdinalIgnoreCase))
            .ToArray();
        if (byCovers.Length == 1) return (byCovers[0], "covers");
        if (byCovers.Length > 1)
            throw AmbiguousPrerequisite(owner, reference, byCovers, "covers");

        var normalizedRef = NormalizeAlias(reference);
        if (normalizedRef.Length > 0)
        {
            var byNormalizedTitle = substantive
                .Where(c => NormalizeAlias(c.Title) == normalizedRef)
                .ToArray();
            if (byNormalizedTitle.Length == 1) return (byNormalizedTitle[0], "normalized_title");
            if (byNormalizedTitle.Length > 1)
                throw AmbiguousPrerequisite(owner, reference, byNormalizedTitle, "normalized_title");
        }

        var looksLikeId = reference.StartsWith("ch_", StringComparison.OrdinalIgnoreCase);
        var reason = looksLikeId ? "stale_or_unknown_chapter_id" : "no_matching_chapter";
        throw new DeepTutorContractException("CHAPTER_PREREQUISITE_MISSING",
            $"Không xác định duy nhất chương tiên quyết: {reference} (không tìm thấy chương phù hợp).")
        {
            Diagnostic = $"chapterId={owner.Id}; ref={reference}; reason={reason}; matchCount=0; validChapters=[{validSummary}]"
        };
    }

    private static DeepTutorContractException AmbiguousPrerequisite(
        DeepTutorChapterContract owner,
        string reference,
        DeepTutorChapterContract[] candidates,
        string matchKind)
    {
        var list = string.Join(", ", candidates.Select(c => $"{c.Id} ({c.Title})"));
        return new DeepTutorContractException("CHAPTER_PREREQUISITE_AMBIGUOUS",
            $"Không xác định duy nhất chương tiên quyết: {reference} (khớp {candidates.Length} chương).")
        {
            Diagnostic = $"chapterId={owner.Id}; ref={reference}; reason=ambiguous_match; matchKind={matchKind}; matchCount={candidates.Length}; candidates=[{list}]"
        };
    }

    private static string NormalizeAlias(string value)
    {
        var folded = value.Trim().ToLowerInvariant()
            .Replace('đ', 'd')
            .Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(folded.Length);
        var lastSep = false;
        foreach (var ch in folded)
        {
            var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                lastSep = false;
            }
            else if (sb.Length > 0 && !lastSep)
            {
                sb.Append('_');
                lastSep = true;
            }
        }
        return sb.ToString().TrimEnd('_');
    }

    private static void ValidateSpineCore(DeepTutorSpineContract spine, bool requirePageIds)
    {
        var allPageIds = spine.Chapters.SelectMany(chapter => chapter.PageIds).ToArray();
        if (allPageIds.Distinct(StringComparer.Ordinal).Count() != allPageIds.Length &&
            spine.ValidationIssues.Any(issue => issue.Code == "SPINE_PAGE_ID_INVALID"))
            throw new DeepTutorContractException("SPINE_PAGE_DUPLICATE", "Danh sách trang DeepTutor bị trùng giữa các chương.");
        if (spine.ChaptersState != DeepTutorFieldState.Populated || spine.Chapters.Length == 0)
            throw new DeepTutorContractException("SPINE_SHAPE_INVALID", "DeepTutor trả cấu trúc chương rỗng hoặc sai định dạng.");
        var substantive = spine.Chapters.Where(chapter => chapter.ContentType != "overview").ToArray();
        if (substantive.Length == 0)
            throw new DeepTutorContractException("SPINE_CHAPTER_MISSING", "DeepTutor không trả chương học nào ngoài trang hướng dẫn.");
        if (substantive.Any(chapter => chapter.Id.Length == 0 || !NonEmpty(chapter.Title, 150) || (requirePageIds && chapter.PageIds.Length == 0)))
            throw new DeepTutorContractException("SPINE_SHAPE_INVALID",
                requirePageIds
                    ? "Chương DeepTutor thiếu mã, tên hoặc danh sách trang."
                    : "Chương DeepTutor thiếu mã hoặc tên hợp lệ.");
        var pageIds = substantive.SelectMany(chapter => chapter.PageIds).ToArray();
        if (pageIds.Distinct(StringComparer.Ordinal).Count() != pageIds.Length)
            throw new DeepTutorContractException("SPINE_PAGE_DUPLICATE", "Danh sách trang DeepTutor bị trùng giữa các chương.");
        var malformed = spine.ValidationIssues.Where(issue => issue.Code is "SPINE_PAGE_ID_INVALID" or "CHAPTER_ID_INVALID").ToArray();
        if (malformed.Length > 0)
            throw new DeepTutorContractException(malformed[0].Code, malformed[0].Message);
    }

    public static DeepTutorChapterContract NormalizeChapter(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object)
            throw new DeepTutorContractException("CHAPTER_SHAPE_UNSUPPORTED", "Chương DeepTutor không đúng định dạng được hỗ trợ.");
        var pageIds = ReadStrings(payload, "page_ids", out _);
        var objectives = ReadObjectives(payload, "learning_objectives");
        var anchors = ReadAnchorShape(payload);
        var issues = new List<DeepTutorContractIssue>();
        AddObjectiveIssues(issues, "CHAPTER", objectives);
        if (anchors.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            issues.Add(new("CHAPTER_SOURCE_ANCHOR_MALFORMED", "source_anchors của chương không đúng cấu trúc được hỗ trợ."));
        return new(payload.Clone(), Text(payload, "id"), Text(payload, "title"), Text(payload, "content_type"), pageIds,
            objectives)
        {
            SourceAnchors = anchors,
            ValidationIssues = issues.ToArray()
        };
    }

    public static DeepTutorPageContract NormalizePage(
        JsonElement response,
        DeepTutorChapterContract chapter,
        string expectedPageId,
        string expectedBookId,
        string expectedKnowledgeBase,
        JsonElement taxonomyOwner = default)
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
        if (!taxonomy.Explicit && taxonomyOwner.ValueKind == JsonValueKind.Object)
            taxonomy = ReadTaxonomy(taxonomyOwner);
        if (!taxonomy.Resolved)
            issues.Add(new("TAXONOMY_UNRESOLVED", "DeepTutor chưa cung cấp Domain, Topic và Skill tường minh, hợp lệ. Cần Quản lý học thuật đối chiếu danh mục chuẩn."));

        var chapterAnchors = EvaluateAnchorShape(chapter.SourceAnchors, expectedKnowledgeBase);
        var pageAnchors = EvaluateAnchorShape(ReadAnchorShape(payload), expectedKnowledgeBase);
        var blockAnchors = new List<DeepTutorBlockAnchorState>();
        var blockStates = new List<DeepTutorFieldState>();
        var blockObjectives = new List<DeepTutorObjectives>();
        var blockMalformedState = false;
        if (payload.TryGetProperty("blocks", out var blocks) && blocks.ValueKind != JsonValueKind.Null)
        {
            if (blocks.ValueKind == JsonValueKind.Array)
            {
                foreach (var block in blocks.EnumerateArray())
                {
                    if (block.ValueKind != JsonValueKind.Object)
                    {
                        blockMalformedState = true;
                        continue;
                    }
                    var blockId = Text(block, "id");
                    var shape = ReadAnchorShape(block);
                    var evaluated = EvaluateAnchorShape(shape, expectedKnowledgeBase);
                    blockAnchors.Add(new(blockId, evaluated));
                    if (shape.State != DeepTutorFieldState.Missing)
                        blockStates.Add(evaluated.State);
                    var blockObjective = ReadObjectives(block, "learning_objectives");
                    blockObjectives.Add(blockObjective);
                    if (blockObjective.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
                        issues.Add(new("BLOCK_OBJECTIVES_MALFORMED", $"learning_objectives của khối {blockId} không đúng cấu trúc."));
                }
            }
            else
            {
                blockMalformedState = true;
            }
        }
        var blockState = blockMalformedState || blockStates.Any(state => state is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            ? DeepTutorFieldState.Malformed
            : blockStates.Count == 0 ? DeepTutorFieldState.Missing
            : blockStates.Any(state => state == DeepTutorFieldState.Populated) ? DeepTutorFieldState.Populated
            : blockStates.Contains(DeepTutorFieldState.Null) ? DeepTutorFieldState.Null
            : blockStates.Contains(DeepTutorFieldState.Empty) ? DeepTutorFieldState.Empty
            : DeepTutorFieldState.Missing;

        var allSets = new List<DeepTutorAnchorSet> { chapterAnchors, pageAnchors };
        allSets.AddRange(blockAnchors.Select(item => item.Anchors));
        var anchors = allSets.SelectMany(set => set.Values).ToArray();
        var hasValidAnchor = allSets.Any(set => set.HasValid);
        var anyMalformed = allSets.Any(set => set.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported);
        var anyPresent = allSets.Any(set => set.State is not (DeepTutorFieldState.Missing));
        var anchorState = anyMalformed ? DeepTutorFieldState.Malformed
            : hasValidAnchor ? DeepTutorFieldState.Populated
            : anyPresent ? DeepTutorFieldState.Empty : DeepTutorFieldState.Missing;
        if (anchors.Length == 0 || anchorState is DeepTutorFieldState.Missing or DeepTutorFieldState.Null)
            issues.Add(new("SOURCE_ANCHOR_MISSING", "Trang chưa có trích đoạn nguồn gắn với Knowledge Base đã chọn. Cần kiểm tra tài liệu gốc."));
        else if (!hasValidAnchor || anchorState == DeepTutorFieldState.Malformed)
            issues.Add(new("SOURCE_ANCHOR_INVALID", "Anchor nguồn thiếu Knowledge Base hợp lệ hoặc trích đoạn. Cần kiểm tra nguồn trước khi duyệt."));
        if (chapterAnchors.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            issues.Add(new("CHAPTER_SOURCE_ANCHOR_INVALID", "Anchor nguồn cấp chương không đúng Knowledge Base hoặc thiếu trích đoạn."));
        if (pageAnchors.State is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            issues.Add(new("PAGE_SOURCE_ANCHOR_INVALID", "Anchor nguồn cấp trang không đúng Knowledge Base hoặc thiếu trích đoạn."));
        if (blockState is DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            issues.Add(new("BLOCK_SOURCE_ANCHOR_INVALID", "Anchor nguồn cấp khối không đúng Knowledge Base hoặc thiếu trích đoạn."));

        var suggestions = SuggestObjectivesFromContent(payload, expectedKnowledgeBase);
        return new(payload, ContractVersion, Hash(response), id, bookId, chapterId, title,
            Text(payload, "status"), objectives, taxonomy, anchors, hasValidAnchor, issues.Distinct().ToArray())
        {
            ChapterSourceAnchors = chapterAnchors,
            PageSourceAnchors = pageAnchors,
            BlockSourceAnchorsState = blockState,
            BlockSourceAnchors = blockAnchors.ToArray(),
            BlockObjectives = blockObjectives.ToArray(),
            ObjectiveSuggestions = suggestions
        };
    }

    /// <summary>
    /// Only explicit objective statements visible in verified knowledge-base anchors may be suggested.
    /// Suggestions are always unapproved and never populate learning_objectives or the lesson objective.
    /// </summary>
    public static DeepTutorObjectiveSuggestion[] SuggestObjectivesFromContent(JsonElement payload, string expectedKnowledgeBase)
    {
        var snippets = new List<string>();
        foreach (var owner in new[] { payload })
        {
            foreach (var anchor in LessonBlock.Items(owner, "source_anchors"))
            {
                if (Text(anchor, "kind") != "kb" || Text(anchor, "kb_name") != expectedKnowledgeBase) continue;
                var snippet = Text(anchor, "snippet");
                if (NonEmpty(snippet, 4000)) snippets.Add(snippet);
            }
            foreach (var block in LessonBlock.Items(owner, "blocks"))
                foreach (var anchor in LessonBlock.Items(block, "source_anchors"))
                {
                    if (Text(anchor, "kind") != "kb" || Text(anchor, "kb_name") != expectedKnowledgeBase) continue;
                    var snippet = Text(anchor, "snippet");
                    if (NonEmpty(snippet, 4000)) snippets.Add(snippet);
                }
        }
        return snippets.SelectMany(snippet => snippet.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(line => System.Text.RegularExpressions.Regex.Match(line,
                @"^(?:Mục tiêu(?:\s+bài\s+học)?|Learning\s+objectives?)\s*[:\-–]\s*(.{8,500})$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value.Trim())
            .Where(text => text.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(text => new DeepTutorObjectiveSuggestion(text,
                snippets.First(snippet => snippet.Contains(text, StringComparison.Ordinal))))
            .ToArray();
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

    /// <summary>
    /// Deterministic consumer normalization: DeepTutor 1.7.7 emits no taxonomy on
    /// pages, but the spine carries skill-like dependency nodes linked to chapters
    /// through `covers` (or chapter_id). Surface those as skill proposals only;
    /// this never invents domain/topic and never marks taxonomy resolved.
    /// </summary>
    public static DeepTutorSkill[] SkillsFromSpineCovers(JsonElement chapterPayload, JsonElement spinePayload)
    {
        if (spinePayload.ValueKind != JsonValueKind.Object
            || !spinePayload.TryGetProperty("dependency_evidence", out var evidence)
            || evidence.ValueKind != JsonValueKind.Object
            || !evidence.TryGetProperty("nodes", out var nodes)
            || nodes.ValueKind != JsonValueKind.Array)
            return [];
        var covers = ReadStrings(chapterPayload, "covers", out _);
        var chapterId = Text(chapterPayload, "id");
        var result = new List<DeepTutorSkill>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in nodes.EnumerateArray())
        {
            if (node.ValueKind != JsonValueKind.Object) continue;
            var id = Text(node, "id");
            var selected = id.Length > 0 && (covers.Contains(id, StringComparer.Ordinal)
                || (covers.Length == 0 && chapterId.Length > 0 && Text(node, "chapter_id") == chapterId));
            if (!selected || !seen.Add(id)) continue;
            var label = Text(node, "label");
            var description = Text(node, "description");
            if (NonEmpty(label, 200) && NonEmpty(description, 1000))
                result.Add(new(label, [description]));
        }
        return result.ToArray();
    }

    private static DeepTutorAnchorSet ReadAnchorShape(JsonElement owner)
    {
        if (!owner.TryGetProperty("source_anchors", out var value))
            return new(DeepTutorFieldState.Missing, [], 0, 0);
        if (value.ValueKind == JsonValueKind.Null)
            return new(DeepTutorFieldState.Null, [], 0, 0);
        if (value.ValueKind != JsonValueKind.Array)
            return new(DeepTutorFieldState.Malformed, [], 0, 0);
        if (value.GetArrayLength() == 0)
            return new(DeepTutorFieldState.Empty, [], 0, 0);
        var anchors = new List<JsonElement>();
        var malformed = false;
        foreach (var anchor in value.EnumerateArray())
        {
            if (anchor.ValueKind == JsonValueKind.Object) anchors.Add(anchor.Clone());
            else malformed = true;
        }
        return new(malformed ? DeepTutorFieldState.Malformed : DeepTutorFieldState.Populated,
            anchors.ToArray(), 0, malformed ? 1 : 0);
    }

    private static DeepTutorAnchorSet EvaluateAnchorShape(DeepTutorAnchorSet shape, string expectedKnowledgeBase)
    {
        if (shape.State is DeepTutorFieldState.Missing or DeepTutorFieldState.Null or DeepTutorFieldState.Empty
            or DeepTutorFieldState.Malformed or DeepTutorFieldState.Unsupported)
            return shape;
        var valid = 0;
        var invalid = shape.InvalidCount;
        foreach (var anchor in shape.Values)
        {
            // Some upstream anchors carry the knowledge-base name in `ref`
            // instead of `kb_name`; accept that deterministic placement only.
            var kbName = Text(anchor, "kb_name");
            if (kbName.Length == 0) kbName = Text(anchor, "ref");
            if (Text(anchor, "kind") == "kb" && kbName == expectedKnowledgeBase &&
                NonEmpty(Text(anchor, "snippet"), 4000))
                valid++;
            else
                invalid++;
        }
        var state = invalid > 0 ? DeepTutorFieldState.Malformed
            : valid > 0 ? DeepTutorFieldState.Populated : DeepTutorFieldState.Malformed;
        return new(state, shape.Values, valid, invalid);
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
