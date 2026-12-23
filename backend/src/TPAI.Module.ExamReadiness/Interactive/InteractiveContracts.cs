using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Interactive;

public sealed class InteractiveDomainException(string message, string code = "INTERACTIVE_VALIDATION") : Exception(message)
{
    public string Code { get; } = code;
}

public static class ActivityValidationStates
{
    public const string MechanicallyValid = "MECHANICALLY_VALID";
    public const string AcademicallyVerified = "ACADEMICALLY_VERIFIED";
    public const string Unsupported = "UNSUPPORTED";
    public const string Blocked = "BLOCKED";
    public const string RequiresManualReview = "REQUIRES_MANUAL_REVIEW";
}

public static class ActivityTypeCatalog
{
    public const string SchemaVersionV1 = "1.0";

    public const string QuadraticExplorer = "quadratic_explorer";
    public const string SentenceBuilder = "sentence_builder";
    public const string TextAnnotation = "text_annotation";
    public const string MotionExplorer = "motion_explorer";
    public const string EquationBalancer = "equation_balancer";
    public const string AnatomyLabeler = "anatomy_labeler";
    public const string TimelineReconstruction = "timeline_reconstruction";
    public const string MapRegionExplorer = "map_region_explorer";

    public static readonly IReadOnlySet<string> SupportedTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        QuadraticExplorer,
        SentenceBuilder,
        TextAnnotation,
        MotionExplorer,
        EquationBalancer,
        AnatomyLabeler,
        TimelineReconstruction,
        MapRegionExplorer
    };

    public static readonly IReadOnlyDictionary<string, string> SubjectCodeToDefaultActivity =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["MATH"] = QuadraticExplorer,
            ["ENGLISH"] = SentenceBuilder,
            ["LITERATURE"] = TextAnnotation,
            ["PHYSICS"] = MotionExplorer,
            ["CHEMISTRY"] = EquationBalancer,
            ["BIOLOGY"] = AnatomyLabeler,
            ["HISTORY"] = TimelineReconstruction,
            ["GEOGRAPHY"] = MapRegionExplorer
        };

    public static string NormalizeSubjectCode(string? subjectCode, string? subjectName)
    {
        var code = (subjectCode ?? "").Trim().ToUpperInvariant();
        if (SubjectCodeToDefaultActivity.ContainsKey(code)) return code;

        var combined = $"{code} {(subjectName ?? "").Trim()}".ToLowerInvariant();
        if (combined.Contains("toán") || combined.Contains("toan") || combined.Contains("math")) return "MATH";
        if (combined.Contains("anh") || combined.Contains("english")) return "ENGLISH";
        if (combined.Contains("ngữ văn") || combined.Contains("ngu van") || combined.Contains("văn") || combined.Contains("literature")) return "LITERATURE";
        if (combined.Contains("vật lý") || combined.Contains("vật lí") || combined.Contains("vat ly") || combined.Contains("physics")) return "PHYSICS";
        if (combined.Contains("hóa") || combined.Contains("hoa") || combined.Contains("chemistry")) return "CHEMISTRY";
        if (combined.Contains("sinh") || combined.Contains("biology")) return "BIOLOGY";
        if (combined.Contains("lịch sử") || combined.Contains("lich su") || combined.Contains("sử") || combined.Contains("history")) return "HISTORY";
        if (combined.Contains("địa") || combined.Contains("dia") || combined.Contains("geography")) return "GEOGRAPHY";
        return string.IsNullOrWhiteSpace(code) ? "UNKNOWN" : code;
    }
}

public sealed record CanonicalSkillRef(Guid SkillId, string Code, string Name, string? LearningObjective);

public sealed record CanonicalCitationRef(string Text, string Status, string? Evidence);

public sealed record CanonicalProvenance(
    string? DeepTutorBookId,
    string? PageId,
    Guid? GenerationJobId,
    Guid? SourceMaterialId,
    string SourceFileHash,
    string? KnowledgeBase);

