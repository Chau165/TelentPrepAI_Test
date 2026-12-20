using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Interactive;

public sealed record GradingFeedbackItem(string Code, bool Passed, string Message);

public sealed record InteractiveGradingResult(
    decimal Score,
    decimal MaxScore,
    bool IsPassed,
    string GradingMode,
    string Summary,
    IReadOnlyList<GradingFeedbackItem> FeedbackItems,
    IReadOnlyList<string> RubricGuidance);

/// <summary>
/// Server-side deterministic & rubric-guided grading engine for all 8 school subjects.
/// Never trusts client-computed scores; validates bounds and input payload size before grading.
/// </summary>
public static partial class InteractiveGradingEngine
{
    public const int MaxSubmissionBytes = 32_768;

    [GeneratedRegex(@"(?i)<\s*script|javascript\s*:|on[a-z]+\s*=", RegexOptions.CultureInvariant, 250)]
    private static partial Regex UnsafeSubmissionRegex();

    public static InteractiveGradingResult Grade(InteractiveActivitySpec spec, JsonElement submittedPayload)
    {
        if (submittedPayload.ValueKind != JsonValueKind.Object)
            throw new InteractiveDomainException("Dữ liệu nộp bài phải là đối tượng JSON.", "INVALID_SUBMISSION");

        var raw = submittedPayload.GetRawText();
        if (raw.Length > MaxSubmissionBytes)
            throw new InteractiveDomainException($"Dữ liệu nộp bài vượt quá giới hạn {MaxSubmissionBytes} byte.", "SUBMISSION_TOO_LARGE");
        if (UnsafeSubmissionRegex().IsMatch(raw))
            throw new InteractiveDomainException("Dữ liệu nộp bài chứa nội dung không an toàn.", "UNSAFE_SUBMISSION");

        return spec.ActivityType switch
        {
            ActivityTypeCatalog.QuadraticExplorer => GradeMathQuadratic(spec, submittedPayload),
            ActivityTypeCatalog.SentenceBuilder => GradeEnglishSentence(spec, submittedPayload),
            ActivityTypeCatalog.TextAnnotation => GradeLiteratureAnnotation(spec, submittedPayload),
            ActivityTypeCatalog.MotionExplorer => GradePhysicsMotion(spec, submittedPayload),
            ActivityTypeCatalog.EquationBalancer => GradeChemistryBalancer(spec, submittedPayload),
            ActivityTypeCatalog.AnatomyLabeler => GradeBiologyAnatomy(spec, submittedPayload),
            ActivityTypeCatalog.TimelineReconstruction => GradeHistoryTimeline(spec, submittedPayload),
            ActivityTypeCatalog.MapRegionExplorer => GradeGeographyMap(spec, submittedPayload),
            _ => throw new InteractiveDomainException($"Không hỗ trợ chấm loại hoạt động '{spec.ActivityType}'.", "UNSUPPORTED_ACTIVITY")
        };
    }

