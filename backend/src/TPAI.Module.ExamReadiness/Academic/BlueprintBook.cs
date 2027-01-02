using System.Text.Json;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using System.Security.Cryptography;
using System.Text;

namespace TPAI.Module.ExamReadiness.Academic;

public record BlueprintLesson(Guid Id, string Domain, string Topic, string Skill, string Objective, Guid[] Requires,
    string Chapter, string Title, string Body, bool Locked, Guid SourceId, string File, string Hash, string Book, string Page, string Citation)
{
    public Guid? GenerationJobId { get; init; }
    public int SchemaVersion { get; init; }
    public LessonBlock[] Blocks { get; init; } = [];
    public JsonElement[] SourceAnchors { get; init; } = [];
    public string? Kb { get; init; }
    public bool CitationReviewRequired { get; init; }
    public bool GradeNineMath { get; init; }
    public SourceMatch[] Matches { get; init; } = [];
    public CoverageItem[] Coverage { get; init; } = [];
    public BlueprintTaxonomyProposal? OriginalTaxonomy { get; init; }
    public QualityReport? Quality { get; init; }
    public AcademicResolution? Resolution { get; init; }
    public string? ReviewNote { get; init; }
    public BlueprintCitationEvidence[]? CitationReviews { get; init; }
    public BlueprintSkillProposal[]? SkillProposals { get; init; }
    public string TaxonomyStatus { get; init; } = "LEGACY_REVIEW";
    public Guid? TaxonomyReviewedBy { get; init; }
    public DateTime? TaxonomyReviewedAt { get; init; }
    public string? TaxonomyReviewNote { get; init; }
    public BlueprintSkillPrerequisiteProposal[] SkillPrerequisiteProposals { get; init; } = [];
    public BlueprintClaimEvidence[] ClaimEvidence { get; init; } = [];
    public QualityIssue[] ContractIssues { get; init; } = [];
    public DeepTutorPageProvenance? DeepTutorProvenance { get; init; }
    public DeepTutorObjectiveSuggestion[] ObjectiveSuggestions { get; init; } = [];
    public string SourceCoverageManifestVersion { get; init; } = "";
    public string SourceCoverageManifestHash { get; init; } = "";
    public SourceCoverageManifest? SourceManifest { get; init; }
    public DuplicateCandidate[] DuplicateCandidates { get; init; } = [];
    public string[] AutomaticValidationDiagnostics { get; init; } = [];
    public string[] AutomaticValidationActions { get; init; } = [];
}
public sealed record BlueprintSkillProposal(string Name, string[] Objectives, string Provenance = "EXPLICIT");
public sealed record BlueprintSkillPrerequisiteProposal(string SkillName, Guid PrerequisiteLessonId,
    string PrerequisiteSkillName, string Evidence)
{
    public string Status { get; init; } = "PROPOSED";
    public Guid? ReviewedBy { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? Note { get; init; }
    public string RelationType { get; init; } = "PREREQUISITE";
}
public sealed record BlueprintLearningObjective(Guid Id, string Text, Guid[] SkillIds, string? AssessmentCriteria,
    Guid LessonId, int Revision, JsonElement[] SourceEvidence);
public sealed record ClaimEvidencePointer(string Kind, string Reference, int? PdfPage = null,
    string? BlockId = null, string? SnippetHash = null, string? SourceDocumentSha256 = null,
    string? DocumentId = null, string? Kb = null, string? ChunkId = null, string? Quote = null,
    string EvidenceVersion = "1");
public sealed record ClaimReviewHistory(DateTime ReviewedAt, Guid? Reviewer, string Decision, string? Note,
    string Origin, string VerificationStatus);
public sealed record BlueprintClaimEvidence(string BlockId, string ClaimText, string MachineResult, string ReviewerDecision,
    Guid SourceId, string? SourceReference, string? SourcePage, string? SourceExcerpt, Guid? ReviewedBy,
    DateTime? ReviewedAt, string? Note)
{
    public string Origin { get; init; } = "SOURCE_DERIVED";
    public string SourceEvidenceStatus { get; init; } = "UNVERIFIED";
    public string MachineVerifierVersion { get; init; } = "";
    public string MachineContentHash { get; init; } = "";
    public string MachineSourceHash { get; init; } = "";
    public string MachineManifestHash { get; init; } = "";
    public string MachinePayloadHash { get; init; } = "";
    public string MachineRationale { get; init; } = "";
    public DateTime? MachineVerifiedAt { get; init; }
    public string MachineOutcome { get; init; } = "";
    public string HumanEvidenceHash { get; init; } = "";
    public string HumanSourceHash { get; init; } = "";
    public string HumanPayloadHash { get; init; } = "";
    public string HumanReviewStatus => ReviewerDecision;
    public string MachineVerificationStatus => MachineResult;
    public string AcademicGateStatus =>
        AcademicAutoValidator.ValidRecord(this)
            ? "VERIFIED"
            : ReviewerDecision == "SUPPORTED" && Origin != "UNVERIFIED" &&
              MachineResult is "NOT_RUN" or "INCONCLUSIVE" && VerificationStatus == "HUMAN_EXCEPTION" &&
              ReviewHistory.Any(h => h.VerificationStatus == "HUMAN_EXCEPTION" && h.Reviewer == ReviewedBy &&
                  h.ReviewedAt == ReviewedAt && h.Decision == ReviewerDecision && h.Note == Note && h.Origin == Origin)
                ? "EXCEPTION" : "BLOCKED";
    public string VerificationStatus { get; init; } = "";
    public string ProviderName { get; init; } = "DeepTutor";
    public string ModelName { get; init; } = "";
    public string ProviderVersion { get; init; } = "";
    public double? Confidence { get; init; }
    public ClaimEvidencePointer[] EvidencePointers { get; init; } = [];
    public ClaimReviewHistory[] ReviewHistory { get; init; } = [];
}
public sealed record BlueprintTaxonomyProposal(string Domain, string Topic, BlueprintSkillProposal[] Skills, string[] Objectives)
{
    public string ResolutionStatus { get; init; } = "PROPOSED";
    public string[] Evidence { get; init; } = [];
    public string[] DomainCandidates { get; init; } = [];
    public string[] TopicCandidates { get; init; } = [];
    public DeepTutorContractIssue[] ValidationIssues { get; init; } = [];
    public string ContractVersion { get; init; } = "";
    public string PageResponseSha256 { get; init; } = "";
    public DeepTutorObjectiveSuggestion[] SuggestedObjectives { get; init; } = [];
    public string[] ValidationDiagnostics { get; init; } = [];
    public BlueprintSkillRelation[] SkillRelations { get; init; } = [];
    public string ChapterObjectivesState { get; init; } = "";
    public string PageObjectivesState { get; init; } = "";
    public string ChapterAnchorsState { get; init; } = "";
    public string PageAnchorsState { get; init; } = "";
    public string BlockAnchorsState { get; init; } = "";
}
public sealed record BlueprintSkillRelation(string SourceSkill, string TargetSkill, string RelationType, string Evidence);
public record BlueprintRevision(string Note, BlueprintLesson[] Lessons);
public record BlueprintEdit(int Revision, Guid SourceId, Guid? Target, string? Feedback, BlueprintLesson[]? Lessons,
    string GenerationMode = "AUTO", string? GenerationRequestId = null, Guid? GenerationJobId = null);
public record FlowRow(Guid Id, Guid OwnerId, Guid SchoolId, Guid TrackId, Guid? CurriculumId, string Subject, byte Grade, short AcademicYear,
    int Revision, string History, DateTime CreatedAt, DateTime? ApprovedAt, DateTime? PublishedAt, Guid? ExamComponentId = null);

public static class BlueprintBook
{
    public static BlueprintSkillProposal[] SkillsForLesson(BlueprintLesson lesson) =>
        lesson.SkillProposals is { Length: > 0 } proposals
            ? proposals
            : lesson.TaxonomyStatus == "UNRESOLVED" ? [] : [new BlueprintSkillProposal(lesson.Skill, [lesson.Objective])];

    public static BlueprintCitationEvidence[] CitationsForReview(BlueprintLesson lesson) =>
        lesson.CitationReviews is { Length: > 0 } reviews
            ? reviews
            : lesson.Citation.Split('•', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(text => new BlueprintCitationEvidence(text, "UNVERIFIED", null, null, null, null)).ToArray();

    public static BlueprintLearningObjective[] LearningObjectivesForLesson(BlueprintLesson lesson, Guid[] skillIds, int revision)
    {
        var skills = SkillsForLesson(lesson);
        if (skills.Length != skillIds.Length || revision < 1)
            throw new AcademicValidationException("Objective cần danh sách skill và revision khớp bản thiết kế.");

        var candidates = new List<(string Text, Guid[] SkillIds)>();
        if (NonEmpty(lesson.Objective, 1000)) candidates.Add((lesson.Objective.Trim(), skillIds.Distinct().ToArray()));
        for (var index = 0; index < skills.Length; index++)
            foreach (var objective in skills[index].Objectives)
                if (NonEmpty(objective, 1000)) candidates.Add((objective.Trim(), [skillIds[index]]));

        var evidence = lesson.SourceAnchors.Concat(lesson.Blocks.SelectMany(block => block.SourceAnchors))
            .GroupBy(anchor => JsonSerializer.Serialize(anchor), StringComparer.Ordinal)
            .Select(group => group.First()).ToArray();
        return candidates.GroupBy(candidate => candidate.Text, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var text = group.First().Text;
                var stableIdInput = Encoding.UTF8.GetBytes($"learning-objective:{lesson.Id:N}:{text}");
                var id = new Guid(SHA256.HashData(stableIdInput).AsSpan(0, 16));
                return new BlueprintLearningObjective(id, text, group.SelectMany(candidate => candidate.SkillIds).Distinct().ToArray(),
                    null, lesson.Id, revision, evidence);
            }).ToArray();
    }

    public static BlueprintClaimEvidence[] ClaimsForReview(BlueprintLesson lesson)
    {
        var existing = (lesson.ClaimEvidence ?? []).ToDictionary(claim => claim.BlockId, StringComparer.Ordinal);
        BlueprintClaimEvidence Build(string blockId, string text, LessonBlock? block, bool edited)
        {
            var matches = block == null ? lesson.Matches : lesson.Matches.Where(match => match.BlockId == block.Id).ToArray();
            var origin = ClassifyProvenanceOrigin(lesson, text, block, edited, matches);
            var prior = existing.TryGetValue(blockId, out var saved) &&
                saved.ClaimText == text.Trim() && saved.SourceId == lesson.SourceId ? saved : null;
            if (prior?.MachineSourceHash is { Length: > 0 } && !AcademicAutoValidator.BoundTo(lesson, block, prior))
                prior = null;
            if (prior?.HumanSourceHash is { Length: > 0 } && !AcademicAutoValidator.ValidHumanEvidence(lesson, block, prior))
                prior = null;
            var pointers = BuildEvidencePointers(lesson, block, matches, text);
            var provenance = lesson.DeepTutorProvenance;
            var priorOrigin = prior is not null && (AcademicAutoValidator.BoundTo(lesson, block, prior) ||
                AcademicAutoValidator.ValidHumanEvidence(lesson, block, prior))
                ? prior.Origin : lesson.SourceManifest is not null ? origin : prior?.Origin ?? origin;
            var priorVerification = prior?.VerificationStatus is { Length: > 0 } status && status != "VERIFIED"
                ? status : VerificationStatusForDecision(prior?.ReviewerDecision);
            var history = prior?.ReviewHistory is { Length: > 0 } savedHistory
                ? savedHistory
                : priorVerification != "HUMAN_EXCEPTION" && prior?.ReviewedBy is { } legacyReviewer && prior.ReviewedAt is { } legacyReviewedAt &&
                  prior.ReviewerDecision is { Length: > 0 } legacyDecision
                    ? [new ClaimReviewHistory(legacyReviewedAt, legacyReviewer, legacyDecision, prior.Note,
                        priorOrigin, priorVerification)]
                    : [];
            var machineResult = prior?.MachineResult ?? "NOT_RUN";
            if (prior is not null && machineResult == "VERIFIED" &&
                !AcademicAutoValidator.ClaimPolicyCompatible(lesson, block, prior))
                machineResult = "INCONCLUSIVE";
            return new BlueprintClaimEvidence(blockId, text.Trim(), machineResult, prior?.ReviewerDecision ?? "UNREVIEWED",
                lesson.SourceId, prior?.SourceReference, prior?.SourcePage, prior?.SourceExcerpt,
                prior?.ReviewedBy, prior?.ReviewedAt, prior?.Note)
            {
                Origin = priorOrigin,
                SourceEvidenceStatus = prior?.SourceEvidenceStatus ?? "UNVERIFIED",
                MachineVerifierVersion = prior?.MachineVerifierVersion ?? "",
                MachineContentHash = prior?.MachineContentHash ?? "",
                MachineSourceHash = prior?.MachineSourceHash ?? "",
                MachineManifestHash = prior?.MachineManifestHash ?? "",
                MachinePayloadHash = prior?.MachinePayloadHash ?? "",
                MachineRationale = prior?.MachineRationale ?? "",
                MachineVerifiedAt = prior?.MachineVerifiedAt,
                MachineOutcome = prior?.MachineOutcome ?? "",
                HumanEvidenceHash = prior?.HumanEvidenceHash ?? "",
                HumanSourceHash = prior?.HumanSourceHash ?? "",
                HumanPayloadHash = prior?.HumanPayloadHash ?? "",
                VerificationStatus = priorVerification,
                ProviderName = prior?.ProviderName is { Length: > 0 } provider ? provider : provenance?.ProviderName ?? "DeepTutor",
                ModelName = prior?.ModelName ?? "",
                ProviderVersion = prior?.ProviderVersion is { Length: > 0 } version ? version
                    : provenance?.ProviderVersion is { Length: > 0 } pv ? pv : provenance?.ContractVersion ?? "",
                Confidence = prior?.Confidence ?? ConfidenceForOrigin(priorOrigin),
                EvidencePointers = prior is not null && (AcademicAutoValidator.BoundTo(lesson, block, prior) ||
                    AcademicAutoValidator.ValidHumanEvidence(lesson, block, prior))
                    ? prior.EvidencePointers : pointers,
                ReviewHistory = history
            };
        }

        var expected = lesson.Blocks.Where(block => !string.IsNullOrWhiteSpace(block.EditedText ?? block.Text))
            .Select(block => Build(block.Id, block.EditedText ?? block.Text, block, block.EditedText != null)).ToArray();
        if (expected.Length == 0 && NonEmpty(lesson.Body, 100000))
            expected = [Build("$lesson", lesson.Body, null, false)];
        return expected;
    }

    public static string ClassifyProvenanceOrigin(BlueprintLesson lesson, string text, LessonBlock? block,
        bool edited, SourceMatch[] matches)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return "UNVERIFIED";
        if (trimmed.Contains("AI_ENRICHMENT", StringComparison.Ordinal)) return "AI_ENRICHMENT";
        if (matches.Any(match => match.PdfPage > 0 && !string.IsNullOrWhiteSpace(match.Snippet) &&
                (lesson.SourceManifest is not { } manifest ||
                    (manifest.SourceHash.Equals(lesson.Hash, StringComparison.OrdinalIgnoreCase) &&
                     manifest.SourceId == lesson.SourceId.ToString("D") &&
                     manifest.Items.Any(i => i.PdfPage == match.PdfPage &&
                         i.RawText.Contains(trimmed, StringComparison.Ordinal)))) &&
                string.Equals(match.Snippet.Trim(), trimmed, StringComparison.Ordinal)))
            return "SOURCE_EXACT";
        // A shared phrase or KB identifier cannot establish entailment.
        return "UNVERIFIED";
    }

    public static string VerificationStatusForDecision(string? decision) => decision switch
    {
        "SUPPORTED" => "NEEDS_REVIEW",
        "CONTRADICTED" => "CONTRADICTED",
        "INSUFFICIENT" => "INSUFFICIENT",
        "NOT_VERIFIABLE" => "NOT_VERIFIABLE",
        _ => "UNREVIEWED"
    };

    public static double? ConfidenceForOrigin(string origin) => origin switch
    {
        "SOURCE_EXACT" => 1.0,
        "SOURCE_DERIVED" => 0.8,
        "SOURCE_PARAPHRASED" => 0.75,
        "AI_ENRICHMENT" => 0.5,
        _ => null
    };

    public static ClaimEvidencePointer[] BuildEvidencePointers(BlueprintLesson lesson, LessonBlock? block,
        SourceMatch[] matches, string text)
    {
        var pointers = new List<ClaimEvidencePointer>();
        foreach (var match in matches)
            pointers.Add(new("PDF_PAGE", $"pdf-page:{match.PdfPage}", match.PdfPage, block?.Id,
                SnippetHash(match.Snippet), lesson.Hash, lesson.SourceId.ToString("D"), lesson.Kb,
                Quote: match.Snippet));
        if (block != null)
        {
            foreach (var anchor in block.SourceAnchors)
            {
                var snippet = LessonBlock.Field(anchor, "snippet");
                if (snippet.Length == 0) continue;
                var reference = LessonBlock.Field(anchor, "ref");
                pointers.Add(new("SOURCE_ANCHOR",
                    reference.Length > 0 ? reference : $"kb:{LessonBlock.Field(anchor, "kb_name")}",
                    VerifiedAnchorPdfPage(lesson, anchor, snippet), block.Id, SnippetHash(snippet),
                    Quote: snippet));
            }
        }
        if (block is null) foreach (var anchor in lesson.SourceAnchors)
        {
            var snippet = LessonBlock.Field(anchor, "snippet");
            if (snippet.Length == 0) continue;
            pointers.Add(new("LESSON_ANCHOR", LessonBlock.Field(anchor, "ref"),
                VerifiedAnchorPdfPage(lesson, anchor, snippet), null, SnippetHash(snippet), Quote: snippet));
        }
        if (pointers.Count == 0 && text.Length > 0)
            pointers.Add(new("BLOCK_TEXT", $"block:{block?.Id ?? "$lesson"}", null, block?.Id, SnippetHash(text)));
        return pointers.GroupBy(pointer => (pointer.Kind, pointer.Reference, pointer.PdfPage, pointer.BlockId, pointer.SnippetHash))
            .Select(group => group.First()).ToArray();
    }

    /// <summary>
    /// Upstream anchors carry a real `pdf_page`, but it is only trusted when the
    /// persisted source manifest for that exact page contains the snippet.
    /// Otherwise the location stays unknown instead of being fabricated.
    /// </summary>
    private static int? VerifiedAnchorPdfPage(BlueprintLesson lesson, JsonElement anchor, string snippet)
    {
        if (!anchor.TryGetProperty("pdf_page", out var page) || page.ValueKind != JsonValueKind.Number
            || !page.TryGetInt32(out var pdfPage) || pdfPage <= 0)
            return null;
        var manifest = lesson.SourceManifest;
        if (manifest is null) return null;
        var compactSnippet = CompactComparison(snippet);
        if (compactSnippet.Length < 8) return null;
        return manifest.Items.Any(item => item.PdfPage == pdfPage
            && CompactComparison(item.RawText).Contains(compactSnippet)) ? pdfPage : null;
    }

    internal static string SnippetHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CompactComparison(value)))).ToLowerInvariant()[..16];

    internal static string CompactComparison(string value) =>
        string.Join("", (value ?? "").Normalize().ToLowerInvariant().Where(ch => !char.IsWhiteSpace(ch)));

    public static void Validate(BlueprintLesson[] rows)
    {
        if (rows.Length is 0 or > 100 || rows.Any(r => r is null || r.Id == Guid.Empty || r.Requires == null ||
            r.TaxonomyStatus is not ("UNRESOLVED" or "PROPOSED" or "APPROVED" or "LEGACY_REVIEW") ||
            r.TaxonomyStatus != "UNRESOLVED" && (!NonEmpty(r.Domain, 150) || !NonEmpty(r.Topic, 150)) ||
            r.TaxonomyStatus == "APPROVED" && !NonEmpty(r.Skill, 200) || r.ContractIssues is null ||
            !NonEmpty(r.Objective, 1000) && !((r.TaxonomyStatus == "UNRESOLVED" || r.TaxonomyStatus == "PROPOSED") &&
                r.ContractIssues.Any(issue => issue.Code is "PAGE_OBJECTIVES_MISSING" or "PAGE_OBJECTIVES_MALFORMED")) ||
            !NonEmpty(r.Chapter, 500) || !NonEmpty(r.Title, 250) || !NonEmpty(r.Body, 100000) || r.Body.Trim().Length < 150 ||
            r.SkillPrerequisiteProposals is null || r.ClaimEvidence is null || !NonEmpty(r.Book, 256) ||
            !NonEmpty(r.Page, 256) || r.SourceId == Guid.Empty))
            throw new AcademicValidationException("Cần 1–100 bài đủ thông tin, mỗi bài tối thiểu 150 ký tự.");
        if (rows.DistinctBy(x => x.Id).Count() != rows.Length)
            throw new AcademicValidationException("Mã bài bị trùng.");
        foreach (var row in rows)
        {
            var skills = SkillsForLesson(row);
            if (row.TaxonomyStatus == "UNRESOLVED" && skills.Length == 0) continue;
            if (skills.Length is 0 or > 20 || skills.Any(skill => skill == null || !NonEmpty(skill.Name, 200) ||
                    skill.Objectives is null or { Length: 0 } or { Length: > 20 } || skill.Objectives.Any(objective => !NonEmpty(objective, 1000))) ||
                skills.Select(skill => skill.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != skills.Length)
                throw new AcademicValidationException("Mỗi bài cần các kỹ năng duy nhất và mục tiêu học tập rõ ràng.");
        }
        foreach (var row in rows)
        {
            var skills = SkillsForLesson(row);
            var prerequisiteProposals = row.SkillPrerequisiteProposals;
            if (prerequisiteProposals.Any(proposal => proposal == null || proposal.PrerequisiteLessonId == Guid.Empty ||
                    !NonEmpty(proposal.SkillName, 200) || !NonEmpty(proposal.PrerequisiteSkillName, 200) ||
                    !NonEmpty(proposal.Evidence, 2000) || proposal.Status is not ("PROPOSED" or "APPROVED") ||
                    !AllowedRelationTypes.Contains(BlueprintSkillPrerequisiteResolver.NormalizeRelationType(proposal.RelationType)) ||
                    (BlueprintSkillPrerequisiteResolver.NormalizeRelationType(proposal.RelationType) == "PREREQUISITE" &&
                        !row.Requires.Contains(proposal.PrerequisiteLessonId)) ||
                    !skills.Any(skill => string.Equals(skill.Name.Trim(), proposal.SkillName.Trim(), StringComparison.OrdinalIgnoreCase))))
                throw new AcademicValidationException("Skill prerequisite phải nêu rõ kỹ năng, quan hệ, bài tiên quyết và căn cứ.");
            if (prerequisiteProposals.Any(proposal =>
                    proposal.PrerequisiteLessonId == row.Id ||
                    !rows.Any(parent => parent.Id == proposal.PrerequisiteLessonId && SkillsForLesson(parent).Any(skill =>
                        string.Equals(skill.Name.Trim(), proposal.PrerequisiteSkillName.Trim(), StringComparison.OrdinalIgnoreCase)))))
                throw new AcademicValidationException("Skill prerequisite tham chiếu bài hoặc kỹ năng không tồn tại.");
            var keys = prerequisiteProposals.Select(proposal =>
                $"{BlueprintSkillPrerequisiteResolver.NormalizeRelationType(proposal.RelationType)}\n{proposal.SkillName.Trim()}\n{proposal.PrerequisiteLessonId:D}\n{proposal.PrerequisiteSkillName.Trim()}");
            if (keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != prerequisiteProposals.Length)
                throw new AcademicValidationException("Skill prerequisite bị trùng.");
        }
        var edges = new List<(Guid, Guid)>();
        foreach (var r in rows)
            foreach (var parent in r.Requires)
            {
                if (!rows.Any(x => x.Id == parent) || parent == r.Id || edges.Contains((r.Id, parent)))
                    throw new AcademicValidationException("Quan hệ tiên quyết bị trùng, thiếu bài hoặc tạo vòng lặp.");
                var cycle = SkillGraph.FindCyclePath(r.Id, parent, edges);
                if (cycle.Length > 0)
                    throw new AcademicValidationException("Quan hệ tiên quyết tạo vòng lặp: " +
                        SkillGraph.DescribePath(cycle, id => rows.FirstOrDefault(x => x.Id == id)?.Title ?? id.ToString("D")));
                edges.Add((r.Id, parent));
            }
        // Validate cycles across proposed + approved prerequisite skill pairs (non-prerequisite
        // relations such as RELATED/APPLIES may be bidirectional and must not create prerequisites).
        var skillEdges = new List<(Guid, Guid)>();
        var skillLabels = new Dictionary<Guid, string>();
        foreach (var row in rows)
        {
            foreach (var proposal in row.SkillPrerequisiteProposals)
            {
                if (BlueprintSkillPrerequisiteResolver.NormalizeRelationType(proposal.RelationType) != "PREREQUISITE") continue;
                var targetKey = SkillNodeKey(row.Id, proposal.SkillName);
                var sourceKey = SkillNodeKey(proposal.PrerequisiteLessonId, proposal.PrerequisiteSkillName);
                var targetId = StableSkillNodeId(targetKey);
                var sourceId = StableSkillNodeId(sourceKey);
                skillLabels.TryAdd(targetId, $"{proposal.SkillName.Trim()} ({row.Title})");
                skillLabels.TryAdd(sourceId, $"{proposal.PrerequisiteSkillName.Trim()} ({rows.FirstOrDefault(x => x.Id == proposal.PrerequisiteLessonId)?.Title})");
                if (targetId == sourceId)
                    throw new AcademicValidationException("Skill prerequisite bị tự tham chiếu: " + skillLabels[targetId]);
                if (skillEdges.Contains((targetId, sourceId))) continue;
                var cycle = SkillGraph.FindCyclePath(targetId, sourceId, skillEdges);
                if (cycle.Length > 0)
                    throw new AcademicValidationException("Quan hệ tiên quyết tạo vòng lặp: " +
                        SkillGraph.DescribePath(cycle, id => skillLabels[id]));
                skillEdges.Add((targetId, sourceId));
            }
        }
    }

    private static readonly HashSet<string> AllowedRelationTypes =
        new(StringComparer.OrdinalIgnoreCase) { "PREREQUISITE", "RELATED", "APPLIES", "UNKNOWN" };

    private static string SkillNodeKey(Guid lessonId, string skillName) =>
        $"{lessonId:D}\n{skillName.Trim().ToLowerInvariant()}";

    private static Guid StableSkillNodeId(string key) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes("skill-node:" + key)).AsSpan(0, 16));

    public static BlueprintLesson[] Merge(BlueprintLesson[] before, BlueprintLesson[] edits, Guid? reviewer = null,
        bool provenanceV2 = true, bool deterministicDeduplication = true)
    {
        if (before.Length != edits.Length) throw new AcademicValidationException("Danh sách bài đã thay đổi.");
        var invalidatedCoverageSources = new HashSet<Guid>();
        var coverageReviewSources = new HashSet<Guid>();
        var result = before.Zip(edits, (old, next) =>
        {
            if (next == null || old.Id != next.Id) throw new AcademicValidationException("Sai mã bài.");
            if (old.Locked && string.IsNullOrWhiteSpace(next.ReviewNote)) return old;
            if (old.Locked) next = old with { ReviewNote = next.ReviewNote };
            var blocks = old.Blocks;
            var changed = new List<LessonBlock>();
            if (blocks.Length > 0)
            {
                if (next.Body != old.Body) throw new AcademicValidationException("Hãy chỉnh từng khối trong bài có cấu trúc.");
                if (next.Blocks is { Length: > 0 })
                {
                    if (!blocks.Select(b => b.Id).SequenceEqual(next.Blocks.Select(b => b?.Id)))
                        throw new AcademicValidationException("Sai danh sách khối.");
                    blocks = blocks.Zip(next.Blocks, (b, edit) =>
                    {
                        var textChanged = edit.EditedText != b.EditedText;
                        var figureChanged = edit.EditedFigureContent != b.EditedFigureContent;
                        if (!textChanged && !figureChanged) return b;
                        if (textChanged && figureChanged)
                            throw new AcademicValidationException("Không sửa đồng thời văn bản và dữ liệu hình trên cùng một khối.");
                        if (textChanged)
                        {
                            if (b.Type is not ("text" or "section" or "callout" or "markdown" or "user_note") ||
                                edit.EditedText != null && !NonEmpty(edit.EditedText, 100000))
                                throw new AcademicValidationException("Nội dung sửa không hợp lệ.");
                            changed.Add(b);
                            return b with { EditedText = edit.EditedText };
                        }
                        if (b.Type != "figure" || LessonBlock.Field(b.Payload, "render_type") != "chartjs")
                            throw new AcademicValidationException("Chỉ hỗ trợ chỉnh sửa phiên bản cho khối biểu đồ chartjs.");
                        if (edit.EditedFigureContent != null)
                        {
                            var check = ChartNormalizer.Normalize(edit.EditedFigureContent);
                            if (!check.IsSupported)
                                throw new AcademicValidationException($"Dữ liệu biểu đồ không hợp lệ ({check.ErrorCode}): {check.Message}");
                        }
                        changed.Add(b);
                        return b with { EditedFigureContent = edit.EditedFigureContent };
                    }).ToArray();
                }
            }
            var contentChanged = old.Domain != next.Domain || old.Topic != next.Topic || old.Skill != next.Skill ||
                old.Objective != next.Objective || old.Chapter != next.Chapter || old.Title != next.Title || old.Body != next.Body ||
                old.TaxonomyStatus != next.TaxonomyStatus || !SameSkills(old, next) || !old.Requires.SequenceEqual(next.Requires) ||
                !old.SkillPrerequisiteProposals.SequenceEqual(next.SkillPrerequisiteProposals);
            var taxonomyValuesChanged = old.Domain != next.Domain || old.Topic != next.Topic || old.Skill != next.Skill ||
                !SameSkills(old, next);
            var taxonomyReviewRequested = next.TaxonomyStatus == "APPROVED" &&
                (old.TaxonomyStatus != "APPROVED" || taxonomyValuesChanged);
            if (taxonomyReviewRequested && (!reviewer.HasValue || reviewer == Guid.Empty || !NonEmpty(next.ReviewNote, 1500) ||
                    !NonEmpty(next.Domain, 150) || !NonEmpty(next.Topic, 150) || SkillsForLesson(next).Length == 0))
                throw new AcademicValidationException("Taxonomy cần Domain, Topic, Skill và xác nhận của Quản lý học thuật.");
            var skillPrerequisiteValuesChanged = !old.SkillPrerequisiteProposals.SequenceEqual(next.SkillPrerequisiteProposals);
            var skillPrerequisiteReviewRequested = skillPrerequisiteValuesChanged && next.SkillPrerequisiteProposals.Any(proposal =>
                proposal.Status == "APPROVED" && !old.SkillPrerequisiteProposals.Contains(proposal));
            if (skillPrerequisiteReviewRequested && (!reviewer.HasValue || reviewer == Guid.Empty || !NonEmpty(next.ReviewNote, 1500)))
                throw new AcademicValidationException("Skill prerequisite cần người duyệt và ghi chú xác nhận.");
            var coverageEdit = next.Coverage is { Length: > 0 } && !SameCoverageReview(old.Coverage, next.Coverage);
            if (coverageEdit)
            {
                if (!reviewer.HasValue || reviewer == Guid.Empty || !NonEmpty(next.ReviewNote, 1500) ||
                    contentChanged || changed.Count > 0 || !SameCoverageScope(old.Coverage, next.Coverage))
                    throw new AcademicValidationException("Đánh giá coverage cần người duyệt, ghi chú và cùng phiên bản nội dung.");
                coverageReviewSources.Add(old.SourceId);
                ValidateCoverageReview(next, reviewer.Value, before.Where(row => row.SourceId == old.SourceId));
            }
            var invalidate = contentChanged || changed.Count > 0;
            if (invalidate) invalidatedCoverageSources.Add(old.SourceId);
            var unaffected = changed.Count > 0 && !contentChanged
                ? IndependentCitations(old, changed) : [];
            var updated = old with
            {
                Domain = next.Domain.Trim(),
                Topic = next.Topic.Trim(),
                Skill = next.Skill.Trim(),
                Objective = next.Objective.Trim(),
                Requires = next.Requires,
                Chapter = next.Chapter.Trim(),
                Title = next.Title.Trim(),
                Body = blocks.Length == 0 ? next.Body : LessonBlock.Body(blocks),
                Blocks = blocks,
                ClaimEvidence = ClaimsForReview(old with
                {
                    Body = blocks.Length == 0 ? next.Body : LessonBlock.Body(blocks),
                    Blocks = blocks
                }),
                Resolution = contentChanged || changed.Count > 0 || coverageEdit ? null : old.Resolution,
                Locked = next.Locked,
                SkillProposals = next.SkillProposals,
                TaxonomyStatus = taxonomyReviewRequested ? "APPROVED" : taxonomyValuesChanged ? "PROPOSED" : next.TaxonomyStatus,
                TaxonomyReviewedBy = taxonomyReviewRequested ? reviewer : taxonomyValuesChanged ? null : old.TaxonomyReviewedBy,
                TaxonomyReviewedAt = taxonomyReviewRequested ? DateTime.UtcNow : taxonomyValuesChanged ? null : old.TaxonomyReviewedAt,
                TaxonomyReviewNote = taxonomyReviewRequested ? next.ReviewNote!.Trim() : taxonomyValuesChanged ? null : old.TaxonomyReviewNote,
                SkillPrerequisiteProposals = skillPrerequisiteValuesChanged
                    ? next.SkillPrerequisiteProposals.Select(proposal =>
                    {
                        if (proposal.Status != "APPROVED")
                            return proposal with { Status = "PROPOSED", ReviewedBy = null, ReviewedAt = null, Note = null };
                        if (old.SkillPrerequisiteProposals.Contains(proposal)) return proposal;
                        return proposal with { Status = "APPROVED", ReviewedBy = reviewer, ReviewedAt = DateTime.UtcNow, Note = next.ReviewNote!.Trim() };
                    }).ToArray()
                    : old.SkillPrerequisiteProposals,
                Coverage = invalidate
                    ? ReopenCoverage(old.Coverage)
                    : coverageEdit
                        ? next.Coverage.Select(c => c with
                        {
                            State = "NEEDS_REVIEW",
                            ReviewedBy = reviewer,
                            ReviewedAt = DateTime.UtcNow,
                            ReviewNote = next.ReviewNote!.Trim()
                        }).ToArray()
                        : old.Coverage,
                CitationReviewRequired = old.CitationReviewRequired || invalidate,
                CitationReviews = invalidate
                    ? CitationsForReview(old).Select(c => unaffected.Contains(c.Text) ? c : c with { Status = "UNVERIFIED", Evidence = null, ReviewedBy = null, ReviewedAt = null, Note = null }).ToArray()
                    : old.CitationReviews
            };
            if (reviewer.HasValue && !string.IsNullOrWhiteSpace(next.ReviewNote) && !coverageEdit &&
                !taxonomyReviewRequested && !skillPrerequisiteReviewRequested)
            {
                if (contentChanged || changed.Count > 0 || !NonEmpty(next.ReviewNote, 1500) || BlueprintReviewPolicy.HasQualityBlocker(updated, provenanceV2))
                    throw new AcademicValidationException("Lưu sửa đổi và xử lý lỗi chặn trước khi ghi nhận rà soát.");
                updated = updated with { Resolution = new(reviewer.Value, DateTime.UtcNow, next.ReviewNote.Trim()) };
            }
            return updated;
        }).ToArray();
        if (coverageReviewSources.Overlaps(invalidatedCoverageSources))
            throw new AcademicValidationException("Lưu thay đổi nội dung trước, sau đó rà soát lại coverage của toàn bộ tài liệu.");
        if (invalidatedCoverageSources.Count > 0)
            result = result.Select(row => invalidatedCoverageSources.Contains(row.SourceId)
                ? row with { Coverage = ReopenCoverage(row.Coverage) }
                : row).ToArray();
        result = ReviewRows(result, provenanceV2, deterministicDeduplication);
        Validate(result);
        return result;
    }

    // Old citation records have no block FK. Preserve a review only when every block
    // and citation has a unique, complete mapping within this immutable source.
    private static HashSet<string> IndependentCitations(BlueprintLesson row, List<LessonBlock> changed)
    {
        var citations = CitationsForReview(row);
        if (row.SourceId == Guid.Empty || row.Blocks.DistinctBy(b => b.Id).Count() != row.Blocks.Length ||
            citations.DistinctBy(c => c.Text).Count() != citations.Length) return [];
        var dependencies = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var block in row.Blocks)
        {
            if (block.SourceAnchors.Length == 0) return [];
            foreach (var anchor in block.SourceAnchors)
            {
                var kb = LessonBlock.Field(anchor, "kb_name");
                var source = LessonBlock.Field(anchor, "source_id");
                if (kb != "" && kb != row.Kb || source != "" && source != row.SourceId.ToString()) return [];
                var snippet = LessonBlock.Field(anchor, "snippet");
                var reference = LessonBlock.Field(anchor, "ref");
                if (snippet == "" || reference != "" && reference != snippet ||
                    !dependencies.TryAdd(snippet, block.Id)) return [];
            }
        }
        if (dependencies.Count != citations.Length || citations.Any(c => !dependencies.ContainsKey(c.Text))) return [];
        return dependencies.Where(p => changed.All(b => b.Id != p.Value)).Select(p => p.Key).ToHashSet();
    }

    static BlueprintLesson[] ReviewRows(BlueprintLesson[] rows, bool provenanceV2 = true, bool deterministicDeduplication = true)
    {
        var matrix = rows.GroupBy(r => r.SourceId).ToDictionary(g => g.Key, g =>
        {
            var targets = g.SelectMany(r => r.Coverage)
                .GroupBy(item => (item.PdfPage, item.Label, item.Excerpt))
                .Select(items => items.OrderByDescending(item => item.ReviewedAt ?? DateTime.MinValue).First())
                .ToArray();
            return SourceCoverage.Evaluate(targets, g);
        });
        var reviewed = rows.Select(row =>
        {
            if (row.SchemaVersion == 0) return row;
            var coverage = matrix[row.SourceId];
            var changed = !coverage.Select(x => x.State).SequenceEqual(row.Coverage.Select(x => x.State));
            var updated = row with { Coverage = coverage, Resolution = changed ? null : row.Resolution };
            return updated with { Quality = LessonQuality.Review(updated, provenanceV2) };
        }).ToArray();
        return deterministicDeduplication
            ? DeterministicDuplicateDetector.Annotate(reviewed)
            : reviewed.Select(row => row with { DuplicateCandidates = [] }).ToArray();
    }

    private static bool SameSkills(BlueprintLesson left, BlueprintLesson right) =>
        SkillsForLesson(left).Select(x => $"{x.Name.Trim()}\n{string.Join("\n", x.Objectives.Select(o => o.Trim()))}")
            .SequenceEqual(SkillsForLesson(right).Select(x => $"{x.Name.Trim()}\n{string.Join("\n", x.Objectives.Select(o => o.Trim()))}"), StringComparer.Ordinal);

    private static bool SameCoverageScope(CoverageItem[] left, CoverageItem[] right) =>
        left.Length == right.Length && left.Zip(right).All(pair =>
            pair.First.PdfPage == pair.Second.PdfPage && pair.First.Label == pair.Second.Label && pair.First.Excerpt == pair.Second.Excerpt);

    private static bool SameCoverageReview(CoverageItem[] left, CoverageItem[] right) =>
        SameCoverageScope(left, right) && left.Zip(right).All(pair =>
            pair.First.SourceAlignment == pair.Second.SourceAlignment &&
            pair.First.InstructionalCoverage == pair.Second.InstructionalCoverage &&
            pair.First.AcademicCorrectness == pair.Second.AcademicCorrectness &&
            pair.First.Blocks.SequenceEqual(pair.Second.Blocks, StringComparer.Ordinal));

    private static void ValidateCoverageReview(BlueprintLesson row, Guid reviewer, IEnumerable<BlueprintLesson> sourceRows)
    {
        var availableBlocks = sourceRows.SelectMany(sourceRow => sourceRow.Blocks
            .Select(block => $"{sourceRow.Page}/{block.Id}")).ToHashSet(StringComparer.Ordinal);
        foreach (var item in row.Coverage)
        {
            if (item.SourceAlignment is not ("SUPPORTED" or "CONTRADICTED" or "INSUFFICIENT" or "NOT_VERIFIABLE") ||
                item.InstructionalCoverage is not ("COVERED" or "NOT_COVERED" or "NOT_VERIFIABLE") ||
                item.AcademicCorrectness is not ("CORRECT" or "INCORRECT" or "NOT_VERIFIABLE") ||
                item.Blocks.Any(blockId => !availableBlocks.Contains(blockId)) ||
                item.SourceAlignment == "SUPPORTED" && item.Blocks.Length == 0)
                throw new AcademicValidationException("Đánh giá coverage cần trạng thái hợp lệ và block evidence thuộc đúng bài.");
        }
    }

    private static CoverageItem[] ReopenCoverage(CoverageItem[] coverage) => coverage.Select(item => item with
    {
        State = "NEEDS_REVIEW",
        SourceAlignment = "UNASSESSED",
        InstructionalCoverage = "UNASSESSED",
        AcademicCorrectness = "UNASSESSED",
        ReviewedBy = null,
        ReviewedAt = null,
        ReviewNote = null
    }).ToArray();

    public static BlueprintLesson SelectTargetProposal(BlueprintLesson target, IReadOnlyCollection<BlueprintLesson> candidates)
    {
        var matches = candidates.Where(candidate => candidate.SourceId == target.SourceId &&
            candidate.Title.Equals(target.Title, StringComparison.OrdinalIgnoreCase) &&
            candidate.Chapter.Equals(target.Chapter, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new AcademicValidationException("Không xác định duy nhất bài được yêu cầu chỉnh sửa. Không thay thế nội dung.");
        return matches[0];
    }

    public static async Task<StagedSourceManifest> Source(SourceStagingService staging, Guid id, Guid actor, CancellationToken ct)
    {
        var m = await staging.GetAsync(id, ct);
        if (m is null || m.UploadedBy != actor || m.LearningMaterialId != null || m.Status != "INDEXED" ||
            !m.UpstreamUploadConfirmed || m.KnowledgeBaseName != $"tpai-{id:N}")
            throw new AcademicValidationException("Nguồn chưa lập chỉ mục độc lập, đã liên kết hoặc thuộc quản lý khác.");
        await VerifyFile(staging, m, m.Sha256, ct);
        return m;
    }

    public static async Task VerifyFile(SourceStagingService staging, StagedSourceManifest m, string hash, CancellationToken ct)
    {
        await using var file = File.OpenRead(staging.GetStoredFilePath(m));
        if (!Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            throw new AcademicValidationException("Tệp đã thay đổi sau khi lập chỉ mục.");
    }

    private static string Field(JsonElement el, string name) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    /// <summary>Chặn nạp sách DeepTutor đã bị cổng học thuật phía DeepTutor khóa.</summary>
    public static void RequireBookGateNotBlocked(JsonElement bookPayload)
    {
        if (bookPayload.ValueKind != JsonValueKind.Object ||
            !bookPayload.TryGetProperty("metadata", out var metadata) ||
            metadata.ValueKind != JsonValueKind.Object)
            return;
        var blocker = metadata.TryGetProperty("academic_blockers", out var codes) &&
            codes.ValueKind == JsonValueKind.Array && codes.GetArrayLength() > 0 &&
            codes[0].ValueKind == JsonValueKind.String ? codes[0].GetString() : null;
        BlueprintPublicationPolicy.RequireBookGateNotBlocked(
            Field(metadata, "academic_status"), Field(metadata, "academic_gate"), blocker);
    }

    private static async Task RequireFinalBookGateAsync(IAcademicContentGenerationPort ai, string book, CancellationToken ct,
        bool recheck = false)
    {
        JsonElement? snapshot;
        try
        {
            if (recheck)
                await ai.RecheckAcademicGateAsync(book, ct);
            snapshot = await ai.GetBookAsync(book, ct);
        }
        catch (Exception ex) when (ex is not AcademicValidationException and not DeepTutorContractException
            and not DeepTutorConfigurationException and not OperationCanceledException)
        {
            throw new DeepTutorPageFailureException(
                $"Không đọc được trạng thái học thuật của sách DeepTutor {book}. Thử lại sau khi dịch vụ phục hồi.", true);
        }
        if (!snapshot.HasValue)
            throw new DeepTutorPageFailureException(
                $"Không đọc được trạng thái học thuật của sách DeepTutor {book}. Thử lại sau khi dịch vụ phục hồi.", true);
        RequireBookGateNotBlocked(DeepTutorContractNormalizer.NormalizeBook(snapshot.Value).Payload);
    }

    private static bool IsSpineAlreadyConfirmedUpstream(DeepTutorSpineContract spine, JsonElement bookPayload)
    {
        var substantive = spine.Chapters.Where(c => c.ContentType != "overview").ToArray();
        if (substantive.Length == 0 || substantive.Any(c => c.PageIds.Length == 0)) return false;
        var status = Field(bookPayload, "status");
        if (status == "compiling") return true;
        return status == "ready"
            && bookPayload.TryGetProperty("metadata", out var metadata)
            && metadata.ValueKind == JsonValueKind.Object
            && metadata.TryGetProperty("lazy_compile", out _);
    }
    private static DeepTutorFieldState ParseFieldState(string value) =>
        Enum.TryParse<DeepTutorFieldState>(value, ignoreCase: true, out var state) ? state : DeepTutorFieldState.Missing;
    private static Guid StablePageId(Guid jobId, string pageId) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"blueprint-page:{jobId:N}:{pageId}")).AsSpan(0, 16));
    private static BlueprintLesson RefreshContractMetadata(BlueprintLesson existing, BlueprintLesson refreshed)
    {
        var objectives = refreshed.OriginalTaxonomy?.Objectives ?? [];
        var objective = string.IsNullOrWhiteSpace(existing.Objective) ? string.Join("\n", objectives) : existing.Objective;
        var issues = (refreshed.ContractIssues ?? []).ToList();
        var existingObjectives = existing.Objective.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (existingObjectives.Length > 0 && objectives.Length > 0 &&
            existingObjectives.Any(value => !objectives.Contains(value, StringComparer.Ordinal)) &&
            !issues.Any(issue => issue.Code == "OBJECTIVE_ALIGNMENT_UNRESOLVED"))
            issues.Add(new QualityIssue("OBJECTIVE_ALIGNMENT_UNRESOLVED", "BLOCKER", "lesson",
                "Mục tiêu hiện có không trùng mục tiêu trang DeepTutor vừa trả. Cần Quản lý học thuật đối chiếu."));

        var taxonomyUpdated = existing.TaxonomyStatus == "UNRESOLVED" && refreshed.TaxonomyStatus == "PROPOSED";
        var derivedSkills = (existing.SkillProposals?.Length ?? 0) == 0 && (refreshed.SkillProposals?.Length ?? 0) > 0;
        var oldProvenance = existing.DeepTutorProvenance;
        var newProvenance = refreshed.DeepTutorProvenance;
        return existing with
        {
            Domain = taxonomyUpdated ? refreshed.Domain : existing.Domain,
            Topic = taxonomyUpdated ? refreshed.Topic : existing.Topic,
            Skill = taxonomyUpdated || derivedSkills ? refreshed.Skill : existing.Skill,
            Objective = objective,
            OriginalTaxonomy = existing.TaxonomyStatus == "APPROVED" ? existing.OriginalTaxonomy : refreshed.OriginalTaxonomy,
            SkillProposals = taxonomyUpdated || derivedSkills ? refreshed.SkillProposals : existing.SkillProposals,
            TaxonomyStatus = taxonomyUpdated ? "PROPOSED" : existing.TaxonomyStatus,
            TaxonomyReviewedBy = taxonomyUpdated ? null : existing.TaxonomyReviewedBy,
            TaxonomyReviewedAt = taxonomyUpdated ? null : existing.TaxonomyReviewedAt,
            TaxonomyReviewNote = taxonomyUpdated ? null : existing.TaxonomyReviewNote,
            ContractIssues = issues.ToArray(),
            DeepTutorProvenance = newProvenance is null ? oldProvenance : newProvenance with
            {
                ContentSpineResponseSha256 = oldProvenance?.ContentSpineResponseSha256 is { Length: > 0 } contentSpine
                    ? contentSpine : oldProvenance?.SpineResponseSha256 ?? "",
                ContentPageResponseSha256 = oldProvenance?.ContentPageResponseSha256 is { Length: > 0 } contentPage
                    ? contentPage : oldProvenance?.PageResponseSha256 ?? ""
            },
            Quality = null
        };
    }
    private static string[] Strings(JsonElement el, string name) =>
        el.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array &&
        list.EnumerateArray().All(x => x.ValueKind == JsonValueKind.String) ? list.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];
    private static BlueprintSkillProposal[] SkillProposals(JsonElement page, JsonElement taxonomy)
    {
        var container = taxonomy.TryGetProperty("skills", out var list) ? list : page.TryGetProperty("skills", out var direct) ? direct : default;
        if (container.ValueKind != JsonValueKind.Array) return [];
        return container.EnumerateArray().Select(skill => new BlueprintSkillProposal(
            Field(skill, "name"), Strings(skill, "objectives").Length > 0 ? Strings(skill, "objectives") :
                Field(skill, "objective") is { Length: > 0 } objective ? [objective] : [])).ToArray();
    }
    private static IEnumerable<JsonElement> ArrayItems(JsonElement element, string key) =>
        element.TryGetProperty(key, out var values) && values.ValueKind == JsonValueKind.Array ? values.EnumerateArray() : [];

    private static BlueprintTaxonomyProposal PageTaxonomy(JsonElement page, JsonElement chapter, string subject, string kb, JsonElement spineStructure)
    {
        _ = subject; // Không dùng môn học để tự gán Domain.
        var chapterContract = DeepTutorContractNormalizer.NormalizeChapter(chapter);
        var contract = DeepTutorContractNormalizer.NormalizePage(page, chapterContract,
            Field(page, "id"), Field(page, "book_id"), kb, chapter);
        var issues = contract.Taxonomy.Resolved
            ? contract.Issues.Where(issue => issue.Code != "TAXONOMY_UNRESOLVED").ToArray()
            : contract.Issues;
        // Taxonomy may be chapter-scoped; user-authored sections inherit it. Keep
        // covers-derived skills as a compatibility fallback and merge duplicates.
        var explicitSkills = contract.Taxonomy.Skills.Select(skill =>
            new BlueprintSkillProposal(skill.Name, skill.Objectives)).ToArray();
        var spineSkills = DeepTutorContractNormalizer.SkillsFromSpineCovers(chapter, spineStructure)
            .Select(skill => new BlueprintSkillProposal(skill.Name, skill.Objectives, "SPINE_COVERS")).ToArray();
        var mergedSkills = explicitSkills.Concat(spineSkills)
            .GroupBy(skill => skill.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => new BlueprintSkillProposal(group.First().Name,
                group.SelectMany(skill => skill.Objectives).Where(text => !string.IsNullOrWhiteSpace(text))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                string.Join("+", group.SelectMany(skill => skill.Provenance.Split('+', StringSplitOptions.RemoveEmptyEntries))
                    .Distinct(StringComparer.Ordinal))))
            .ToArray();
        var skills = mergedSkills;
        return new BlueprintTaxonomyProposal(contract.Taxonomy.Domain, contract.Taxonomy.Topic,
            skills,
            contract.LearningObjectives.Values.Select(objective => objective.Text).ToArray())
        {
            ResolutionStatus = contract.Taxonomy.Resolved ? "PROPOSED" : "UNRESOLVED",
            Evidence = contract.SourceAnchors.Where(anchor => Field(anchor, "kind") == "kb" && Field(anchor, "kb_name") == kb)
                .Select(anchor => Field(anchor, "snippet")).Where(text => !string.IsNullOrWhiteSpace(text))
                .Distinct(StringComparer.Ordinal).ToArray(),
            ValidationIssues = issues,
            ContractVersion = contract.ContractVersion,
            PageResponseSha256 = contract.ResponseSha256,
            SuggestedObjectives = contract.ObjectiveSuggestions,
            ValidationDiagnostics = issues.Select(issue => $"{issue.Code}: {issue.Message}")
                .Concat([
                    $"CHAPTER_OBJECTIVES={chapterContract.LearningObjectives.State}",
                    $"PAGE_OBJECTIVES={contract.LearningObjectives.State}",
                    $"CHAPTER_ANCHORS={contract.ChapterSourceAnchors.State}",
                    $"PAGE_ANCHORS={contract.PageSourceAnchors.State}",
                    $"BLOCK_ANCHORS={contract.BlockSourceAnchorsState}"
                ]).ToArray(),
            SkillRelations = ParseSkillRelations(page),
            ChapterObjectivesState = chapterContract.LearningObjectives.State.ToString(),
            PageObjectivesState = contract.LearningObjectives.State.ToString(),
            ChapterAnchorsState = contract.ChapterSourceAnchors.State.ToString(),
            PageAnchorsState = contract.PageSourceAnchors.State.ToString(),
            BlockAnchorsState = contract.BlockSourceAnchorsState.ToString()
        };
    }

    /// <summary>
    /// Reads concept-map edges from upstream DeepTutor without coercing ambiguous relation types into
    /// prerequisites. Unknown/extends/related/applies relations stay non-prerequisite proposals for review.
    /// </summary>
    public static BlueprintSkillRelation[] ParseSkillRelations(JsonElement page)
    {
        var edges = new List<JsonElement>();
        foreach (var containerName in new[] { "concept_map", "knowledge_map", "knowledge_graph" })
        {
            if (!page.TryGetProperty(containerName, out var container) || container.ValueKind != JsonValueKind.Object) continue;
            foreach (var key in new[] { "edges", "relations", "concept_edges" })
                edges.AddRange(ArrayItems(container, key));
        }
        foreach (var key in new[] { "concept_edges", "edges", "skill_relations" })
            edges.AddRange(ArrayItems(page, key));
        var result = new List<BlueprintSkillRelation>();
        foreach (var edge in edges)
        {
            if (edge.ValueKind != JsonValueKind.Object) continue;
            var source = Field(edge, "src");
            if (source.Length == 0) source = Field(edge, "source");
            var target = Field(edge, "dst");
            if (target.Length == 0) target = Field(edge, "target");
            if (source.Length == 0 || target.Length == 0) continue;
            var relation = Field(edge, "relation");
            if (relation.Length == 0) relation = Field(edge, "type");
            var normalized = BlueprintSkillPrerequisiteResolver.NormalizeRelationType(relation);
            var evidence = Field(edge, "evidence");
            if (evidence.Length == 0) evidence = $"Cạnh concept map gốc: {source} --{relation}--> {target}";
            result.Add(new(source.Trim(), target.Trim(), normalized, evidence));
        }
        return result.GroupBy(item => (item.SourceSkill, item.TargetSkill, item.RelationType)).Select(group => group.First()).ToArray();
    }

    public static BlueprintTaxonomyProposal ParseTaxonomy(JsonElement payload, JsonElement chapter)
    {
        var taxonomy = payload.TryGetProperty("taxonomy", out var nestedTaxonomy) ? nestedTaxonomy : payload;
        var domain = Field(taxonomy, "domain");
        if (domain.Length == 0) domain = Field(taxonomy, "knowledge_domain");
        var topic = Field(taxonomy, "topic");
        if (topic.Length == 0) topic = Field(taxonomy, "knowledge_topic");
        var skills = SkillProposals(payload, taxonomy);
        var objectives = Strings(payload, "learning_objectives");
        if (!NonEmpty(domain, 150) || !NonEmpty(topic, 150) || skills.Length == 0 ||
            skills.Any(skill => !NonEmpty(skill.Name, 200) || skill.Objectives.Length == 0) ||
            objectives.Length == 0 || objectives.Any(objective => !NonEmpty(objective, 1000)))
            throw new AcademicValidationException("DeepTutor chưa trả taxonomy Domain–Topic–Skill có mục tiêu rõ ràng để người duyệt xác nhận.");
        return new(domain.Trim(), topic.Trim(), skills, objectives);
    }

    public static void ValidatePageIdentity(JsonElement payload, string pageId, string bookId, string chapterId)
    {
        if (Field(payload, "id") != pageId || Field(payload, "book_id") != bookId || Field(payload, "chapter_id") != chapterId)
            throw new AcademicValidationException("Trang không khớp sách hoặc chương DeepTutor.");
    }

    private static bool AuthenticationError(string error) =>
        error.Contains("401") || error.Contains("403") || error.Contains("unauthorized", StringComparison.OrdinalIgnoreCase);

    private static (string Message, bool Retry) PageFailure(JsonElement page)
    {
        var blocks = ArrayItems(page, "blocks").ToArray();
        var pageError = Field(page, "error");
        if (AuthenticationError(pageError)) return ("lỗi xác thực nhà cung cấp", false);
        var messages = new HashSet<string>();
        var retry = true;
        foreach (var block in blocks)
        {
            var failure = block.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                meta.TryGetProperty("failure", out var f) && f.ValueKind == JsonValueKind.Object ? f : default;
            if (Field(block, "status") == "ready" && Field(block, "error") == "" && failure.ValueKind == JsonValueKind.Undefined)
                continue;
            var kind = Field(failure, "kind");
            var error = Field(block, "error") + " " + Field(failure, "message");
            var auth = AuthenticationError(error);
            var transient = kind is "rate_limit" or "timeout" or "provider_error";
            retry &= !auth && transient && (!failure.TryGetProperty("retryable", out var flag) || flag.ValueKind == JsonValueKind.True);
            messages.Add(auth ? "lỗi xác thực nhà cung cấp" : kind switch
            {
                "rate_limit" => "nhà cung cấp giới hạn yêu cầu",
                "timeout" => "nhà cung cấp quá thời gian phản hồi",
                "provider_error" => "lỗi nhà cung cấp",
                _ => "khối nội dung lỗi hoặc chưa hoàn tất"
            });
        }
        if (messages.Count == 0 && (Field(page, "status") != "ready" || blocks.Length == 0 || Field(page, "error") != ""))
        {
            if (pageError.Contains("429")) return ("nhà cung cấp giới hạn yêu cầu", true);
            if (pageError.Contains("timeout", StringComparison.OrdinalIgnoreCase)) return ("nhà cung cấp quá thời gian phản hồi", true);
            return ("nội dung trang thiếu hoặc lỗi", false);
        }
        return (string.Join(", ", messages), retry);
    }

    private static async Task<JsonElement> ReadyPage(IAcademicContentGenerationPort ai, string book, string page,
        string chapter, bool retry, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(ai.PageTimeout);
        var token = deadline.Token;
        try
        {
            var requested = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var json = await ai.GetPageAsync(book, page, token)
                    ?? throw new AcademicValidationException($"Không tìm thấy trang DeepTutor {page}.");
                var payload = DeepTutorContractNormalizer.UnwrapPage(json);
                ValidatePageIdentity(payload, page, book, chapter);
                var status = Field(payload, "status");
                var failed = status is "partial" or "error";
                if (status == "ready" || failed)
                {
                    var issue = PageFailure(payload);
                    if (issue.Message == "")
                    {
                        // Trang sẵn sàng kỹ thuật vẫn phải qua cổng học thuật của sách.
                        JsonElement? bookSnapshot;
                        try
                        {
                            bookSnapshot = await ai.GetBookAsync(book, token);
                        }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception ex) when (ex is not AcademicValidationException)
                        {
                            throw new DeepTutorPageFailureException(
                                $"Không đọc được trạng thái học thuật của sách DeepTutor {book}. Thử lại sau khi dịch vụ phục hồi.", true);
                        }
                        if (bookSnapshot.HasValue)
                            RequireBookGateNotBlocked(DeepTutorContractNormalizer.NormalizeBook(bookSnapshot.Value).Payload);
                        return json;
                    }
                    if (!failed || !retry || requested || !issue.Retry)
                        throw new DeepTutorPageFailureException($"Trang {page}: {issue.Message}. " +
                            (failed && issue.Retry ? "Thử lại sau khi dịch vụ phục hồi." : "Kiểm tra trang trong DeepTutor."), issue.Retry);
                }
                else if (status is not ("planning" or "generating" or "pending"))
                    throw new AcademicValidationException($"Trạng thái trang {page} không hợp lệ.");

                // Tôn trọng tiến trình của sách, không gửi compile trùng hoặc bỏ qua trạng thái tạm dừng.
                var snapshot = await ai.GetBookAsync(book, token)
                    ?? throw new AcademicValidationException("Không đọc được trạng thái sách DeepTutor.");
                var bookContract = DeepTutorContractNormalizer.NormalizeBook(snapshot);
                if (bookContract.Id.Length > 0 && bookContract.Id != book)
                    throw new AcademicValidationException("Trạng thái DeepTutor không khớp sách hiện tại.");
                var info = bookContract.Payload;
                RequireBookGateNotBlocked(info);
                var state = Field(info, "status");
                snapshot.TryGetProperty("generation", out var progress);
                if (state is "paused" or "error" or "archived" || Field(progress, "pause_reason") != "")
                    throw new AcademicValidationException("Sách đã dừng. Kiểm tra lý do và tiếp tục trong DeepTutor trước khi thử lại.");
                var idle = state is "ready" or "spine_ready" ||
                    (state == "compiling" && progress.ValueKind == JsonValueKind.Object &&
                    progress.TryGetProperty("working", out var working) && working.ValueKind == JsonValueKind.False);
                var interrupted = progress.ValueKind == JsonValueKind.Object &&
                    progress.TryGetProperty("interrupted", out var stopped) && stopped.ValueKind == JsonValueKind.True;
                if (!requested && idle && (status == "pending" || failed || (retry && interrupted)))
                {
                    requested = true;
                    await ai.CompilePageAsync(book, page, token);
                    continue; // Re-read persisted state, including block errors.
                }
                await Task.Delay(TimeSpan.FromSeconds(2), token);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DeepTutorPageFailureException($"Quá thời gian chờ trang {page}. Thử lại để tiếp tục sách hiện tại.", true);
        }
    }

    public static async Task<BlueprintLesson[]> Generate(FlowRow flow, BlueprintLesson[] previous, BlueprintEdit change,
        SourceStagingService staging, IAcademicSourceIngestionPort ingestion, IAcademicContentGenerationPort ai, CancellationToken ct,
        AcademicAutoValidator? validator = null)
    {
        var target = previous.FirstOrDefault(x => x.Id == change.Target);
        if (change.Target != null && (target == null || target.Locked || !NonEmpty(change.Feedback, 2000)))
            throw new AcademicValidationException("Chọn bài chưa khóa và nhập yêu cầu chỉnh sửa.");
        var mode = (change.GenerationMode ?? "AUTO").Trim().ToUpperInvariant();
        if (mode is not ("AUTO" or "RETRY_TRANSIENT" or "RESUME_CHECKPOINT" or "REPAIR_METADATA" or "REGENERATE_NEW_VERSION"))
            throw new AcademicValidationException("Hành động khôi phục không được hỗ trợ.");
        if (mode == "REGENERATE_NEW_VERSION" && string.IsNullOrWhiteSpace(change.GenerationRequestId))
            throw new AcademicValidationException("Tạo phiên bản mới cần mã yêu cầu idempotent.");
        if (change.GenerationJobId.HasValue && mode != "REPAIR_METADATA")
            throw new AcademicValidationException("Mã tác vụ gốc chỉ dùng khi rà lại metadata.");
        if (target == null && mode != "REPAIR_METADATA" && previous.Any(x => x.SourceId == change.SourceId))
            throw new AcademicValidationException("Nguồn này đã có trong bản thiết kế.");
        var m = await Source(staging, target?.SourceId ?? change.SourceId, flow.OwnerId, ct);
        if (m.FlowId != flow.Id) throw new AcademicValidationException("Nguồn không thuộc hồ sơ.");
        var math = flow.Grade == 9 && flow.Subject.Contains("Toán", StringComparison.OrdinalIgnoreCase);
        var prompt = $"Soạn bài môn {flow.Subject} lớp {flow.Grade} bằng tiếng Việt. Bám sát từng mục tiêu, ví dụ và bài tập gốc, kèm lời giải, đơn vị và kiểm tra đáp án. " +
            "Mỗi khối cần đoạn trích nguyên văn và KB đúng. Không đoán số trang PDF hay quy chế tuyển sinh. Đánh dấu ví dụ bổ sung AI_ENRICHMENT. " +
            "Trong spine, mỗi chương và mỗi trang phải có learning_objectives là mảng các mục tiêu đo lường được, có căn cứ trực tiếp trong KB đã chọn; mục tiêu trang phải trùng nguyên văn một mục tiêu chương. " +
            "Gắn source_anchors với kb_name đúng và snippet trích từ nguồn. Không để trống mục tiêu khi tài liệu có căn cứ; nếu không đủ căn cứ, không tự suy đoán. " +
            "Tách mạch kiến thức, chủ đề và kỹ năng đo được của học sinh. Không đưa yêu cầu vận hành hoặc metadata vào mục tiêu. Dùng LaTeX chuẩn, hình ở khối figure riêng.";
        if (math) prompt += " Toán 9: giữ đúng điều kiện, thay nghiệm vào từng phương trình, kiểm tra bảng giá trị, biệt thức và hệ thức Vi-ét nếu có trong tài liệu.";
        if (target?.Resolution != null || target != null && CitationsForReview(target).Any(c => c.Status != "UNVERIFIED"))
            throw new AcademicValidationException("Bài đã rà soát. Hãy sửa thủ công từng khối để giữ phần đã xác nhận.");
        if (target != null) prompt += " Các lỗi cần sửa: " + string.Join(", ", LessonQuality.Review(target).Issues.Select(i => i.BlockId + "/" + i.Code).Take(12));
        if (target != null) prompt += $" Chỉ viết lại đúng bài {target.Title} trong chương {target.Chapter}, thuộc trang nguồn {target.Page}. Giữ nguyên tiêu đề và chương. Nội dung hiện tại: {target.Body[..Math.Min(4000, target.Body.Length)]}. Yêu cầu: {change.Feedback}";
        var keyInput = $"{flow.Revision}/{target?.Id}/{m.Id}/{prompt}";
        if (mode == "REGENERATE_NEW_VERSION") keyInput += $"/new-version/{change.GenerationRequestId}";
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(keyInput)));
        GenerationJobManifest? job = null;
        if (mode == "REPAIR_METADATA")
        {
            Guid[] priorJobIds = change.GenerationJobId.HasValue
                ? [change.GenerationJobId.Value]
                : previous.Where(row => row.SourceId == m.Id && row.GenerationJobId.HasValue)
                    .Select(row => row.GenerationJobId!.Value).Distinct().ToArray();
            if (priorJobIds.Length != 1)
                throw new AcademicValidationException("Không xác định duy nhất tác vụ DeepTutor cần rà lại metadata.");
            job = await staging.GetJobAsync(priorJobIds[0], ct);
            if (job is null)
                throw new AcademicValidationException("Không tìm thấy tác vụ DeepTutor gốc để rà lại metadata.");
        }
        job ??= await staging.CreateJobAsync(flow.Id, flow.OwnerId, key, ct, blueprint: true);
        if (job.CurriculumVersionId != flow.Id || job.Blueprint != true || job.CreatedBy != flow.OwnerId ||
            (job.KnowledgeBaseName != null && job.KnowledgeBaseName != m.KnowledgeBaseName))
            throw new AcademicValidationException("Tác vụ không khớp người tạo hoặc nguồn tài liệu.");
        if (job.ExternalBookId != null && job.SourceHash is { Length: > 0 } oldHash && oldHash != m.Sha256)
            throw new AcademicValidationException("Nguồn đã thay đổi so với sách hiện tại. Hãy tạo phiên bản mới để tránh nối nội dung cũ với tài liệu mới.");
        if (mode == "REPAIR_METADATA")
        {
            var existingRows = previous.Where(row => row.SourceId == m.Id).ToArray();
            if (existingRows.Any(row => row.GenerationJobId != job.Id || row.Book != job.ExternalBookId || row.Locked) ||
                existingRows.GroupBy(row => row.Page, StringComparer.Ordinal).Any(group => group.Count() != 1) ||
                existingRows.DistinctBy(row => row.Id).Count() != existingRows.Length)
                throw new AcademicValidationException("Bản nháp hiện tại đã khóa hoặc không khớp generation job cần rà lại metadata.");
        }
        if (mode == "RETRY_TRANSIENT" && (job.Status != "FAILED" || job.LastFailureKind != "TRANSIENT_PROVIDER"))
            throw new AcademicValidationException("Chỉ có thể thử lại lỗi nhà cung cấp tạm thời.");
        if (mode == "RESUME_CHECKPOINT" && !(job.BlueprintPageCheckpoints?.Any(checkpoint =>
                checkpoint.FlowId == flow.Id && checkpoint.CreatedBy == flow.OwnerId &&
                checkpoint.BlueprintRevision == flow.Revision + 1 && checkpoint.SourceHash == m.Sha256 &&
                checkpoint.BookId == job.ExternalBookId) == true))
            throw new AcademicValidationException("Không có checkpoint hợp lệ để tiếp tục.");
        if (mode == "REPAIR_METADATA" && (job.ExternalBookId == null || job.Stage is not ("SPINE_CONFIRMED" or "COMPILING_PAGES" or "CONTENT_RETRIEVED" or "COMPLETED")))
            throw new AcademicValidationException("Không tìm thấy sách đã xác nhận để rà soát metadata.");
        try
        {
            if (target != null && ++job.RepairAttempts > staging.MaxRepairAttempts)
                throw new AcademicValidationException("Đã hết số lần thử sửa. Cần kiểm tra thủ công.");
            var retry = job.Status == "FAILED" && job.Stage == "COMPILING_PAGES" &&
                (job.LastFailureKind == "TRANSIENT_PROVIDER" || string.IsNullOrWhiteSpace(job.LastFailureKind));
            job.BlueprintRevision = flow.Revision + 1;
            job.SourceId = m.Id;
            job.SourceHash = m.Sha256;
            job.Status = "RUNNING"; job.LastError = null; job.LastFailureKind = null; job.LastErrorCode = null; job.LastOperation = null; job.LastHttpStatus = null; job.KnowledgeBaseName = m.KnowledgeBaseName;
            await staging.SaveJobAsync(job, ct);
            if (!(await ingestion.GetKnowledgeHealthAsync(ct)).Healthy || !(await ai.GetBooksHealthAsync(ct)).Healthy)
                throw new AcademicValidationException("DeepTutor chưa sẵn sàng. Kiểm tra dịch vụ rồi thử lại.");
            JsonElement created = default;
            if (job.ExternalBookId == null)
            {
                created = await ai.CreateBookAsync([m.KnowledgeBaseName!], prompt, "vi", ct);
                var id = Field(created, "book_id");
                if (id == "" && created.TryGetProperty("book", out var b)) id = Field(b, "id");
                if (id == "") id = Field(created, "id");
                if (!NonEmpty(id, 256)) throw new AcademicValidationException("DeepTutor thiếu mã sách.");
                job.ExternalBookId = id; job.Stage = "BOOK_CREATED";
                await staging.SaveJobAsync(job, ct);
            }
            var book = job.ExternalBookId;
            if (job.Stage == "BOOK_CREATED")
            {
                if (created.ValueKind == JsonValueKind.Undefined) created = await ai.GetBookAsync(book, ct) ?? default;
                if (!created.TryGetProperty("proposal", out var proposal)) proposal = created.GetProperty("book").GetProperty("proposal");
                await ai.ConfirmProposalAsync(book, proposal, ct);
                job.Stage = "PROPOSAL_CONFIRMED"; await staging.SaveJobAsync(job, ct);
            }
            if (job.Stage == "PROPOSAL_CONFIRMED")
            {
                var proposed = await ai.GetSpineAsync(book, ct) ?? throw new AcademicValidationException("DeepTutor chưa trả đề cương để rà soát.");
                var proposedSpine = DeepTutorContractNormalizer.NormalizeSpine(proposed, book);
                if (staging.StrictContractDiagnostics)
                {
                    DeepTutorContractNormalizer.ValidateProposedSpine(proposedSpine);
                    DeepTutorContractNormalizer.ValidateChapterPrerequisites(proposedSpine);
                }
                var alreadyConfirmedUpstream = proposedSpine.Chapters.Where(c => c.ContentType != "overview").Any()
                    && proposedSpine.Chapters.Where(c => c.ContentType != "overview").All(c => c.PageIds.Length > 0)
                    && (await ai.GetBookAsync(book, ct)) is { } currentBook
                    && IsSpineAlreadyConfirmedUpstream(proposedSpine, DeepTutorContractNormalizer.NormalizeBook(currentBook).Payload);
                if (!alreadyConfirmedUpstream)
                    // API đã ghim chỉ xếp trang chạy nền khi auto_compile=true.
                    await ai.ConfirmSpineAsync(book, proposedSpine.Payload, ct, autoCompile: false);
                job.Stage = "SPINE_CONFIRMED"; await staging.SaveJobAsync(job, ct);
            }
            var spine = await ai.GetSpineAsync(book, ct) ?? throw new AcademicValidationException("Chưa có cấu trúc sách.");
            // The engine inserts a reading guide ahead of the substantive chapters.
            var normalizedSpine = DeepTutorContractNormalizer.NormalizeSpine(spine, book);
            if (staging.StrictContractDiagnostics)
                DeepTutorContractNormalizer.ValidateSpineForConfirmation(normalizedSpine);
            var structure = normalizedSpine.Payload;
            var chapters = structure.GetProperty("chapters").EnumerateArray()
                .Where(ch => Field(ch, "content_type") != "overview").ToArray();
            if (chapters.Length == 0) throw new AcademicValidationException("Chưa có chương học ngoài trang hướng dẫn.");
            var pages = chapters.SelectMany(ch => Strings(ch, "page_ids").Select(page => (ch, page))).ToArray();
            if (pages.Length == 0)
            {
                var snapshot = await ai.GetBookAsync(book, ct) ?? throw new AcademicValidationException("Thiếu trang sách.");
                pages = BookContentExtractor.EnumeratePages(snapshot).Select(p => (chapters.First(c => Field(c, "id") == p.ChapterId), p.PageId)).ToArray();
            }
            if (pages.Length is 0 or > 100) throw new AcademicValidationException("Sách cần từ 1 đến 100 trang bài học.");
            if (target != null && pages.Length > 3)
                throw new AcademicValidationException("Đề xuất sửa vượt ba trang. Hãy thu hẹp yêu cầu cho một bài.");
            var pageIds = pages.Select(x => x.page).ToList();
            if (pageIds.Distinct().Count() != pageIds.Count || (job.PageIds.Count > 0 && !job.PageIds.SequenceEqual(pageIds)))
                throw new AcademicValidationException("Danh sách trang DeepTutor bị trùng hoặc đã thay đổi. Cần rà soát trước khi tiếp tục.");
            // Resolve & validate chapter prerequisites deterministically BEFORE starting expensive page compilation.
            var resolvedPrerequisites = DeepTutorContractNormalizer.ResolveChapterPrerequisites(
                normalizedSpine,
                pages.Select(x => (Field(x.ch, "id"), x.page)).ToArray());
            job.PageIds = pageIds;
            job.Stage = "COMPILING_PAGES";
            job.BlueprintPageCheckpoints ??= [];
            var boundCheckpoints = mode == "REPAIR_METADATA" ? [] :
                job.BlueprintPageCheckpoints.Where(checkpoint => pageIds.Contains(checkpoint.PageId)).ToArray();
            if (boundCheckpoints.Any(checkpoint => checkpoint.FlowId != flow.Id || checkpoint.CreatedBy != flow.OwnerId ||
                    checkpoint.BlueprintRevision != job.BlueprintRevision || checkpoint.SourceId != m.Id ||
                    checkpoint.SourceHash != m.Sha256 || checkpoint.BookId != book ||
                    checkpoint.SpineResponseSha256 != normalizedSpine.ResponseSha256))
                throw new AcademicValidationException("Checkpoint thuộc nguồn, đề cương hoặc phiên bản khác. Hãy tạo phiên bản mới để không nối dữ liệu cũ.");
            if (boundCheckpoints.GroupBy(checkpoint => checkpoint.PageId, StringComparer.Ordinal).Any(group => group.Count() != 1))
                throw new AcademicValidationException("Checkpoint trang bị trùng. Cần rà soát tác vụ trước khi tiếp tục.");
            job.CreatedDraftUnits = mode == "REPAIR_METADATA" ? job.BlueprintPageCheckpoints.Count : boundCheckpoints.Length;
            await staging.SaveJobAsync(job, ct);
            var metadataRows = mode == "REPAIR_METADATA"
                ? previous.Where(row => row.SourceId == m.Id).ToArray()
                : [];
            if (metadataRows.Any(row => row.GenerationJobId != job.Id || row.Book != book || row.Locked) ||
                metadataRows.GroupBy(row => row.Page, StringComparer.Ordinal).Any(group => group.Count() != 1))
                throw new AcademicValidationException("Bản nháp hiện tại đã khóa hoặc không khớp generation job cần rà lại metadata.");
            var metadataRowsByPage = metadataRows.ToDictionary(row => row.Page, StringComparer.Ordinal);
            var ids = pages.ToDictionary(x => x.page, x => metadataRowsByPage.TryGetValue(x.page, out var existing)
                ? existing.Id : StablePageId(job.Id, x.page));
            var pdf = SourceCoverage.Read(staging.GetStoredFilePath(m), ct);
            var targets = pdf.Targets();
            SourceCoverageManifest? sourceManifest = staging.SourceCoverageManifest
                ? SourceCoverageManifest.BuildFromPdf(staging.GetStoredFilePath(m), m.Sha256, ct, m.Id.ToString("D"), book)
                : null;
            var rows = new List<BlueprintLesson>();
            var checkpoints = boundCheckpoints.ToDictionary(checkpoint => checkpoint.PageId, StringComparer.Ordinal);
            foreach (var (ch, page) in pages)
            {
                if (checkpoints.TryGetValue(page, out var checkpoint))
                {
                    var saved = checkpoint.Lesson;
                    if (saved.Id != ids[page] || saved.Page != page || saved.Book != book || saved.SourceId != m.Id ||
                        saved.Hash != m.Sha256 || saved.GenerationJobId != job.Id || saved.ContractIssues is null ||
                        saved.Body.Trim().Length < 150)
                        throw new AcademicValidationException("Checkpoint bài học không khớp tác vụ hiện tại. Cần tạo phiên bản mới.");
                    rows.Add(saved);
                    continue;
                }
                var json = await ReadyPage(ai, book, page, Field(ch, "id"), retry, ct);
                var payload = DeepTutorContractNormalizer.UnwrapPage(json);
                var lesson = BookContentExtractor.ExtractLessons(json).First();
                if (!lesson.Complete || lesson.BodyText.Split('\n').Where(x => !x.TrimStart().StartsWith('#')).Sum(x => x.Length) < 150)
                    throw new AcademicValidationException($"Trang {page} thiếu nội dung hoặc có khối lỗi.");
                var chapter = Field(ch, "title");
                var taxonomy = PageTaxonomy(payload, ch, flow.Subject, m.KnowledgeBaseName!, structure);
                var objective = string.Join("\n", taxonomy.Objectives);
                var requires = resolvedPrerequisites.TryGetValue(Field(ch, "id"), out var targetPages)
                    ? targetPages.Select(targetPage => ids[targetPage]).Distinct().ToArray()
                    : [];
                var anchors = BookContentExtractor.ExtractLessons(ch).First().Citations;
                var citationValues = lesson.Citations.Concat(anchors).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Where(value => value != m.KnowledgeBaseName);
                var citations = citationValues.ToArray();
                // The uploaded file is a document-level reference only; it does
                // not assert any page or entailment for individual claims.
                if (citations.Length == 0) citations = [m.OriginalFileName];
                var citation = string.Join(" • ", citations);
                var skill = taxonomy.Skills.FirstOrDefault()?.Name ?? "";
                var row = new BlueprintLesson(ids[page], taxonomy.Domain, taxonomy.Topic, skill, objective,
                    requires, chapter, lesson.Title, lesson.BodyText, false, m.Id, m.OriginalFileName, m.Sha256, book, page, citation)
                {
                    CitationReviews = citations.Select(text => new BlueprintCitationEvidence(text, "UNVERIFIED", null, null, null, null)).ToArray(),
                    GenerationJobId = job.Id, SchemaVersion = 1, Blocks = lesson.Blocks, Kb = m.KnowledgeBaseName, GradeNineMath = math,
                    SourceAnchors = [.. lesson.SourceAnchors, .. LessonBlock.Anchors(ch)],
                    Matches = pdf.Match(lesson.Blocks, m.KnowledgeBaseName!, staging.MinimumEvidenceLength), Coverage = targets,
                    OriginalTaxonomy = taxonomy, SkillProposals = taxonomy.Skills,
                    TaxonomyStatus = taxonomy.ResolutionStatus,
                    ContractIssues = taxonomy.ValidationIssues.Select(issue =>
                        new QualityIssue(issue.Code, "BLOCKER", "lesson", issue.Message)).ToArray(),
                    ObjectiveSuggestions = taxonomy.SuggestedObjectives,
                    SourceCoverageManifestVersion = sourceManifest?.ManifestVersion ?? "",
                    SourceCoverageManifestHash = sourceManifest?.ManifestHash ?? "",
                    SourceManifest = sourceManifest,
                    DeepTutorProvenance = new DeepTutorPageProvenance(taxonomy.ContractVersion,
                        normalizedSpine.ResponseSha256, taxonomy.PageResponseSha256,
                        normalizedSpine.ResponseSha256, taxonomy.PageResponseSha256)
                    {
                        ProviderName = "DeepTutor",
                        ProviderVersion = taxonomy.ContractVersion,
                        SourceId = m.Id.ToString("D"),
                        BookId = book,
                        PageId = page,
                        ChapterId = Field(ch, "id"),
                        Revision = (job.BlueprintRevision ?? flow.Revision + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ChapterObjectivesState = ParseFieldState(taxonomy.ChapterObjectivesState),
                        PageObjectivesState = ParseFieldState(taxonomy.PageObjectivesState),
                        ChapterAnchorsState = ParseFieldState(taxonomy.ChapterAnchorsState),
                        PageAnchorsState = ParseFieldState(taxonomy.PageAnchorsState),
                        BlockAnchorsState = ParseFieldState(taxonomy.BlockAnchorsState),
                        ValidationDiagnostics = taxonomy.ValidationDiagnostics
                    }
                };
                row = row with { ClaimEvidence = ClaimsForReview(row) };
                if (mode == "REPAIR_METADATA" && metadataRowsByPage.TryGetValue(page, out var existing))
                    row = RefreshContractMetadata(existing, row);
                rows.Add(row);
                await staging.SaveBlueprintPageCheckpointAsync(job,
                    new BlueprintPageCheckpoint(flow.Id, flow.OwnerId, page, book, normalizedSpine.ResponseSha256,
                        m.Id, m.Sha256, job.BlueprintRevision ?? flow.Revision + 1, row), ct,
                    allowRevisionAdvance: mode == "REPAIR_METADATA");
            }
            BlueprintLesson[] result;
            if (target == null && mode == "REPAIR_METADATA")
                result = [.. previous.Where(old => old.SourceId != m.Id || old.GenerationJobId != job.Id ||
                    !pages.Any(page => old.Book == book && old.Page == page.page)), .. rows];
            else if (target == null) result = [.. previous, .. rows];
            else
            {
                var proposal = SelectTargetProposal(target, rows);
                var replacement = proposal with
                {
                    Id = target.Id,
                    CitationReviewRequired = true,
                    Domain = target.Domain,
                    Topic = target.Topic,
                    Skill = target.Skill,
                    SkillProposals = target.SkillProposals,
                    TaxonomyStatus = target.TaxonomyStatus,
                    TaxonomyReviewedBy = target.TaxonomyReviewedBy,
                    TaxonomyReviewedAt = target.TaxonomyReviewedAt,
                    TaxonomyReviewNote = target.TaxonomyReviewNote,
                    Objective = target.Objective,
                    Requires = target.Requires,
                    Chapter = target.Chapter,
                    Title = target.Title
                };
                result = previous.Select(lesson => lesson.Id == target.Id ? replacement : lesson).ToArray();
            }
            if (sourceManifest is not null)
            {
                var evaluated = sourceManifest.Evaluate(result.Where(row => row.SourceId == m.Id).ToArray());
                result = result.Select(row => row.SourceId == m.Id
                    ? row with
                    {
                        SourceCoverageManifestVersion = evaluated.ManifestVersion,
                        SourceCoverageManifestHash = evaluated.ManifestHash,
                        SourceManifest = evaluated
                    }
                    : row).ToArray();
            }
            if (validator is not null)
            {
                job.Stage = "VALIDATING_ACADEMIC";
                job.AcademicValidationStatus = "RUNNING";
                await staging.SaveJobAsync(job, ct);
                result = await validator.ValidateAsync(result, ct, ai);
                job.AcademicValidationStatus = result.SelectMany(row => row.AutomaticValidationDiagnostics).Distinct()
                        .Any(BlueprintReviewPolicy.IsTechnicalDiagnostic)
                    ? "TECHNICAL_PENDING" : "ATTEMPTED";
            }
            result = ReviewRows(result, staging.ProvenanceV2, staging.DeterministicDeduplication);
            if (result.Sum(x => CitationsForReview(x).Length) > 500 || result.Any(x => CitationsForReview(x).Any(c => c.Text.Length > 2000)))
                throw new AcademicValidationException("Vượt giới hạn trích dẫn. Hãy chia nhỏ nguồn hoặc rút ngắn đoạn dẫn.");
            Validate(result);
            await RequireFinalBookGateAsync(ai, book, ct, recheck: mode == "REPAIR_METADATA");
            job.CreatedDraftUnits = job.BlueprintPageCheckpoints?.Count ?? rows.Count;
            job.Stage = "CONTENT_RETRIEVED"; job.Status = "COMPLETED"; await staging.SaveJobAsync(job, ct);
            return result;
        }
        catch (Exception ex)
        {
            if (job.AcademicValidationStatus == "RUNNING") job.AcademicValidationStatus = "INTERRUPTED";
            job.Status = ex is DeepTutorConfigurationException ? "BLOCKED" : "FAILED";
            job.LastError = ex switch
            {
                DeepTutorContractException contract => $"[{contract.Code}] {contract.Message}",
                DeepTutorPageFailureException => ex.Message,
                AcademicValidationException => ex.Message,
                OperationCanceledException when ct.IsCancellationRequested => "Đã hủy chờ DeepTutor. Có thể thử lại để tiếp tục.",
                OperationCanceledException => "Quá thời gian chờ DeepTutor. Thử lại để tiếp tục.",
                DeepTutorUpstreamException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden }
                    => "Lỗi xác thực DeepTutor. Kiểm tra tài khoản dịch vụ.",
                DeepTutorUpstreamException { StatusCode: System.Net.HttpStatusCode.TooManyRequests }
                    => "DeepTutor giới hạn yêu cầu. Thử lại sau.",
                DeepTutorUpstreamException upstream when upstream.StatusCode is { } sc
                    => $"DeepTutor lỗi phản hồi (HTTP {(int)sc}{(string.IsNullOrWhiteSpace(upstream.Operation) ? "" : $" · {upstream.Operation}")})."
                       + (sc is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity
                          && !string.IsNullOrWhiteSpace(upstream.SafeDiagnostic)
                           ? $" Chi tiết: {upstream.SafeDiagnostic}"
                           : ""),
                DeepTutorUpstreamException
                    => "DeepTutor lỗi phản hồi. Thử lại sau.",
                _ => "DeepTutor chưa cung cấp đủ nội dung hợp lệ."
            };
            job.LastErrorCode = ex switch
            {
                DeepTutorContractException contract => contract.Code,
                DeepTutorUpstreamException upstream => upstream.UpstreamCode,
                _ => null
            };
            job.LastOperation = ex switch
            {
                DeepTutorUpstreamException upstream when !string.IsNullOrWhiteSpace(upstream.Operation) => upstream.Operation,
                _ => job.Stage
            };
            job.LastHttpStatus = ex is DeepTutorUpstreamException { StatusCode: { } statusCode } ? (int)statusCode : null;
            job.LastFailureKind = ex switch
            {
                DeepTutorConfigurationException => "CONFIGURATION",
                DeepTutorPageFailureException { Retryable: true } => "TRANSIENT_PROVIDER",
                DeepTutorUpstreamException { StatusCode: System.Net.HttpStatusCode.TooManyRequests or
                    System.Net.HttpStatusCode.ServiceUnavailable or System.Net.HttpStatusCode.BadGateway or
                    System.Net.HttpStatusCode.GatewayTimeout } => "TRANSIENT_PROVIDER",
                OperationCanceledException => "TRANSIENT_PROVIDER",
                AcademicValidationException or DeepTutorContractException => "ACADEMIC_VALIDATION",
                _ => "UNKNOWN"
            };
            await staging.SaveJobAsync(job, CancellationToken.None);
            throw;
        }
    }
}