public sealed record ApprovedLessonSqlRecord(
    Guid FlowId,
    int FlowRevision,
    DateTime? FlowApprovedAt,
    DateTime? FlowPublishedAt,
    Guid AcademicOwnerId,
    Guid SchoolId,
    Guid ExamTrackId,
    Guid CurriculumVersionId,
    Guid CurriculumUnitId,
    Guid LessonContentId,
    int LessonVersion,
    string LessonTitle,
    string LessonApprovalStatus,
    string? ContentJson,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    byte Grade,
    Guid? DomainId,
    string DomainName,
    Guid? TopicId,
    string TopicName,
    IReadOnlyList<CanonicalSkillRef> Skills);

public sealed record CanonicalLessonSnapshot(
    Guid SnapshotId,
    Guid FlowId,
    int FlowRevision,
    Guid AcademicOwnerId,
    Guid SchoolId,
    Guid ExamTrackId,
    Guid CurriculumVersionId,
    Guid CurriculumUnitId,
    Guid LessonContentId,
    int LessonVersion,
    string LessonTitle,
    string BodyText,
    Guid SubjectId,
    string SubjectCode,
    string SubjectName,
    byte Grade,
    string Locale,
    Guid? DomainId,
    string DomainName,
    Guid? TopicId,
    string TopicName,
    IReadOnlyList<CanonicalSkillRef> Skills,
    IReadOnlyList<string> LearningObjectives,
    IReadOnlyList<CanonicalCitationRef> Citations,
    CanonicalProvenance Provenance,
    string SourceFileHash,
    string LessonContentHash,
    string TaxonomyConfidence,
    bool RequiresSkillConfirmation,
    DateTime CapturedAtUtc);

public static class CanonicalLessonAdapter
{
    public const string TaxonomyExplicitVerified = "EXPLICIT_VERIFIED";
    public const string TaxonomyObjectiveFallback = "OBJECTIVE_FALLBACK_NEEDS_CONFIRMATION";