    private static InteractiveGradingResult GradeMathQuadratic(InteractiveActivitySpec spec, JsonElement sub)
    {
        var ak = spec.Configuration.GetProperty("answerKey");
        var expectedVx = ak.GetProperty("vertexX").GetDouble();
        var expectedVy = ak.GetProperty("vertexY").GetDouble();
        var expectedOpensUp = ak.GetProperty("opensUp").GetBoolean();
        var expectedSampleY = ak.GetProperty("sampleY").GetDouble();
        var tol = ak.TryGetProperty("tolerance", out var tolEl) && tolEl.TryGetDouble(out var t) ? Math.Clamp(t, 1e-4, 0.5) : 0.05;

        var items = new List<GradingFeedbackItem>();
        decimal earned = 0m;
        var max = spec.Assessment.MaxScore;

        var vxOk = TryGetDouble(sub, "vertexX", out var vx) && Math.Abs(vx - expectedVx) <= tol;
        items.Add(new("MATH_VERTEX_X", vxOk, vxOk ? $"Hoành độ đỉnh x_I = {vx:0.##} chính xác." : "Hoành độ đỉnh x_I chưa khớp công thức -b/(2a)."));
        if (vxOk) earned += max * 0.25m;

        var vyOk = TryGetDouble(sub, "vertexY", out var vy) && Math.Abs(vy - expectedVy) <= tol;
        items.Add(new("MATH_VERTEX_Y", vyOk, vyOk ? $"Tung độ đỉnh y_I = {vy:0.##} chính xác." : "Tung độ đỉnh y_I chưa khớp giá trị f(x_I)."));
        if (vyOk) earned += max * 0.25m;

        var dirOk = sub.TryGetProperty("opensUp", out var ou) && ou.ValueKind is JsonValueKind.True or JsonValueKind.False && ou.GetBoolean() == expectedOpensUp;
        items.Add(new("MATH_DIRECTION", dirOk, dirOk ? "Chiều bề lõm parabol khớp dấu hệ số a." : "Chiều bề lõm chưa đúng theo dấu hệ số a."));
        if (dirOk) earned += max * 0.25m;

        var syOk = TryGetDouble(sub, "sampleY", out var sy) && Math.Abs(sy - expectedSampleY) <= tol;
        items.Add(new("MATH_SAMPLE_VALUE", syOk, syOk ? $"Giá trị hàm số tại điểm kiểm tra ({sy:0.##}) chính xác." : "Giá trị f(x) tại điểm kiểm tra chưa đúng."));
        if (syOk) earned += max * 0.25m;

        earned = Math.Round(earned, 2);
        var passed = earned >= spec.Assessment.PassingScore;
        return new(earned, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeEnglishSentence(InteractiveActivitySpec spec, JsonElement sub)
    {
        var cfg = spec.Configuration;
        var ak = cfg.GetProperty("answerKey");
        var accepted = ak.GetProperty("acceptedSentences").EnumerateArray().Select(x => (x.GetString() ?? "").Trim()).ToArray();
        var explanation = ak.TryGetProperty("grammarExplanation", out var exp) ? exp.GetString() ?? "" : "";

        var tokenMap = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tok in cfg.GetProperty("tokens").EnumerateArray())
            tokenMap[tok.GetProperty("id").GetString()!] = tok.GetProperty("text").GetString()!;

        var distractorMap = new Dictionary<string, string>(StringComparer.Ordinal);
        if (cfg.TryGetProperty("distractorTokens", out var dists) && dists.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in dists.EnumerateArray())
                distractorMap[d.GetProperty("id").GetString()!] = d.GetProperty("text").GetString()!;
        }

        string sentence = "";
        var usedDistractors = new List<string>();
        if (sub.TryGetProperty("orderedTokenIds", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
        {
            var words = new List<string>();
            foreach (var item in idsEl.EnumerateArray())
            {
                var id = item.GetString() ?? "";
                if (tokenMap.TryGetValue(id, out var w)) words.Add(w);
                else if (distractorMap.TryGetValue(id, out var dw)) { words.Add(dw); usedDistractors.Add(dw); }
            }
            sentence = string.Join(" ", words).Trim();
        }
        else if (sub.TryGetProperty("sentence", out var sEl) && sEl.ValueKind == JsonValueKind.String)
        {
            sentence = sEl.GetString()!.Trim();
        }

        var items = new List<GradingFeedbackItem>();
        var exact = accepted.Any(a => string.Equals(a, sentence, StringComparison.OrdinalIgnoreCase));
        var max = spec.Assessment.MaxScore;
        decimal score = exact ? max : 0m;

        if (exact)
        {
            items.Add(new("ENGLISH_GRAMMAR_MATCH", true, $"Exact sentence match: \"{sentence}\". {explanation}"));
        }
        else
        {
            if (usedDistractors.Count > 0)
                items.Add(new("ENGLISH_DISTRACTOR_USED", false, $"Detected incorrect tense/form token(s): {string.Join(", ", usedDistractors)}. {explanation}"));

            // Tính điểm từng phần cho thứ tự từ đúng
            if (ak.TryGetProperty("orderedTokenIds", out var expectedIds) && sub.TryGetProperty("orderedTokenIds", out var submittedIds)
                && expectedIds.ValueKind == JsonValueKind.Array && submittedIds.ValueKind == JsonValueKind.Array)
            {
                var expArr = expectedIds.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
                var subArr = submittedIds.EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
                var matches = 0;
                for (var i = 0; i < Math.Min(expArr.Length, subArr.Length); i++)
                    if (expArr[i] == subArr[i]) matches++;
                score = expArr.Length > 0 ? Math.Round(max * (decimal)matches / expArr.Length * 0.5m, 2) : 0m;
            }
            items.Add(new("ENGLISH_ORDER_MISMATCH", false, $"Câu đã ghép (\"{sentence}\") chưa khớp cấu trúc ngữ pháp chuẩn."));
        }

        var passed = score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeLiteratureAnnotation(InteractiveActivitySpec spec, JsonElement sub)
    {
        var cfg = spec.Configuration;
        var ak = cfg.GetProperty("answerKey");
        var expected = ak.GetProperty("expectedAnnotations").EnumerateArray()
            .Select(x => (
                SegmentId: x.GetProperty("segmentId").GetString() ?? "",
                DeviceId: x.GetProperty("deviceId").GetString() ?? "",
                Rationale: x.TryGetProperty("rationale", out var r) ? r.GetString() ?? "" : ""))
            .ToArray();

        var submittedPairs = new HashSet<(string SegmentId, string DeviceId)>();
        if (sub.TryGetProperty("annotations", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var sid = item.TryGetProperty("segmentId", out var s) ? s.GetString() ?? "" : "";
                var did = item.TryGetProperty("deviceId", out var d) ? d.GetString() ?? "" : "";
                if (!string.IsNullOrWhiteSpace(sid) && !string.IsNullOrWhiteSpace(did))
                    submittedPairs.Add((sid, did));
            }
        }

        var reflection = sub.TryGetProperty("reflection", out var refEl) && refEl.ValueKind == JsonValueKind.String
            ? refEl.GetString()!.Trim()
            : "";

        var items = new List<GradingFeedbackItem>();
        var correctCount = 0;
        foreach (var exp in expected)
        {
            var matched = submittedPairs.Contains((exp.SegmentId, exp.DeviceId));
            if (matched) correctCount++;
            items.Add(new(
                $"LIT_ANNOTATION_{exp.SegmentId}",
                matched,
                matched
                    ? $"Nhận diện đúng dẫn chứng ({exp.SegmentId}): {exp.Rationale}"
                    : $"Chưa nhận diện đúng biện pháp tu từ ở đoạn {exp.SegmentId}. Hãy đọc lại dấu hiệu ngôn từ trong đoạn này."));
        }

        var hasReflection = reflection.Length >= 20;
        items.Add(new(
            "LIT_REFLECTION_RUBRIC",
            hasReflection,
            hasReflection
                ? "Đã ghi nhận nhận xét nghệ thuật của bạn để đối chiếu theo rubric (không chấm tự luận mở bằng một khẳng định AI duy nhất)."
                : "Hãy viết thêm 1–2 câu nêu tác dụng nghệ thuật (tối thiểu 20 ký tự) để đối chiếu đầy đủ theo rubric."));

        // 80% điểm xác định từ trích dẫn chứng + biện pháp tu từ, 20% hoàn thành phần tự phản biện theo rubric
        var max = spec.Assessment.MaxScore;
        var detPart = expected.Length > 0 ? max * 0.80m * correctCount / expected.Length : 0m;
        var rubricPart = hasReflection ? max * 0.20m : 0m;
        var score = Math.Round(detPart + rubricPart, 2);
        var passed = score >= spec.Assessment.PassingScore && correctCount == expected.Length;

        var rubricGuidance = cfg.TryGetProperty("rubricCriteria", out var rc) && rc.ValueKind == JsonValueKind.Array
            ? rc.EnumerateArray().Select(x => x.GetString() ?? "").Where(s => !string.IsNullOrWhiteSpace(s)).ToArray()
            : spec.Feedback.RubricNotes.ToArray();

        return new(score, max, passed, "RUBRIC_GUIDED", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, rubricGuidance);
    }

    private static InteractiveGradingResult GradePhysicsMotion(InteractiveActivitySpec spec, JsonElement sub)
    {
        var ak = spec.Configuration.GetProperty("answerKey");
        var expA = ak.GetProperty("acceleration").GetDouble();
        var expV = ak.GetProperty("finalVelocity").GetDouble();
        var expS = ak.GetProperty("distance").GetDouble();
        var tol = ak.TryGetProperty("tolerance", out var tolEl) && tolEl.TryGetDouble(out var t) ? Math.Clamp(t, 1e-3, 1.0) : 0.1;

        var items = new List<GradingFeedbackItem>();
        var max = spec.Assessment.MaxScore;
        decimal score = 0m;

        var aOk = TryGetDouble(sub, "acceleration", out var a) && Math.Abs(a - expA) <= tol;
        items.Add(new("PHYSICS_ACCELERATION", aOk, aOk ? $"Gia tốc a = {a:0.##} m/s² chính xác." : "Gia tốc chưa khớp công thức a = F / m (m/s²)."));
        if (aOk) score += max * 0.34m;

        var vOk = TryGetDouble(sub, "finalVelocity", out var v) && Math.Abs(v - expV) <= tol;
        items.Add(new("PHYSICS_VELOCITY", vOk, vOk ? $"Vận tốc cuối v = {v:0.##} m/s chính xác." : "Vận tốc cuối chưa khớp v = v₀ + a·t (m/s)."));
        if (vOk) score += max * 0.33m;

        var sOk = TryGetDouble(sub, "distance", out var s) && Math.Abs(s - expS) <= tol;
        items.Add(new("PHYSICS_DISTANCE", sOk, sOk ? $"Quãng đường s = {s:0.##} m chính xác." : "Quãng đường chưa khớp s = v₀·t + 0,5·a·t² (m)."));
        if (sOk) score += max * 0.33m;

        score = Math.Round(score, 2);
        var passed = score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeChemistryBalancer(InteractiveActivitySpec spec, JsonElement sub)
    {
        var cfg = spec.Configuration;
        var reactants = cfg.GetProperty("reactants").EnumerateArray().Select(x => x.GetProperty("formula").GetString()!).ToArray();
        var products = cfg.GetProperty("products").EnumerateArray().Select(x => x.GetProperty("formula").GetString()!).ToArray();
        var maxCoeff = cfg.TryGetProperty("maxCoefficient", out var mc) && mc.TryGetInt32(out var mcv) ? mcv : 20;

        var coeffs = new List<int>();
        if (sub.TryGetProperty("coefficients", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (!item.TryGetInt32(out var v))
                    throw new InteractiveDomainException("Hệ số hóa học phải là số nguyên dương.", "CHEMISTRY_INVALID_COEFFICIENT");
                coeffs.Add(v);
            }
        }

        var check = ChemistryFormulaParser.CheckEquationBalance(reactants, products, coeffs, maxCoeff);
        var max = spec.Assessment.MaxScore;
        var items = new List<GradingFeedbackItem>();
        decimal score;
        if (check.IsBalanced && check.IsMinimalRatio)
        {
            score = max;
            items.Add(new("CHEMISTRY_BALANCED_MINIMAL", true, check.Message));
        }
        else if (check.IsBalanced && !check.IsMinimalRatio)
        {
            score = Math.Round(max * 0.5m, 2);
            items.Add(new("CHEMISTRY_NOT_MINIMAL_RATIO", false, check.Message));
        }
        else
        {
            score = 0m;
            items.Add(new(check.ErrorCode ?? "CHEMISTRY_ATOMS_UNBALANCED", false, check.Message));
        }

        var passed = check.IsBalanced && check.IsMinimalRatio && score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : check.Message, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeBiologyAnatomy(InteractiveActivitySpec spec, JsonElement sub)
    {
        var cfg = spec.Configuration;
        var expectedMap = cfg.GetProperty("answerKey").GetProperty("mapping");
        var labelNames = cfg.GetProperty("labelBank").EnumerateArray()
            .ToDictionary(l => l.GetProperty("id").GetString()!, l => (
                Name: l.GetProperty("name").GetString()!,
                Summary: l.TryGetProperty("functionSummary", out var f) ? f.GetString() ?? "" : ""));

        var submittedMap = new Dictionary<string, string>(StringComparer.Ordinal);
        if (sub.TryGetProperty("mapping", out var m) && m.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in m.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) submittedMap[p.Name] = p.Value.GetString()!;
        }

        var items = new List<GradingFeedbackItem>();
        var total = 0;
        var correct = 0;
        foreach (var prop in expectedMap.EnumerateObject())
        {
            total++;
            var hid = prop.Name;
            var expectedLabelId = prop.Value.GetString() ?? "";
            var ok = submittedMap.TryGetValue(hid, out var chosen) && string.Equals(chosen, expectedLabelId, StringComparison.Ordinal);
            if (ok) correct++;
            var labelInfo = labelNames.TryGetValue(expectedLabelId, out var info) ? info : (Name: expectedLabelId, Summary: "");
            items.Add(new(
                $"BIO_HOTSPOT_{hid}",
                ok,
                ok ? $"Vị trí {hid} chính xác ({labelInfo.Name}): {labelInfo.Summary}" : $"Vị trí {hid} chưa đúng bào quan. Xem lại gợi ý đặc điểm cấu tạo."));
        }

        var max = spec.Assessment.MaxScore;
        var score = total > 0 ? Math.Round(max * correct / total, 2) : 0m;
        var passed = score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeHistoryTimeline(InteractiveActivitySpec spec, JsonElement sub)
    {
        var cfg = spec.Configuration;
        var ak = cfg.GetProperty("answerKey");
        var expectedOrder = ak.GetProperty("orderedEventIds").EnumerateArray().Select(x => x.GetString() ?? "").ToArray();
        var expectedCause = ak.GetProperty("correctCausalOptionId").GetString() ?? "";

        var submittedOrder = sub.TryGetProperty("orderedEventIds", out var ordEl) && ordEl.ValueKind == JsonValueKind.Array
            ? ordEl.EnumerateArray().Select(x => x.GetString() ?? "").ToArray()
            : [];
        var submittedCause = sub.TryGetProperty("causalOptionId", out var causeEl) && causeEl.ValueKind == JsonValueKind.String
            ? causeEl.GetString() ?? ""
            : "";

        var items = new List<GradingFeedbackItem>();
        var posMatches = 0;
        for (var i = 0; i < Math.Min(expectedOrder.Length, submittedOrder.Length); i++)
            if (expectedOrder[i] == submittedOrder[i]) posMatches++;

        var orderFull = expectedOrder.Length == submittedOrder.Length && posMatches == expectedOrder.Length;
        items.Add(new("HISTORY_ORDER", orderFull, orderFull
            ? "Trình tự dòng thời gian các mốc lịch sử hoàn toàn chính xác."
            : $"Đúng {posMatches}/{expectedOrder.Length} vị trí trên dòng thời gian. Kiểm tra lại năm sự kiện kèm nguồn dẫn chứng."));

        var causeOk = string.Equals(submittedCause, expectedCause, StringComparison.Ordinal);
        items.Add(new("HISTORY_CAUSALITY", causeOk, causeOk
            ? "Nhận định quan hệ nhân – quả lịch sử chính xác."
            : "Nhận định quan hệ nhân – quả chưa sát bối cảnh lịch sử."));

        var max = spec.Assessment.MaxScore;
        var orderScore = expectedOrder.Length > 0 ? max * 0.70m * posMatches / expectedOrder.Length : 0m;
        var causeScore = causeOk ? max * 0.30m : 0m;
        var score = Math.Round(orderScore + causeScore, 2);
        var passed = score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static InteractiveGradingResult GradeGeographyMap(InteractiveActivitySpec spec, JsonElement sub)
    {
        var ak = spec.Configuration.GetProperty("answerKey");
        var expAmp = ak.GetProperty("largestAmplitudeRegionId").GetString() ?? "";
        var expRain = ak.GetProperty("highestRainfallRegionId").GetString() ?? "";

        var subAmp = sub.TryGetProperty("largestAmplitudeRegionId", out var aEl) && aEl.ValueKind == JsonValueKind.String ? aEl.GetString() ?? "" : "";
        var subRain = sub.TryGetProperty("highestRainfallRegionId", out var rEl) && rEl.ValueKind == JsonValueKind.String ? rEl.GetString() ?? "" : "";

        var items = new List<GradingFeedbackItem>();
        var max = spec.Assessment.MaxScore;
        decimal score = 0m;

        var ampOk = string.Equals(subAmp, expAmp, StringComparison.Ordinal);
        items.Add(new("GEOGRAPHY_TEMP_AMPLITUDE", ampOk, ampOk
            ? "Xác định đúng miền có biên độ nhiệt năm lớn nhất."
            : "Miền có biên độ nhiệt năm lớn nhất chưa chính xác. Hãy so sánh hiệu nhiệt độ tháng 7 và tháng 1."));
        if (ampOk) score += max * 0.50m;

        var rainOk = string.Equals(subRain, expRain, StringComparison.Ordinal);
        items.Add(new("GEOGRAPHY_RAINFALL", rainOk, rainOk
            ? "Xác định đúng miền có tổng lượng mưa năm cao nhất."
            : "Miền có tổng lượng mưa năm cao nhất chưa đúng. Kiểm tra lại số liệu các trạm khí tượng."));
        if (rainOk) score += max * 0.50m;

        score = Math.Round(score, 2);
        var passed = score >= spec.Assessment.PassingScore;
        return new(score, max, passed, "DETERMINISTIC", passed ? spec.Feedback.OnPass : spec.Feedback.OnRetry, items, spec.Feedback.RubricNotes);
    }

    private static bool TryGetDouble(JsonElement el, string prop, out double value)
    {
        if (el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out value) && double.IsFinite(value))
            return true;
        value = 0;
        return false;
    }
}
