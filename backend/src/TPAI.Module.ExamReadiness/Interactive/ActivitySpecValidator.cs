using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Interactive;

public sealed record ActivityValidationIssue(string Code, string Severity, string Path, string Message);

public sealed record ActivityValidationReport(
    string State,
    IReadOnlyList<ActivityValidationIssue> Errors,
    IReadOnlyList<ActivityValidationIssue> Warnings)
{
    public bool IsMechanicallyAcceptable =>
        State is ActivityValidationStates.MechanicallyValid
            or ActivityValidationStates.AcademicallyVerified
            or ActivityValidationStates.RequiresManualReview;
}

/// <summary>
/// Multi-layer security, schema allowlist, and subject-domain semantic validator for ActivitySpec v1.0.
/// Also provides deterministic public-spec stripping so hidden answers never reach Student clients.
/// </summary>
public static partial class ActivitySpecValidator
{
    public const int MaxSpecBytes = 128_000;
    public const int MaxJsonDepth = 12;
    public const int MaxStringLength = 4_000;

    private static readonly HashSet<string> ForbiddenKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "__proto__", "constructor", "prototype", "toString", "valueOf", "hasOwnProperty",
        "onClick", "onLoad", "onError", "onMouseOver", "onFocus", "onChange", "onSubmit",
        "script", "eval", "function", "code", "jsx", "tsx", "html", "srcDoc", "innerHTML",
        "dangerouslySetInnerHTML", "callback", "callbacks", "handler", "plugin", "plugins",
        "customRenderer", "dynamicComponent"
    };

    private static readonly HashSet<string> AllowedLicenses = new(StringComparer.OrdinalIgnoreCase)
    {
        "CC0-1.0-TalentPrep-Vector",
        "CC-BY-4.0",
        "CC-BY-SA-4.0",
        "MIT",
        "OSM-ODbL-Attributed",
        "PUBLIC_DOMAIN",
        "TALENTPREP_OWNED"
    };

    private static readonly HashSet<string> AllowedBiologyDiagrams = new(StringComparer.Ordinal)
    {
        "plant_cell", "animal_cell", "water_cycle", "mitosis_cycle", "human_heart"
    };

    private static readonly HashSet<string> AllowedGeographyMaps = new(StringComparer.Ordinal)
    {
        "vietnam_climate_regions", "vietnam_economic_regions", "asean_overview"
    };

    private static readonly IReadOnlyDictionary<string, HashSet<string>> AllowedConfigKeysByType =
        new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            [ActivityTypeCatalog.QuadraticExplorer] = new(StringComparer.Ordinal)
            {
                "aRange", "bRange", "cRange", "initial", "xDomain", "yDomain",
                "targetPrompt", "predictionPrompt", "predictionTask", "answerKey"
            },
            [ActivityTypeCatalog.SentenceBuilder] = new(StringComparer.Ordinal)
            {
                "prompt", "contextDialogue", "grammarFocus", "tokens", "distractorTokens", "answerKey"
            },
            [ActivityTypeCatalog.TextAnnotation] = new(StringComparer.Ordinal)
            {
                "passageTitle", "author", "sourceCitation", "segments", "literaryDevices",
                "rubricCriteria", "allowOpenReflection", "answerKey"
            },
            [ActivityTypeCatalog.MotionExplorer] = new(StringComparer.Ordinal)
            {
                "scenario", "massRangeKg", "forceRangeN", "timeRangeS", "initialVelocityMs",
                "units", "predictionPrompt", "answerKey"
            },
            [ActivityTypeCatalog.EquationBalancer] = new(StringComparer.Ordinal)
            {
                "equationDisplay", "reactants", "products", "maxCoefficient", "answerKey"
            },
            [ActivityTypeCatalog.AnatomyLabeler] = new(StringComparer.Ordinal)
            {
                "diagramKind", "diagramTitle", "mode", "hotspots", "labelBank", "sequenceSteps", "answerKey"
            },
            [ActivityTypeCatalog.TimelineReconstruction] = new(StringComparer.Ordinal)
            {
                "eraTitle", "events", "initialShuffledIds", "causalPrompt", "causalOptions", "answerKey"
            },
            [ActivityTypeCatalog.MapRegionExplorer] = new(StringComparer.Ordinal)
            {
                "mapId", "tileLicense", "regions", "climateSeries", "comparisonPrompt", "answerKey"
            }
        };

    private static readonly HashSet<string> HiddenAnswerKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "answerKey", "acceptedSentences", "expectedAnnotations", "expectedCoefficients",
        "correctCausalOptionId", "correctOptionId", "orderedEventIds", "orderedTokenIds",
        "mapping", "largestAmplitudeRegionId", "highestRainfallRegionId", "solutionSteps"
    };

    [GeneratedRegex(@"(?i)<\s*(?:script|iframe|object|embed|svg\s+onload|img\s+onerror)\b|javascript\s*:|data\s*:\s*text/html|\beval\s*\(|\bnew\s+Function\s*\(|\bimport\s*\(|\bon[a-z]+\s*=|(?:window|document)\s*\.", RegexOptions.CultureInvariant, 300)]
    private static partial Regex UnsafePayloadRegex();

    public static ActivityValidationReport Validate(InteractiveActivitySpec spec, CanonicalLessonSnapshot? expectedSnapshot = null)
    {
        var errors = new List<ActivityValidationIssue>();
        var warnings = new List<ActivityValidationIssue>();

        void AddError(string code, string path, string message) =>
            errors.Add(new ActivityValidationIssue(code, "BLOCKER", path, message));
        void AddWarning(string code, string path, string message) =>
            warnings.Add(new ActivityValidationIssue(code, "REVIEW", path, message));

        // 1. Version & activityType allowlist
        if (!string.Equals(spec.SchemaVersion, ActivityTypeCatalog.SchemaVersionV1, StringComparison.Ordinal))
            AddError("UNSUPPORTED_SCHEMA_VERSION", "schemaVersion", $"Phiên bản schema '{spec.SchemaVersion}' chưa được hỗ trợ (yêu cầu {ActivityTypeCatalog.SchemaVersionV1}).");

        if (!ActivityTypeCatalog.SupportedTypes.Contains(spec.ActivityType))
        {
            AddError("UNKNOWN_ACTIVITY_TYPE", "activityType", $"Loại hoạt động '{spec.ActivityType}' không thuộc danh mục renderer tĩnh đã kiểm duyệt.");
            return new(ActivityValidationStates.Unsupported, errors, warnings);
        }

        // 2. Identity & snapshot binding
        if (spec.SourceSnapshotId == Guid.Empty || spec.CurriculumVersionId == Guid.Empty || spec.LessonContentId == Guid.Empty)
            AddError("MISSING_PROVENANCE_IDS", "sourceSnapshotId", "Thiếu định danh nguồn SQL (snapshot/curriculum/lesson).");
        if (spec.SkillIds is null || spec.SkillIds.Count == 0 || spec.SkillIds.Any(id => id == Guid.Empty))
            AddError("MISSING_SKILLS", "skillIds", "Hoạt động phải liên kết ít nhất một Skill chuẩn.");
        if (string.IsNullOrWhiteSpace(spec.LessonHash) || spec.LessonHash.Length != 64)
            AddError("INVALID_LESSON_HASH", "lessonHash", "Thiếu mã băm SHA-256 hợp lệ của bài học nguồn.");

        if (expectedSnapshot is not null)
        {
            if (spec.SourceSnapshotId != expectedSnapshot.SnapshotId
                || spec.LessonContentId != expectedSnapshot.LessonContentId
                || spec.CurriculumVersionId != expectedSnapshot.CurriculumVersionId
                || !string.Equals(spec.LessonHash, expectedSnapshot.LessonContentHash, StringComparison.OrdinalIgnoreCase))
            {
                AddError("STALE_OR_MISMATCHED_SNAPSHOT", "lessonHash", "Hoạt động không khớp bản chụp bài học đã phê duyệt.");
            }
            if (expectedSnapshot.RequiresSkillConfirmation)
            {
                AddWarning("SKILL_CONFIRMATION_REQUIRED", "taxonomyConfidence", "Kỹ năng xuất phát từ fallback mục tiêu DeepTutor; cần Quản lý học thuật xác nhận trước khi xuất bản.");
            }
        }

        if (spec.Grade is < 1 or > 12)
            AddError("INVALID_GRADE", "grade", "Khối lớp phải nằm trong 1..12.");
        if (spec.Locale is not ("vi-VN" or "en-US" or "en-GB"))
            AddError("INVALID_LOCALE", "locale", $"Ngôn ngữ '{spec.Locale}' không nằm trong danh sách cho phép.");

        // 3. Size & recursive security walk on full spec + configuration
        var serialized = JsonSerializer.Serialize(spec);
        if (serialized.Length > MaxSpecBytes)
            AddError("SPEC_TOO_LARGE", "$", $"Kích thước ActivitySpec vượt quá giới hạn {MaxSpecBytes} byte.");

        CheckSafeString(spec.Instructions.Title, "instructions.title", AddError);
        CheckSafeString(spec.Instructions.Goal, "instructions.goal", AddError);
        for (var i = 0; i < spec.Instructions.Steps.Count; i++)
            CheckSafeString(spec.Instructions.Steps[i], $"instructions.steps[{i}]", AddError);
        for (var i = 0; i < spec.Instructions.Hints.Count; i++)
            CheckSafeString(spec.Instructions.Hints[i], $"instructions.hints[{i}]", AddError);
        CheckSafeString(spec.Feedback.OnPass, "feedback.onPass", AddError);
        CheckSafeString(spec.Feedback.OnRetry, "feedback.onRetry", AddError);
        CheckSafeString(spec.Accessibility.AriaLabel, "accessibility.ariaLabel", AddError);
        CheckSafeString(spec.Accessibility.KeyboardMode, "accessibility.keyboardMode", AddError);
        CheckSafeString(spec.Accessibility.ScreenReaderSummary, "accessibility.screenReaderSummary", AddError);

        if (!spec.Accessibility.ReducedMotionSafe)
            AddError("ACCESSIBILITY_MOTION", "accessibility.reducedMotionSafe", "Hoạt động phải hỗ trợ chế độ giảm chuyển động (reduced-motion).");

        // 4. Assets & copyright checks
        foreach (var asset in spec.Assets ?? [])
        {
            if (string.IsNullOrWhiteSpace(asset.License) || !AllowedLicenses.Contains(asset.License.Trim()))
                AddError("UNLICENSED_OR_UNSAFE_ASSET", $"assets.{asset.Id}", $"Tài nguyên '{asset.Id}' có giấy phép không được phê duyệt ('{asset.License}').");
            if (!IsAllowedResourceUri(asset.SourceRef))
                AddError("UNLICENSED_OR_UNSAFE_ASSET", $"assets.{asset.Id}.sourceRef", $"Nguồn tài nguyên '{asset.SourceRef}' không thuộc danh sách URI được phép.");
        }

        // 5. Citations presence
        if (spec.ClaimsAndCitations is null || spec.ClaimsAndCitations.Count == 0)
            AddWarning("NO_CITATIONS", "claimsAndCitations", "Hoạt động chưa gắn trích dẫn nguồn; cần đối chiếu trước khi xuất bản.");

        // 6. Configuration object allowlist & deep security walk
        if (spec.Configuration.ValueKind != JsonValueKind.Object)
        {
            AddError("INVALID_CONFIGURATION", "configuration", "Trường configuration phải là đối tượng JSON.");
        }
        else
        {
            var allowedKeys = AllowedConfigKeysByType[spec.ActivityType];
            foreach (var prop in spec.Configuration.EnumerateObject())
            {
                if (ForbiddenKeys.Contains(prop.Name))
                    AddError("FORBIDDEN_KEY", $"configuration.{prop.Name}", $"Phát hiện khóa bị cấm '{prop.Name}'.");
                else if (!allowedKeys.Contains(prop.Name))
                    AddError("UNKNOWN_FIELD", $"configuration.{prop.Name}", $"Trường '{prop.Name}' không nằm trong allowlist của '{spec.ActivityType}'.");
            }
            WalkJsonSecurity(spec.Configuration, "configuration", 0, AddError);
        }

        // 7. Assessment bounds
        if (spec.Assessment.MaxScore <= 0 || spec.Assessment.MaxScore > 1000 || spec.Assessment.PassingScore < 0 || spec.Assessment.PassingScore > spec.Assessment.MaxScore)
            AddError("INVALID_ASSESSMENT_BOUNDS", "assessment", "Thang điểm hoặc ngưỡng đạt không hợp lệ.");

        // 8. Subject-specific domain validators
        if (spec.Configuration.ValueKind == JsonValueKind.Object)
        {
            switch (spec.ActivityType)
            {
                case ActivityTypeCatalog.QuadraticExplorer:
                    ValidateMathQuadratic(spec.Configuration, AddError, AddWarning);
                    break;
                case ActivityTypeCatalog.SentenceBuilder:
                    ValidateEnglishSentence(spec.Configuration, AddError);
                    break;
                case ActivityTypeCatalog.TextAnnotation:
                    ValidateLiteratureAnnotation(spec, AddError, AddWarning);
                    break;
                case ActivityTypeCatalog.MotionExplorer:
                    ValidatePhysicsMotion(spec.Configuration, AddError);
                    break;
                case ActivityTypeCatalog.EquationBalancer:
                    ValidateChemistryBalancer(spec.Configuration, AddError);
                    break;
                case ActivityTypeCatalog.AnatomyLabeler:
                    ValidateBiologyAnatomy(spec.Configuration, AddError);
                    break;
                case ActivityTypeCatalog.TimelineReconstruction:
                    ValidateHistoryTimeline(spec.Configuration, AddError);
                    break;
                case ActivityTypeCatalog.MapRegionExplorer:
                    ValidateGeographyMap(spec.Configuration, AddError);
                    break;
            }
        }

        if (spec.GenerationMetadata.UsedFallbackTemplate)
            AddWarning("FALLBACK_TEMPLATE_USED", "generationMetadata", "Hoạt động được tạo từ mẫu sư phạm dự phòng; bắt buộc Quản lý học thuật kiểm duyệt trước khi xuất bản.");

        if (errors.Count > 0)
            return new(ActivityValidationStates.Blocked, errors, warnings);

        if (warnings.Count > 0)
            return new(ActivityValidationStates.RequiresManualReview, errors, warnings);

        return new(ActivityValidationStates.MechanicallyValid, errors, warnings);
    }

    public static string StripHiddenAnswers(InteractiveActivitySpec spec)
    {
        var node = JsonSerializer.SerializeToNode(spec, new JsonSerializerOptions(JsonSerializerDefaults.Web)) as JsonObject
            ?? throw new InteractiveDomainException("Không thể tuần tự hóa ActivitySpec.", "SERIALIZATION_ERROR");
        StripHiddenNodesRecursive(node);
        return node.ToJsonString();
    }

    private static void StripHiddenNodesRecursive(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var keysToRemove = obj
                .Where(kv => HiddenAnswerKeys.Contains(kv.Key))
                .Select(kv => kv.Key)
                .ToArray();
            foreach (var k in keysToRemove)
                obj.Remove(k);
            foreach (var kv in obj)
                StripHiddenNodesRecursive(kv.Value);
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
                StripHiddenNodesRecursive(item);
        }
    }

    private static void WalkJsonSecurity(JsonElement el, string path, int depth, Action<string, string, string> addError)
    {
        if (depth > MaxJsonDepth)
        {
            addError("MAX_DEPTH_EXCEEDED", path, $"Độ sâu JSON vượt quá giới hạn {MaxJsonDepth}.");
            return;
        }
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in el.EnumerateObject())
                {
                    if (ForbiddenKeys.Contains(prop.Name))
                        addError("FORBIDDEN_KEY", $"{path}.{prop.Name}", $"Phát hiện khóa nguy hiểm/không cho phép '{prop.Name}'.");
                    WalkJsonSecurity(prop.Value, $"{path}.{prop.Name}", depth + 1, addError);
                }
                break;
            case JsonValueKind.Array:
                var idx = 0;
                if (el.GetArrayLength() > 120)
                    addError("ARRAY_TOO_LARGE", path, "Mảng vượt quá giới hạn 120 phần tử.");
                foreach (var item in el.EnumerateArray())
                {
                    WalkJsonSecurity(item, $"{path}[{idx++}]", depth + 1, addError);
                }
                break;
            case JsonValueKind.String:
                CheckSafeString(el.GetString() ?? "", path, addError);
                break;
            case JsonValueKind.Number:
                if (!el.TryGetDouble(out var n) || !double.IsFinite(n) || Math.Abs(n) > 1e9)
                    addError("INVALID_NUMBER", path, "Giá trị số không hữu hạn hoặc vượt ngưỡng cho phép.");
                break;
        }
    }

    private static void CheckSafeString(string value, string path, Action<string, string, string> addError)
    {
        if (value.Length > MaxStringLength)
            addError("STRING_TOO_LONG", path, $"Chuỗi vượt quá giới hạn {MaxStringLength} ký tự.");
        if (UnsafePayloadRegex().IsMatch(value))
            addError("UNSAFE_CONTENT", path, "Phát hiện mã thực thi/HTML/script hoặc event handler không được phép.");
        if (value.Count(c => c == '$') % 2 != 0)
            addError("INVALID_LATEX", path, "Dấu phân cách LaTeX '$' không cân bằng.");
    }

    private static bool IsAllowedResourceUri(string? uriText)
    {
        if (string.IsNullOrWhiteSpace(uriText)) return false;
        if (uriText.StartsWith("asset://tpai/", StringComparison.Ordinal)) return true;
        if (Uri.TryCreate(uriText, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
        {
            // Chỉ cho phép domain mở/học thuật rõ ràng khi có giấy phép chuẩn
            var host = uri.Host.ToLowerInvariant();
            return host is "tile.openstreetmap.org" or "upload.wikimedia.org" or "commons.wikimedia.org";
        }
        return false;
    }

    // ---- 1. Mathematics (quadratic_explorer) ----
    private static void ValidateMathQuadratic(JsonElement cfg, Action<string, string, string> addError, Action<string, string, string> addWarning)
    {
        if (!TryGetObject(cfg, "initial", out var initial)
            || !TryGetDouble(initial, "a", out var a)
            || !TryGetDouble(initial, "b", out var b)
            || !TryGetDouble(initial, "c", out var c))
        {
            addError("MATH_MISSING_COEFFICIENTS", "configuration.initial", "Thiếu hệ số a, b, c ban đầu.");
            return;
        }
        if (Math.Abs(a) < 1e-6 || Math.Abs(a) > 10 || Math.Abs(b) > 50 || Math.Abs(c) > 50)
            addError("MATH_COEFFICIENT_OUT_OF_BOUNDS", "configuration.initial", "Hệ số a phải khác 0 và nằm trong miền sư phạm [-10, 10]; b, c trong [-50, 50].");

        if (!TryGetObject(cfg, "xDomain", out var xDom) || !TryGetDouble(xDom, "min", out var xMin) || !TryGetDouble(xDom, "max", out var xMax) || xMin >= xMax)
        {
            addError("MATH_INVALID_DOMAIN", "configuration.xDomain", "Miền trục hoành xDomain không hợp lệ.");
            return;
        }
        if (!TryGetObject(cfg, "yDomain", out var yDom) || !TryGetDouble(yDom, "min", out var yMin) || !TryGetDouble(yDom, "max", out var yMax) || yMin >= yMax)
        {
            addError("MATH_INVALID_DOMAIN", "configuration.yDomain", "Miền trục tung yDomain không hợp lệ.");
            return;
        }

        if (Math.Abs(a) >= 1e-6)
        {
            var vx = -b / (2.0 * a);
            var vy = a * vx * vx + b * vx + c;
            if (vx < xMin || vx > xMax || vy < yMin || vy > yMax)
                addError("MATH_CROPPED_VERTEX", "configuration.yDomain", $"Đỉnh parabol I({vx:0.##}; {vy:0.##}) bị cắt ra ngoài khung nhìn x∈[{xMin},{xMax}], y∈[{yMin},{yMax}].");

            if (TryGetObject(cfg, "answerKey", out var ak))
            {
                if (TryGetDouble(ak, "vertexX", out var akVx) && Math.Abs(akVx - vx) > 1e-3)
                    addError("MATH_ANSWER_MISMATCH", "configuration.answerKey.vertexX", "Hoành độ đỉnh trong answerKey không khớp công thức -b/(2a).");
                if (TryGetDouble(ak, "vertexY", out var akVy) && Math.Abs(akVy - vy) > 1e-3)
                    addError("MATH_ANSWER_MISMATCH", "configuration.answerKey.vertexY", "Tung độ đỉnh trong answerKey không khớp f(x_I).");
                if (ak.TryGetProperty("opensUp", out var opensUp) && opensUp.ValueKind is JsonValueKind.True or JsonValueKind.False && opensUp.GetBoolean() != (a > 0))
                    addError("MATH_ANSWER_MISMATCH", "configuration.answerKey.opensUp", "Chiều bề lõm opensUp mâu thuẫn với dấu hệ số a.");
                if (TryGetDouble(ak, "sampleX", out var sx) && TryGetDouble(ak, "sampleY", out var sy))
                {
                    var expectedY = a * sx * sx + b * sx + c;
                    if (Math.Abs(expectedY - sy) > 1e-3)
                        addError("MATH_ANSWER_MISMATCH", "configuration.answerKey.sampleY", $"Giá trị mẫu f({sx})={sy} mâu thuẫn công thức ({expectedY:0.###}).");
                }
            }
            else
            {
                addWarning("MATH_MISSING_ANSWER_KEY", "configuration.answerKey", "Thiếu đáp án kiểm chứng toán học.");
            }
        }
    }

    // ---- 2. English (sentence_builder) ----
    private static void ValidateEnglishSentence(JsonElement cfg, Action<string, string, string> addError)
    {
        if (!cfg.TryGetProperty("tokens", out var tokens) || tokens.ValueKind != JsonValueKind.Array || tokens.GetArrayLength() < 2 || tokens.GetArrayLength() > 30)
        {
            addError("ENGLISH_INVALID_TOKENS", "configuration.tokens", "Cần từ 2 đến 30 thẻ từ hợp lệ.");
            return;
        }
        var tokenSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tokenIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var t in tokens.EnumerateArray())
        {
            var id = GetString(t, "id");
            var text = GetString(t, "text");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(text))
            {
                addError("ENGLISH_INVALID_TOKENS", "configuration.tokens", "Mỗi token cần có id và text.");
                return;
            }
            tokenIdMap[id] = text;
            tokenSet.Add(text);
        }

        if (!TryGetObject(cfg, "answerKey", out var ak)
            || !ak.TryGetProperty("acceptedSentences", out var accepted)
            || accepted.ValueKind != JsonValueKind.Array
            || accepted.GetArrayLength() == 0)
        {
            addError("ENGLISH_MISSING_ANSWER", "configuration.answerKey", "Thiếu danh sách câu đúng acceptedSentences.");
            return;
        }

        if (ak.TryGetProperty("orderedTokenIds", out var ordered) && ordered.ValueKind == JsonValueKind.Array)
        {
            var built = new List<string>();
            foreach (var item in ordered.EnumerateArray())
            {
                var tid = item.GetString() ?? "";
                if (!tokenIdMap.TryGetValue(tid, out var word))
                {
                    addError("ENGLISH_TOKEN_MISMATCH", "configuration.answerKey.orderedTokenIds", $"Token '{tid}' trong đáp án không tồn tại trong danh sách tokens.");
                    return;
                }
                built.Add(word);
            }
            var reconstructed = string.Join(" ", built);
            var matchesAny = accepted.EnumerateArray().Any(x => string.Equals(x.GetString()?.Trim(), reconstructed, StringComparison.OrdinalIgnoreCase));
            if (!matchesAny)
                addError("ENGLISH_SENTENCE_MISMATCH", "configuration.answerKey", "Câu ghép từ orderedTokenIds không khớp acceptedSentences.");
        }
    }

    // ---- 3. Vietnamese Literature (text_annotation) ----
    private static void ValidateLiteratureAnnotation(InteractiveActivitySpec spec, Action<string, string, string> addError, Action<string, string, string> addWarning)
    {
        if (!string.Equals(spec.Assessment.GradingMode, "RUBRIC_GUIDED", StringComparison.Ordinal))
        {
            addError("LITERATURE_UNSAFE_AUTO_GRADING", "assessment.gradingMode",
                "Ngữ văn bắt buộc chế độ RUBRIC_GUIDED; cấm tự động chấm điểm bài luận mở bằng một khẳng định AI duy nhất.");
        }

        var cfg = spec.Configuration;
        if (!cfg.TryGetProperty("segments", out var segs) || segs.ValueKind != JsonValueKind.Array || segs.GetArrayLength() < 2)
        {
            addError("LITERATURE_MISSING_SEGMENTS", "configuration.segments", "Cần ít nhất 2 đoạn ngữ liệu để học sinh trích dẫn chứng.");
            return;
        }
        var segIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in segs.EnumerateArray())
        {
            var id = GetString(s, "id");
            var text = GetString(s, "text");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(text))
                addError("LITERATURE_INVALID_SEGMENT", "configuration.segments", "Đoạn ngữ liệu thiếu id hoặc nội dung.");
            else
                segIds.Add(id);
        }

        var deviceIds = new HashSet<string>(StringComparer.Ordinal);
        if (cfg.TryGetProperty("literaryDevices", out var devs) && devs.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in devs.EnumerateArray())
            {
                var id = GetString(d, "id");
                if (!string.IsNullOrWhiteSpace(id)) deviceIds.Add(id);
            }
        }
        if (deviceIds.Count == 0)
            addError("LITERATURE_MISSING_DEVICES", "configuration.literaryDevices", "Thiếu danh mục biện pháp tu từ / yếu tố nghệ thuật.");

        if (!cfg.TryGetProperty("rubricCriteria", out var rubric) || rubric.ValueKind != JsonValueKind.Array || rubric.GetArrayLength() == 0)
            addError("LITERATURE_MISSING_RUBRIC", "configuration.rubricCriteria", "Bắt buộc có tiêu chí rubric minh bạch cho Ngữ văn.");

        if (TryGetObject(cfg, "answerKey", out var ak) && ak.TryGetProperty("expectedAnnotations", out var expected) && expected.ValueKind == JsonValueKind.Array)
        {
            if (expected.GetArrayLength() == 0)
                addWarning("LITERATURE_EMPTY_ANNOTATIONS", "configuration.answerKey.expectedAnnotations", "Chưa có đáp án mẫu cho phần nhận diện biện pháp tu từ.");
            foreach (var ann in expected.EnumerateArray())
            {
                var sid = GetString(ann, "segmentId");
                var did = GetString(ann, "deviceId");
                if (!segIds.Contains(sid) || !deviceIds.Contains(did))
                    addError("LITERATURE_INVALID_ANNOTATION_REF", "configuration.answerKey.expectedAnnotations", "Chú giải mẫu tham chiếu đoạn văn hoặc biện pháp không tồn tại.");
            }
        }
    }

    // ---- 4. Physics (motion_explorer) ----
    private static void ValidatePhysicsMotion(JsonElement cfg, Action<string, string, string> addError)
    {
        if (!TryGetObject(cfg, "massRangeKg", out var mass) || !TryGetDouble(mass, "min", out var mMin) || !TryGetDouble(mass, "max", out var mMax) || !TryGetDouble(mass, "initial", out var mInit)
            || mMin <= 0 || mMin >= mMax || mInit < mMin || mInit > mMax)
        {
            addError("PHYSICS_INVALID_MASS", "configuration.massRangeKg", "Khối lượng phải > 0 và nằm trong miền hợp lệ.");
            return;
        }
        if (!TryGetObject(cfg, "forceRangeN", out var force) || !TryGetDouble(force, "min", out var fMin) || !TryGetDouble(force, "max", out var fMax) || !TryGetDouble(force, "initial", out var fInit)
            || fMin >= fMax || fInit < fMin || fInit > fMax)
        {
            addError("PHYSICS_INVALID_FORCE", "configuration.forceRangeN", "Miền lực kéo không hợp lệ.");
            return;
        }
        if (!TryGetObject(cfg, "timeRangeS", out var time) || !TryGetDouble(time, "min", out var tMin) || !TryGetDouble(time, "max", out var tMax) || !TryGetDouble(time, "initial", out var tInit)
            || tMin < 0 || tMin >= tMax || tInit < tMin || tInit > tMax)
        {
            addError("PHYSICS_INVALID_TIME", "configuration.timeRangeS", "Miền thời gian phải >= 0 và hợp lệ.");
            return;
        }
        if (!TryGetObject(cfg, "units", out var units)
            || GetString(units, "mass") != "kg"
            || GetString(units, "force") != "N"
            || GetString(units, "time") != "s"
            || GetString(units, "velocity") != "m/s"
            || GetString(units, "distance") != "m")
        {
            addError("PHYSICS_INVALID_UNITS", "configuration.units", "Đơn vị Vật lý bắt buộc tuân chuẩn SI (kg, N, s, m/s, m/s^2, m).");
            return;
        }

        var v0 = TryGetDouble(cfg, "initialVelocityMs", out var iv) ? iv : 0.0;
        if (TryGetObject(cfg, "answerKey", out var ak))
        {
            var mTarget = TryGetDouble(ak, "targetMassKg", out var tm) ? tm : mInit;
            var fTarget = TryGetDouble(ak, "targetForceN", out var tf) ? tf : fInit;
            var tTarget = TryGetDouble(ak, "targetTimeS", out var tt) ? tt : tInit;
            if (mTarget <= 0 || tTarget < 0)
            {
                addError("PHYSICS_INVALID_TARGET", "configuration.answerKey", "Thông số mục tiêu khối lượng/thời gian không hợp lệ.");
                return;
            }
            var expectedA = fTarget / mTarget;
            var expectedV = v0 + expectedA * tTarget;
            var expectedS = v0 * tTarget + 0.5 * expectedA * tTarget * tTarget;

            if (TryGetDouble(ak, "acceleration", out var akA) && Math.Abs(akA - expectedA) > 1e-2)
                addError("PHYSICS_EQUATION_MISMATCH", "configuration.answerKey.acceleration", $"Gia tốc đáp án ({akA}) không khớp a = F/m ({expectedA:0.###}).");
            if (TryGetDouble(ak, "finalVelocity", out var akV) && Math.Abs(akV - expectedV) > 1e-2)
                addError("PHYSICS_EQUATION_MISMATCH", "configuration.answerKey.finalVelocity", $"Vận tốc cuối đáp án ({akV}) không khớp v = v0 + at ({expectedV:0.###}).");
            if (TryGetDouble(ak, "distance", out var akS) && Math.Abs(akS - expectedS) > 1e-2)
                addError("PHYSICS_EQUATION_MISMATCH", "configuration.answerKey.distance", $"Quãng đường đáp án ({akS}) không khớp s = v0t + 0.5at² ({expectedS:0.###}).");
        }
    }

    // ---- 5. Chemistry (equation_balancer) ----
    private static void ValidateChemistryBalancer(JsonElement cfg, Action<string, string, string> addError)
    {
        var reactants = ExtractFormulas(cfg, "reactants");
        var products = ExtractFormulas(cfg, "products");
        var maxCoeff = cfg.TryGetProperty("maxCoefficient", out var mc) && mc.TryGetInt32(out var mcv) ? Math.Clamp(mcv, 2, 30) : 20;

        if (reactants.Length == 0 || products.Length == 0)
        {
            addError("CHEMISTRY_INVALID_SPECIES", "configuration", "Phương trình hóa học thiếu chất tham gia hoặc sản phẩm.");
            return;
        }
        if (!TryGetObject(cfg, "answerKey", out var ak) || !ak.TryGetProperty("coefficients", out var coeffArr) || coeffArr.ValueKind != JsonValueKind.Array)
        {
            addError("CHEMISTRY_MISSING_ANSWER", "configuration.answerKey.coefficients", "Thiếu mảng hệ số đáp án.");
            return;
        }
        var coeffs = new List<int>();
        foreach (var item in coeffArr.EnumerateArray())
        {
            if (!item.TryGetInt32(out var v))
            {
                addError("CHEMISTRY_INVALID_COEFFICIENT", "configuration.answerKey.coefficients", "Hệ số cân bằng phải là số nguyên.");
                return;
            }
            coeffs.Add(v);
        }

        var balance = ChemistryFormulaParser.CheckEquationBalance(reactants, products, coeffs, maxCoeff);
        if (!balance.IsBalanced || !balance.IsMinimalRatio)
            addError(balance.ErrorCode ?? "CHEMISTRY_ATOMS_UNBALANCED", "configuration.answerKey.coefficients", balance.Message);
    }

    // ---- 6. Biology (anatomy_labeler) ----
    private static void ValidateBiologyAnatomy(JsonElement cfg, Action<string, string, string> addError)
    {
        var kind = GetString(cfg, "diagramKind");
        if (!AllowedBiologyDiagrams.Contains(kind))
            addError("BIOLOGY_UNSUPPORTED_DIAGRAM", "configuration.diagramKind", $"Sơ đồ sinh học '{kind}' không nằm trong danh mục vector được kiểm duyệt.");

        if (!cfg.TryGetProperty("hotspots", out var hotspots) || hotspots.ValueKind != JsonValueKind.Array || hotspots.GetArrayLength() < 2)
        {
            addError("BIOLOGY_MISSING_HOTSPOTS", "configuration.hotspots", "Cần ít nhất 2 điểm cấu trúc trên sơ đồ.");
            return;
        }
        var hotspotIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var h in hotspots.EnumerateArray())
        {
            var id = GetString(h, "id");
            if (string.IsNullOrWhiteSpace(id) || !hotspotIds.Add(id))
                addError("BIOLOGY_DUPLICATE_HOTSPOT", "configuration.hotspots", "Mã điểm cấu trúc trống hoặc trùng lặp.");
            if (!TryGetDouble(h, "x", out var x) || !TryGetDouble(h, "y", out var y) || x < 0 || x > 100 || y < 0 || y > 100)
                addError("BIOLOGY_HOTSPOT_OUT_OF_BOUNDS", "configuration.hotspots", "Tọa độ điểm cấu trúc phải nằm trong [0, 100].");
        }

        var labelIds = new HashSet<string>(StringComparer.Ordinal);
        if (cfg.TryGetProperty("labelBank", out var bank) && bank.ValueKind == JsonValueKind.Array)
        {
            foreach (var l in bank.EnumerateArray())
            {
                var id = GetString(l, "id");
                if (!string.IsNullOrWhiteSpace(id)) labelIds.Add(id);
            }
        }
        if (labelIds.Count < hotspotIds.Count)
            addError("BIOLOGY_INSUFFICIENT_LABELS", "configuration.labelBank", "Ngân hàng nhãn phải có đủ nhãn cho mọi điểm cấu trúc.");

        if (!TryGetObject(cfg, "answerKey", out var ak) || !TryGetObject(ak, "mapping", out var mapping))
        {
            addError("BIOLOGY_MISSING_ANSWER", "configuration.answerKey.mapping", "Thiếu bảng ánh xạ đáp án hotspot -> nhãn.");
            return;
        }
        foreach (var hid in hotspotIds)
        {
            var expectedLabel = GetString(mapping, hid);
            if (!labelIds.Contains(expectedLabel))
                addError("BIOLOGY_INVALID_MAPPING", $"configuration.answerKey.mapping.{hid}", $"Điểm '{hid}' thiếu nhãn đáp án hợp lệ.");
        }
    }

    // ---- 7. History (timeline_reconstruction) ----
    private static void ValidateHistoryTimeline(JsonElement cfg, Action<string, string, string> addError)
    {
        if (!cfg.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Array || events.GetArrayLength() < 2)
        {
            addError("HISTORY_INSUFFICIENT_EVENTS", "configuration.events", "Dòng thời gian cần tối thiểu 2 sự kiện.");
            return;
        }
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var ev in events.EnumerateArray())
        {
            var id = GetString(ev, "id");
            var title = GetString(ev, "title");
            var citation = GetString(ev, "citation");
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title))
                addError("HISTORY_INVALID_EVENT", "configuration.events", "Sự kiện lịch sử thiếu mã hoặc tiêu đề.");
            if (string.IsNullOrWhiteSpace(citation))
                addError("HISTORY_MISSING_CITATION", $"configuration.events.{id}", "Mỗi sự kiện lịch sử bắt buộc có trích dẫn nguồn (cấm mốc hư cấu không căn cứ).");
            if (!ev.TryGetProperty("year", out var yEl) || !yEl.TryGetInt32(out var year) || year < -5000 || year > 2100)
                addError("HISTORY_INVALID_YEAR", $"configuration.events.{id}", "Năm lịch sử không hợp lệ.");
            else if (!string.IsNullOrWhiteSpace(id))
                byId[id] = year;
        }

        if (TryGetObject(cfg, "answerKey", out var ak) && ak.TryGetProperty("orderedEventIds", out var ord) && ord.ValueKind == JsonValueKind.Array)
        {
            var prevYear = int.MinValue;
            var count = 0;
            foreach (var item in ord.EnumerateArray())
            {
                var id = item.GetString() ?? "";
                if (!byId.TryGetValue(id, out var year))
                {
                    addError("HISTORY_UNKNOWN_EVENT_REF", "configuration.answerKey.orderedEventIds", $"Sự kiện '{id}' không tồn tại.");
                    return;
                }
                if (year < prevYear)
                    addError("HISTORY_CHRONOLOGY_MISMATCH", "configuration.answerKey.orderedEventIds", "Thứ tự đáp án không tăng dần theo năm lịch sử.");
                prevYear = year;
                count++;
            }
            if (count != byId.Count)
                addError("HISTORY_INCOMPLETE_ORDER", "configuration.answerKey.orderedEventIds", "Danh sách đáp án không bao gồm đầy đủ tất cả sự kiện.");
        }
        else
        {
            addError("HISTORY_MISSING_ANSWER", "configuration.answerKey", "Thiếu đáp án thứ tự dòng thời gian.");
        }
    }

    // ---- 8. Geography (map_region_explorer) ----
    private static void ValidateGeographyMap(JsonElement cfg, Action<string, string, string> addError)
    {
        var mapId = GetString(cfg, "mapId");
        var tileLicense = GetString(cfg, "tileLicense");
        if (!AllowedGeographyMaps.Contains(mapId))
            addError("GEOGRAPHY_UNSUPPORTED_MAP", "configuration.mapId", $"Bản đồ '{mapId}' không thuộc danh mục bản đồ được phép.");
        if (!AllowedLicenses.Contains(tileLicense))
            addError("GEOGRAPHY_UNLICENSED_MAP", "configuration.tileLicense", $"Giấy phép nguồn bản đồ '{tileLicense}' không hợp lệ.");

        if (!cfg.TryGetProperty("regions", out var regions) || regions.ValueKind != JsonValueKind.Array || regions.GetArrayLength() < 2)
        {
            addError("GEOGRAPHY_INSUFFICIENT_REGIONS", "configuration.regions", "Cần ít nhất 2 vùng địa lý để đối chiếu.");
            return;
        }
        var regionIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in regions.EnumerateArray())
        {
            var id = GetString(r, "id");
            if (string.IsNullOrWhiteSpace(id) || !regionIds.Add(id))
                addError("GEOGRAPHY_INVALID_REGION", "configuration.regions", "Mã vùng địa lý trống hoặc trùng.");
            if (TryGetDouble(r, "avgTempC", out var t) && (t < -30 || t > 55))
                addError("GEOGRAPHY_TEMP_OUT_OF_RANGE", $"configuration.regions.{id}", "Nhiệt độ trung bình ngoài ngưỡng vật lý [-30, 55]°C.");
            if (TryGetDouble(r, "annualRainfallMm", out var rain) && (rain < 0 || rain > 12000))
                addError("GEOGRAPHY_RAIN_OUT_OF_RANGE", $"configuration.regions.{id}", "Lượng mưa năm ngoài ngưỡng vật lý [0, 12000] mm.");
        }

        if (!TryGetObject(cfg, "answerKey", out var ak))
        {
            addError("GEOGRAPHY_MISSING_ANSWER", "configuration.answerKey", "Thiếu đáp án đối chiếu địa lý.");
            return;
        }
        var ampId = GetString(ak, "largestAmplitudeRegionId");
        var rainId = GetString(ak, "highestRainfallRegionId");
        if (!regionIds.Contains(ampId) || !regionIds.Contains(rainId))
            addError("GEOGRAPHY_INVALID_ANSWER_REGION", "configuration.answerKey", "Đáp án tham chiếu mã vùng không tồn tại.");
    }

    private static string[] ExtractFormulas(JsonElement cfg, string prop)
    {
        if (!cfg.TryGetProperty(prop, out var arr) || arr.ValueKind != JsonValueKind.Array) return [];
        return arr.EnumerateArray().Select(x => GetString(x, "formula")).Where(f => !string.IsNullOrWhiteSpace(f)).ToArray();
    }

    private static bool TryGetObject(JsonElement el, string prop, out JsonElement obj)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out obj) && obj.ValueKind == JsonValueKind.Object)
            return true;
        obj = default;
        return false;
    }

    private static bool TryGetDouble(JsonElement el, string prop, out double value)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out value) && double.IsFinite(value))
            return true;
        value = 0;
        return false;
    }

    private static string GetString(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()!.Trim()
            : "";
}