    public static CanonicalLessonSnapshot CreateSnapshot(ApprovedLessonSqlRecord record)
    {
        if (record.FlowApprovedAt is null)
            throw new InteractiveDomainException("Chỉ được tạo bản chụp CanonicalLesson từ hồ sơ đã được Quản lý học thuật phê duyệt.", "UNAPPROVED_SOURCE");
        if (record.FlowRevision < 1)
            throw new InteractiveDomainException("Phiên bản hồ sơ không hợp lệ.", "INVALID_REVISION");
        if (record.CurriculumVersionId == Guid.Empty || record.LessonContentId == Guid.Empty || record.CurriculumUnitId == Guid.Empty)
            throw new InteractiveDomainException("Thiếu mã chương trình, đơn vị hoặc bài học trong SQL.", "MISSING_SQL_IDENTITY");
        if (record.SubjectId == Guid.Empty)
            throw new InteractiveDomainException("Thiếu mã môn học chuẩn SQL.", "MISSING_SUBJECT");
        if (record.Skills is null || record.Skills.Count == 0 || record.Skills.Any(s => s.SkillId == Guid.Empty || string.IsNullOrWhiteSpace(s.Name)))
            throw new InteractiveDomainException("Bài học đã duyệt phải có ít nhất một Skill chuẩn trong SQL.", "MISSING_CANONICAL_SKILLS");
        if (string.IsNullOrWhiteSpace(record.ContentJson))
            throw new InteractiveDomainException("Bài học thiếu ContentJson đã lưu trong SQL.", "MISSING_CONTENT_JSON");

        using var doc = ParseJsonStrict(record.ContentJson);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InteractiveDomainException("ContentJson của bài học phải là đối tượng JSON.", "INVALID_CONTENT_JSON");

        var body = GetString(root, "body");
        if (string.IsNullOrWhiteSpace(body))
            throw new InteractiveDomainException("Nội dung bài học trống trong ContentJson.", "EMPTY_LESSON_BODY");

        var provenance = ParseProvenance(root);
        if (string.IsNullOrWhiteSpace(provenance.SourceFileHash))
            throw new InteractiveDomainException("Thiếu mã băm tệp nguồn (sha256) trong provenance của bài học.", "MISSING_PROVENANCE");

        var citations = ParseCitations(root);
        var objectives = ParseObjectives(root, record.Skills);

        // Phát hiện fallback khi DeepTutor gốc chỉ trả mục tiêu làm tên kỹ năng mà không có OriginalTaxonomy tường minh
        var hasExplicitOriginalTaxonomy = root.TryGetProperty("originalTaxonomy", out var origTax)
            && origTax.ValueKind == JsonValueKind.Object
            && origTax.TryGetProperty("skills", out var origSkills)
            && origSkills.ValueKind == JsonValueKind.Array
            && origSkills.GetArrayLength() > 0;

        var skillNamesMatchRawObjectivesOnly = record.Skills.All(s =>
            !string.IsNullOrWhiteSpace(s.LearningObjective)
            && string.Equals(s.Name.Trim(), s.LearningObjective.Trim(), StringComparison.OrdinalIgnoreCase));

        var requiresSkillConfirmation = !hasExplicitOriginalTaxonomy || skillNamesMatchRawObjectivesOnly;
        var taxonomyConfidence = requiresSkillConfirmation ? TaxonomyObjectiveFallback : TaxonomyExplicitVerified;

        var subjectCode = ActivityTypeCatalog.NormalizeSubjectCode(record.SubjectCode, record.SubjectName);
        var locale = subjectCode == "ENGLISH" ? "en-US" : "vi-VN";

        var canonicalForHash = JsonSerializer.Serialize(new
        {
            record.FlowId,
            record.FlowRevision,
            record.CurriculumVersionId,
            record.CurriculumUnitId,
            record.LessonContentId,
            record.LessonVersion,
            title = record.LessonTitle.Trim(),
            body = body.Trim(),
            subjectId = record.SubjectId,
            subjectCode,
            domain = record.DomainName.Trim(),
            topic = record.TopicName.Trim(),
            skills = record.Skills.OrderBy(s => s.SkillId).Select(s => new { s.SkillId, s.Code, s.Name }),
            learningObjectives = objectives,
            citations = citations.Select(c => new { c.Text, c.Status, c.Evidence }),
            provenance
        });
        var lessonHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalForHash))).ToLowerInvariant();

        return new CanonicalLessonSnapshot(
            SnapshotId: Guid.NewGuid(),
            FlowId: record.FlowId,
            FlowRevision: record.FlowRevision,
            AcademicOwnerId: record.AcademicOwnerId,
            SchoolId: record.SchoolId,
            ExamTrackId: record.ExamTrackId,
            CurriculumVersionId: record.CurriculumVersionId,
            CurriculumUnitId: record.CurriculumUnitId,
            LessonContentId: record.LessonContentId,
            LessonVersion: Math.Max(1, record.LessonVersion),
            LessonTitle: record.LessonTitle.Trim(),
            BodyText: body.Trim(),
            SubjectId: record.SubjectId,
            SubjectCode: subjectCode,
            SubjectName: record.SubjectName.Trim(),
            Grade: record.Grade,
            Locale: locale,
            DomainId: record.DomainId,
            DomainName: record.DomainName.Trim(),
            TopicId: record.TopicId,
            TopicName: record.TopicName.Trim(),
            Skills: record.Skills.ToArray(),
            LearningObjectives: objectives,
            Citations: citations,
            Provenance: provenance,
            SourceFileHash: provenance.SourceFileHash,
            LessonContentHash: lessonHash,
            TaxonomyConfidence: taxonomyConfidence,
            RequiresSkillConfirmation: requiresSkillConfirmation,
            CapturedAtUtc: DateTime.UtcNow);
    }

    private static JsonDocument ParseJsonStrict(string json)
    {
        try { return JsonDocument.Parse(json); }
        catch (JsonException)
        {
            throw new InteractiveDomainException("ContentJson của bài học không đúng định dạng JSON.", "INVALID_CONTENT_JSON");
        }
    }

    private static string GetString(JsonElement obj, string prop) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!.Trim()
            : "";

    private static Guid? GetGuid(JsonElement obj, string prop)
    {
        var s = GetString(obj, prop);
        return Guid.TryParse(s, out var g) ? g : null;
    }

    private static CanonicalProvenance ParseProvenance(JsonElement root)
    {
        if (!root.TryGetProperty("provenance", out var prov) || prov.ValueKind != JsonValueKind.Object)
            throw new InteractiveDomainException("Thiếu đối tượng provenance trong bài học đã duyệt.", "MISSING_PROVENANCE");

        return new CanonicalProvenance(
            DeepTutorBookId: NullIfEmpty(GetString(prov, "deepTutorBookId")),
            PageId: NullIfEmpty(GetString(prov, "pageId")),
            GenerationJobId: GetGuid(prov, "generationJobId"),
            SourceMaterialId: GetGuid(prov, "sourceId"),
            SourceFileHash: GetString(prov, "sha256"),
            KnowledgeBase: NullIfEmpty(GetString(root, "kb")));
    }

    private static IReadOnlyList<CanonicalCitationRef> ParseCitations(JsonElement root)
    {
        if (!root.TryGetProperty("citations", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return [];
        var list = new List<CanonicalCitationRef>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var text = GetString(item, "value");
            if (string.IsNullOrWhiteSpace(text)) text = GetString(item, "text");
            if (string.IsNullOrWhiteSpace(text)) continue;
            var status = GetString(item, "status");
            if (string.IsNullOrWhiteSpace(status)) status = "UNVERIFIED";
            var evidence = NullIfEmpty(GetString(item, "evidence"));
            list.Add(new CanonicalCitationRef(text, status, evidence));
        }
        return list;
    }

    private static IReadOnlyList<string> ParseObjectives(JsonElement root, IReadOnlyList<CanonicalSkillRef> skills)
    {
        var set = new List<string>();
        if (root.TryGetProperty("learningObjectives", out var structured))
        {
            if (structured.ValueKind != JsonValueKind.Array)
                throw new InteractiveDomainException("Danh sách learningObjectives không hợp lệ.", "INVALID_LEARNING_OBJECTIVES");
            var skillIds = skills.Select(skill => skill.SkillId).ToHashSet();
            var objectiveIds = new HashSet<Guid>();
            foreach (var item in structured.EnumerateArray())
            {
                var id = GetGuid(item, "id");
                var text = GetString(item, "text");
                if (item.ValueKind != JsonValueKind.Object || id is null || !objectiveIds.Add(id.Value) ||
                    string.IsNullOrWhiteSpace(text) || !item.TryGetProperty("skillIds", out var mappedSkills) ||
                    mappedSkills.ValueKind != JsonValueKind.Array || mappedSkills.GetArrayLength() == 0 ||
                    mappedSkills.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String ||
                        !Guid.TryParse(value.GetString(), out var skillId) || !skillIds.Contains(skillId)))
                    throw new InteractiveDomainException("LearningObjective phải có mã ổn định, nội dung và Skill liên kết.", "INVALID_LEARNING_OBJECTIVE");
                if (!set.Contains(text, StringComparer.OrdinalIgnoreCase)) set.Add(text);
            }
            if (set.Count == 0)
                throw new InteractiveDomainException("Bài học đã duyệt phải có ít nhất một LearningObjective.", "MISSING_LEARNING_OBJECTIVES");
            return set;
        }

        var raw = GetString(root, "objective");
        if (!string.IsNullOrWhiteSpace(raw))
        {
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!set.Contains(line, StringComparer.OrdinalIgnoreCase)) set.Add(line);
        }
        foreach (var s in skills)
        {
            if (string.IsNullOrWhiteSpace(s.LearningObjective)) continue;
            foreach (var line in s.LearningObjective.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (!set.Contains(line, StringComparer.OrdinalIgnoreCase)) set.Add(line);
        }
        return set;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}

public sealed record ActivityInstructions(
    string Title,
    string Goal,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> Hints);

public sealed record ActivityAssessmentSpec(
    decimal MaxScore,
    decimal PassingScore,
    string GradingMode,
    int MaxAttemptsPerSession);

public sealed record ActivityFeedbackSpec(
    string OnPass,
    string OnRetry,
    IReadOnlyList<string> RubricNotes);

public sealed record ActivityAccessibilitySpec(
    string AriaLabel,
    string KeyboardMode,
    bool ReducedMotionSafe,
    string ScreenReaderSummary);

public sealed record ActivityAssetRef(
    string Id,
    string Kind,
    string License,
    string Attribution,
    string SourceRef);

public sealed record ActivityGenerationMetadata(
    string GeneratorVersion,
    string Provider,
    bool UsedFallbackTemplate,
    int PromptTokens,
    int CompletionTokens,
    decimal EstimatedCostUsd,
    DateTime GeneratedAtUtc);

public sealed record InteractiveActivitySpec(
    string SchemaVersion,
    string ActivityType,
    Guid SubjectId,
    string SubjectCode,
    byte Grade,
    string Locale,
    Guid SourceSnapshotId,
    Guid CurriculumVersionId,
    Guid LessonContentId,
    int LessonVersion,
    string LessonHash,
    IReadOnlyList<Guid> SkillIds,
    string TaxonomyConfidence,
    IReadOnlyList<string> LearningObjectives,
    IReadOnlyList<CanonicalCitationRef> ClaimsAndCitations,
    ActivityInstructions Instructions,
    JsonElement Configuration,
    ActivityAssessmentSpec Assessment,
    ActivityFeedbackSpec Feedback,
    ActivityAccessibilitySpec Accessibility,
    IReadOnlyList<ActivityAssetRef> Assets,
    ActivityGenerationMetadata GenerationMetadata,
    string State);

public sealed record ActivityPlanDecision(
    bool Supported,
    string? ActivityType,
    string SubjectCode,
    string ValidationState,
    string Reason,
    IReadOnlyList<string> PedagogicalSignals);

public sealed record InteractiveBuilderOptions
{
    public bool Enabled { get; init; } = true;
    public bool AutoEnqueueOnApproval { get; init; } = true;
    public bool FallbackToDeterministicTemplate { get; init; } = true;
    public string GeneratorVersion { get; init; } = "1.0.0";
    public int MaxConcurrentJobs { get; init; } = 2;
    public int MaxRetryAttempts { get; init; } = 3;
    public int RetryBaseDelayMs { get; init; } = 250;
    public int LeaseDurationSeconds { get; init; } = 120;
    public int MaxPromptTokens { get; init; } = 4000;
    public int MaxCompletionTokens { get; init; } = 3000;
    public decimal MaxCostUsdPerJob { get; init; } = 0.25m;
    public int RateLimitAttemptsPerMinute { get; init; } = 30;
}

public sealed record InteractiveProviderResult(
    bool IsSuccess,
    bool IsTransientFailure,
    InteractiveActivitySpec? Spec,
    string ProviderName,
    int PromptTokens,
    int CompletionTokens,
    decimal EstimatedCostUsd,
    string? ErrorCode,
    string? ErrorMessage)
{
    public static InteractiveProviderResult Succeeded(
        InteractiveActivitySpec spec, string provider, int promptTokens, int completionTokens, decimal costUsd) =>
        new(true, false, spec, provider, promptTokens, completionTokens, costUsd, null, null);

    public static InteractiveProviderResult Unavailable(string message, string code = "PROVIDER_UNAVAILABLE", bool transient = true) =>
        new(false, transient, null, "unavailable", 0, 0, 0m, code, message);
}

public interface IInteractiveSpecProvider
{
    string ProviderName { get; }
    Task<InteractiveProviderResult> GenerateSpecAsync(
        CanonicalLessonSnapshot snapshot,
        ActivityPlanDecision plan,
        InteractiveBuilderOptions options,
        CancellationToken ct);
}
