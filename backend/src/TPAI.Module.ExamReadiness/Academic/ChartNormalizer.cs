using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TPAI.Module.ExamReadiness.Academic;

public sealed record NormalizedPoint(double X, double Y, string? CategoryLabel = null);

public sealed record QuadraticSpec(
    double A,
    double B,
    double C,
    double DomainMin,
    double DomainMax,
    double VertexX,
    double VertexY,
    bool OpensUp,
    string CanonicalExpression,
    string Source);

public sealed record MathMismatchDetail(double X, double ActualY, double ExpectedY, double Residual);

public sealed record NormalizedSeriesStyle(
    string? BorderColor,
    string? BackgroundColor,
    string[]? BackgroundColors,
    double BorderWidth,
    double PointRadius,
    bool ShowLine,
    double? Tension,
    double[]? BorderDash,
    bool Fill);

public sealed record NormalizedSeries(
    string Label,
    NormalizedPoint[] Points,
    NormalizedSeriesStyle Style,
    QuadraticSpec? Quadratic);

public sealed record NormalizedAxis(
    string Type,
    string? Title,
    double? Min,
    double? Max,
    double? SuggestedMin,
    double? SuggestedMax,
    bool BeginAtZero,
    bool ShowGrid);

public sealed record NormalizedChart(
    string ChartType,
    string SemanticMode,
    string XAxisMode,
    string? Title,
    string? Subtitle,
    bool ShowLegend,
    string LegendPosition,
    NormalizedAxis XAxis,
    NormalizedAxis YAxis,
    NormalizedSeries[] Series,
    string[] RenderLimitations);

public sealed record ChartNormalizationResult(
    string Outcome,
    string QualityCode,
    string ErrorCode,
    string Message,
    NormalizedChart? Chart = null,
    MathMismatchDetail[]? Mismatches = null,
    NormalizedSeries[]? PreservedSeries = null)
{
    public bool IsSupported => Outcome == ChartNormalizer.OutcomeValidSupported;
}

/// <summary>
/// Deterministic, zero-execution normalizer and mathematical verifier for DeepTutor Chart.js JSON.
/// Shares exact allowlists, security boundaries, limits, and quadratic tolerances with
/// frontend/src/components/chartNormalizer.ts.
/// </summary>
public static class ChartNormalizer
{
    public const string OutcomeValidSupported = "VALID_SUPPORTED";
    public const string OutcomeValidUnsupported = "VALID_UNSUPPORTED";
    public const string OutcomeMalformedOrUnsafe = "MALFORMED_OR_UNSAFE";
    public const string OutcomeSemanticallyInconsistent = "SEMANTICALLY_INCONSISTENT";

    public const string ModeDataVisualization = "DATA_VISUALIZATION";
    public const string ModeQuadraticFunction = "QUADRATIC_FUNCTION";

    public const int MaxPayloadLength = 128_000;
    public const int MaxNestingDepth = 12;
    public const int MaxDatasets = 8;
    public const int MaxPointsPerDataset = 100;
    public const int MaxLabels = 100;
    public const int MaxTextLength = 120;
    public const double MaxNumberMagnitude = 1e9;
    public const double MaxCoefficientMagnitude = 1e6;
    public const double ZeroCoefficientEpsilon = 1e-12;
    public const double AbsoluteMathTolerance = 1e-6;
    public const double RelativeMathTolerance = 1e-4;

    private static readonly HashSet<string> SupportedChartTypes = new(StringComparer.Ordinal)
    {
        "line", "bar", "scatter"
    };

    private static readonly HashSet<string> KnownUnsupportedChartTypes = new(StringComparer.Ordinal)
    {
        "pie", "doughnut", "radar", "bubble", "polarArea"
    };

    private static readonly HashSet<string> ForbiddenPrototypeKeys = new(StringComparer.Ordinal)
    {
        "__proto__", "constructor", "prototype", "toString", "valueOf", "hasOwnProperty"
    };

    private static readonly HashSet<string> ForbiddenCallbackKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "onClick", "onHover", "onResize", "onComplete", "onProgress",
        "callback", "callbacks", "external", "generateLabels", "filter", "sort", "custom"
    };

    private static readonly HashSet<string> AllowedRootKeys = new(StringComparer.Ordinal)
    {
        "type", "data", "options", "math"
    };

    private static readonly HashSet<string> AllowedDataKeys = new(StringComparer.Ordinal)
    {
        "labels", "datasets"
    };

    private static readonly HashSet<string> AllowedDatasetKeys = new(StringComparer.Ordinal)
    {
        "label", "data", "math", "type",
        "borderColor", "backgroundColor", "pointBackgroundColor", "pointBorderColor",
        "borderWidth", "pointRadius", "pointHoverRadius", "pointStyle",
        "showLine", "tension", "fill", "borderDash", "order", "hidden"
    };

    private static readonly HashSet<string> AllowedOptionsKeys = new(StringComparer.Ordinal)
    {
        "responsive", "maintainAspectRatio", "aspectRatio", "animation",
        "interaction", "layout", "plugins", "scales", "indexAxis", "elements"
    };

    private static readonly HashSet<string> AllowedPluginsKeys = new(StringComparer.Ordinal)
    {
        "title", "subtitle", "legend", "tooltip"
    };

    private static readonly HashSet<string> AllowedScalesKeys = new(StringComparer.Ordinal)
    {
        "x", "y"
    };

    private static readonly HashSet<string> AllowedAxisKeys = new(StringComparer.Ordinal)
    {
        "type", "display", "title", "min", "max", "suggestedMin", "suggestedMax",
        "beginAtZero", "ticks", "grid", "border", "position", "stacked", "reverse"
    };

    private static readonly HashSet<string> AllowedTitleKeys = new(StringComparer.Ordinal)
    {
        "display", "text", "color", "align", "font", "padding"
    };

    private static readonly HashSet<string> AllowedLegendKeys = new(StringComparer.Ordinal)
    {
        "display", "position", "align", "labels"
    };

    private static readonly HashSet<string> AllowedLegendLabelsKeys = new(StringComparer.Ordinal)
    {
        "color", "boxWidth", "usePointStyle", "font", "padding"
    };

    private static readonly HashSet<string> AllowedTooltipKeys = new(StringComparer.Ordinal)
    {
        "enabled", "mode", "intersect"
    };

    private static readonly HashSet<string> AllowedTicksKeys = new(StringComparer.Ordinal)
    {
        "stepSize", "maxTicksLimit", "color", "precision", "font", "display"
    };

    private static readonly HashSet<string> AllowedGridKeys = new(StringComparer.Ordinal)
    {
        "display", "color", "drawBorder", "lineWidth"
    };

    private static readonly HashSet<string> AllowedBorderKeys = new(StringComparer.Ordinal)
    {
        "display", "color", "width"
    };

    private static readonly HashSet<string> AllowedFontKeys = new(StringComparer.Ordinal)
    {
        "size", "weight", "style", "family"
    };

    private static readonly HashSet<string> AllowedInteractionKeys = new(StringComparer.Ordinal)
    {
        "mode", "intersect"
    };

    private static readonly HashSet<string> AllowedLayoutKeys = new(StringComparer.Ordinal)
    {
        "padding"
    };

    private static readonly HashSet<string> AllowedPaddingKeys = new(StringComparer.Ordinal)
    {
        "top", "right", "bottom", "left"
    };

    private static readonly HashSet<string> AllowedAnimationKeys = new(StringComparer.Ordinal)
    {
        "duration"
    };

    private static readonly HashSet<string> AllowedElementsKeys = new(StringComparer.Ordinal)
    {
        "line", "point"
    };

    private static readonly HashSet<string> AllowedElementLineKeys = new(StringComparer.Ordinal)
    {
        "tension", "borderWidth", "fill", "borderColor"
    };

    private static readonly HashSet<string> AllowedElementPointKeys = new(StringComparer.Ordinal)
    {
        "radius", "hoverRadius", "pointStyle", "backgroundColor", "borderColor"
    };

    private static readonly HashSet<string> AllowedMathSpecKeys = new(StringComparer.Ordinal)
    {
        "kind", "a", "b", "c", "domain", "expression", "variable"
    };

    private static readonly HashSet<string> AllowedPointStyles = new(StringComparer.Ordinal)
    {
        "circle", "rect", "triangle", "cross", "star", "dash", "line", "rectRounded", "rectRot", "crossRot"
    };

    private static readonly HashSet<string> AllowedInteractionModes = new(StringComparer.Ordinal)
    {
        "index", "nearest", "point", "dataset", "x", "y"
    };

    private static readonly HashSet<string> AllowedNamedColors = new(StringComparer.OrdinalIgnoreCase)
    {
        "black", "white", "red", "green", "blue", "orange", "purple", "teal",
        "navy", "gray", "grey", "slate", "crimson", "indigo", "amber", "emerald", "transparent"
    };

    private static readonly Regex UnsafeStringPattern = new(
        @"[<>{}\x00-\x1f\x7f]|(?i:\b(?:javascript|vbscript|data|file|http|https|ftp|blob)\s*:|//|\bon[a-z]{2,}\s*=|\beval\s*\(|\bFunction\s*\(|\burl\s*\(|\bexpression\s*\(|__proto__|\bconstructor\b|\bprototype\b)",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private static readonly Regex EventKeyPattern = new(
        @"^on[A-Z]",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex HexColorPattern = new(
        @"^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex RgbColorPattern = new(
        @"^rgba?\(\s*(?:\d{1,3}\s*,\s*){2}\d{1,3}(?:\s*,\s*(?:0|1|0?\.\d+))?\s*\)$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex HslColorPattern = new(
        @"^hsla?\(\s*\d{1,3}(?:\.\d+)?\s*,\s*\d{1,3}(?:\.\d+)?%\s*,\s*\d{1,3}(?:\.\d+)?%(?:\s*,\s*(?:0|1|0?\.\d+))?\s*\)$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex FontFamilyPattern = new(
        @"^[A-Za-z0-9\s,\-]{1,60}$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex StrictNumericStringPattern = new(
        @"^[+-]?(?:\d+(?:\.\d+)?|\.\d+)$",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex EquationCandidatePattern = new(
        @"(?:(?<![A-Za-z0-9_])y|(?<![A-Za-z0-9_])f\s*\(\s*x\s*\))\s*=\s*([^\n;!?]+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));

    private static readonly Regex RationalParenPattern = new(
        @"\(\s*([+-]?\d+(?:\.\d+)?)\s*/\s*(\d+(?:\.\d+)?)\s*\)",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex LatexFracPattern = new(
        @"\\frac\s*\{\s*([+-]?\d+(?:\.\d+)?)\s*\}\s*\{\s*(\d+(?:\.\d+)?)\s*\}",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private static readonly Regex DecimalCommaPattern = new(
        @"(\d),(\d)",
        RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private sealed record ParsedQuadraticClaim(double A, double B, double C, string CanonicalExpression, bool InvalidZeroA = false);

    public static ChartNormalizationResult Normalize(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return FailMalformed("CHART_EMPTY", "Nội dung biểu đồ trống.");
        if (content.Length > MaxPayloadLength)
            return FailMalformed("CHART_LIMIT_EXCEEDED", $"Cấu hình biểu đồ vượt quá giới hạn {MaxPayloadLength} ký tự.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(content, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
                MaxDepth = 64
            });
        }
        catch (JsonException)
        {
            return FailMalformed("CHART_INVALID_JSON", "Cấu hình biểu đồ phải là JSON chặt chẽ hợp lệ.");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return FailMalformed("CHART_ROOT_NOT_OBJECT", "Cấu hình biểu đồ phải là đối tượng JSON.");

            // Pass 1: Structural limits (depth, duplicate keys) and security pre-scan across entire JSON tree.
            var preScanError = PreScanTree(root, 1);
            if (preScanError != null) return preScanError;

            // Pass 2: Validate root keys.
            foreach (var prop in root.EnumerateObject())
            {
                if (!AllowedRootKeys.Contains(prop.Name))
                    return FailUnsupported("CHART_UNSUPPORTED_ROOT_KEY", $"Khóa gốc '{prop.Name}' chưa được hỗ trợ.");
            }

            if (!root.TryGetProperty("type", out var typeEl) || typeEl.ValueKind != JsonValueKind.String)
                return FailMalformed("CHART_MISSING_TYPE", "Thiếu hoặc sai kiểu trường 'type'.");

            var chartType = typeEl.GetString()!.Trim();
            if (KnownUnsupportedChartTypes.Contains(chartType))
                return FailUnsupported("CHART_UNSUPPORTED_TYPE", $"Loại biểu đồ '{chartType}' chưa được bộ dựng an toàn hỗ trợ.");
            if (!SupportedChartTypes.Contains(chartType))
                return FailMalformed("CHART_INVALID_TYPE", $"Loại biểu đồ '{chartType}' không hợp lệ.");

            if (!root.TryGetProperty("data", out var dataEl) || dataEl.ValueKind != JsonValueKind.Object)
                return FailMalformed("CHART_MISSING_DATA", "Thiếu hoặc sai đối tượng 'data'.");

            foreach (var prop in dataEl.EnumerateObject())
            {
                if (!AllowedDataKeys.Contains(prop.Name))
                    return FailUnsupported("CHART_UNSUPPORTED_DATA_KEY", $"Khóa dữ liệu 'data.{prop.Name}' chưa được hỗ trợ.");
            }

            // Pass 3: Validate options (if present).
            var renderLimitations = new List<string>();
            var optionsParse = ParseOptions(root, chartType, renderLimitations);
            if (optionsParse.Error != null) return optionsParse.Error;
            var opts = optionsParse.Options!;

            // Pass 4: Parse optional root math spec.
            QuadraticSpecInput? rootMath = null;
            if (root.TryGetProperty("math", out var rootMathEl))
            {
                var parsedMath = ParseStructuredMathSpec(rootMathEl, "math");
                if (parsedMath.Error != null) return parsedMath.Error;
                rootMath = parsedMath.Spec;
            }

            // Pass 5: Validate labels and datasets.
            var hasLabels = dataEl.TryGetProperty("labels", out var labelsEl);
            if (hasLabels && labelsEl.ValueKind != JsonValueKind.Array)
                return FailMalformed("CHART_INVALID_LABELS", "Trường 'data.labels' phải là mảng.");
            if (hasLabels && chartType == "scatter")
                return FailMalformed("CHART_SCATTER_LABELS_FORBIDDEN", "Biểu đồ scatter sử dụng tọa độ {x, y} thay vì 'labels'.");
            if (!hasLabels && chartType == "bar")
                return FailMalformed("CHART_BAR_MISSING_LABELS", "Biểu đồ cột bắt buộc phải có 'data.labels'.");

            JsonElement[] rawLabels = [];
            if (hasLabels)
            {
                var len = labelsEl.GetArrayLength();
                if (len is < 1 or > MaxLabels)
                    return FailMalformed("CHART_LIMIT_EXCEEDED", $"Số lượng nhãn phải nằm trong khoảng 1–{MaxLabels}.");
                rawLabels = labelsEl.EnumerateArray().ToArray();
                foreach (var lbl in rawLabels)
                {
                    if (lbl.ValueKind == JsonValueKind.Number)
                    {
                        if (!TryGetFiniteNumber(lbl, out _))
                            return FailMalformed("CHART_INVALID_NUMBER", "Nhãn số không hữu hạn hoặc vượt giới hạn.");
                    }
                    else if (lbl.ValueKind == JsonValueKind.String)
                    {
                        var text = lbl.GetString()!;
                        if (!IsSafeText(text))
                            return FailMalformed("CHART_INVALID_LABEL", "Nhãn trục không hợp lệ hoặc vượt độ dài.");
                    }
                    else
                    {
                        return FailMalformed("CHART_INVALID_LABEL", "Nhãn trục phải là số hoặc chuỗi hợp lệ.");
                    }
                }
            }

            if (!dataEl.TryGetProperty("datasets", out var datasetsEl) || datasetsEl.ValueKind != JsonValueKind.Array)
                return FailMalformed("CHART_MISSING_DATASETS", "Thiếu mảng 'data.datasets'.");

            var datasetCount = datasetsEl.GetArrayLength();
            if (datasetCount is < 1 or > MaxDatasets)
                return FailMalformed("CHART_LIMIT_EXCEEDED", $"Số lượng dãy dữ liệu phải nằm trong khoảng 1–{MaxDatasets}.");

            var datasetElements = datasetsEl.EnumerateArray().ToArray();
            var datasetInputs = new List<RawDatasetInput>(datasetCount);

            for (var i = 0; i < datasetElements.Length; i++)
            {
                var ds = datasetElements[i];
                if (ds.ValueKind != JsonValueKind.Object)
                    return FailMalformed("CHART_INVALID_DATASET", $"Dãy dữ liệu #{i + 1} phải là đối tượng JSON.");

                foreach (var prop in ds.EnumerateObject())
                {
                    if (!AllowedDatasetKeys.Contains(prop.Name))
                        return FailUnsupported("CHART_UNSUPPORTED_DATASET_KEY", $"Thuộc tính 'datasets[{i}].{prop.Name}' chưa được hỗ trợ.");
                }

                if (ds.TryGetProperty("type", out var dsTypeEl))
                {
                    if (dsTypeEl.ValueKind != JsonValueKind.String)
                        return FailMalformed("CHART_INVALID_DATASET_TYPE", $"Thuộc tính 'datasets[{i}].type' phải là chuỗi.");
                    if (!string.Equals(dsTypeEl.GetString()!.Trim(), chartType, StringComparison.Ordinal))
                        return FailUnsupported("CHART_UNSUPPORTED_MIXED_TYPE", "Biểu đồ kết hợp nhiều loại dãy dữ liệu chưa được hỗ trợ.");
                }

                if (ds.TryGetProperty("hidden", out var hiddenEl))
                {
                    if (hiddenEl.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        return FailMalformed("CHART_INVALID_OPTION", "Thuộc tính 'hidden' phải là boolean.");
                    if (hiddenEl.GetBoolean())
                        return FailUnsupported("CHART_UNSUPPORTED_HIDDEN_DATASET", "Dãy dữ liệu bị ẩn làm thay đổi ngữ nghĩa hiển thị và không được hỗ trợ.");
                }

                string dsLabel = $"Dãy {i + 1}";
                bool hasExplicitLabel = false;
                if (ds.TryGetProperty("label", out var lblEl))
                {
                    if (lblEl.ValueKind != JsonValueKind.String || !IsSafeText(lblEl.GetString()!))
                        return FailMalformed("CHART_INVALID_LABEL", $"Nhãn của dãy dữ liệu #{i + 1} không hợp lệ.");
                    dsLabel = lblEl.GetString()!.Trim();
                    hasExplicitLabel = true;
                }

                if (!ds.TryGetProperty("data", out var ptsEl) || ptsEl.ValueKind != JsonValueKind.Array)
                    return FailMalformed("CHART_MISSING_DATA_ARRAY", $"Dãy dữ liệu #{i + 1} thiếu mảng 'data'.");
                var ptCount = ptsEl.GetArrayLength();
                if (ptCount is < 1 or > MaxPointsPerDataset)
                    return FailMalformed("CHART_LIMIT_EXCEEDED", $"Số điểm mỗi dãy phải nằm trong khoảng 1–{MaxPointsPerDataset}.");
                if (hasLabels && ptCount != rawLabels.Length)
                    return FailMalformed("CHART_LABEL_DATA_LENGTH_MISMATCH", $"Số điểm của dãy #{i + 1} không khớp số lượng nhãn.");

                var styleParse = ParseDatasetStyle(ds, chartType, ptCount, opts.DefaultTension, opts.DefaultBorderWidth, opts.DefaultPointRadius, opts.DefaultFill, renderLimitations);
                if (styleParse.Error != null) return styleParse.Error;

                QuadraticSpecInput? dsMath = null;
                if (ds.TryGetProperty("math", out var dsMathEl))
                {
                    var parsed = ParseStructuredMathSpec(dsMathEl, $"datasets[{i}].math");
                    if (parsed.Error != null) return parsed.Error;
                    dsMath = parsed.Spec;
                }

                datasetInputs.Add(new RawDatasetInput(dsLabel, hasExplicitLabel, ptsEl, styleParse.Style!, dsMath));
            }

            // Detect title-level quadratic equation claim (if unambiguous).
            var titleClaims = string.IsNullOrWhiteSpace(opts.Title)
                ? []
                : ExtractQuadraticClaims(opts.Title);

            var anyDatasetHasMathClaim = rootMath != null
                || datasetInputs.Any(d => d.Math != null || (d.HasExplicitLabel && ExtractQuadraticClaims(d.Label).Length > 0))
                || (datasetInputs.Count == 1 && titleClaims.Length == 1);

            // Determine xAxisMode cleanly:
            // - No labels -> "xy"
            // - Bar -> "category"
            // - Line with labels:
            //   - Explicit x.type == "linear" -> "numeric" (all labels must parse as finite numbers)
            //   - Explicit x.type == "category" -> "category"
            //   - All labels are JSON numbers -> "numeric"
            //   - All labels are strict numeric strings AND a math claim is present -> "numeric"
            //   - Otherwise -> "category"
            string xAxisMode;
            double[]? parsedNumericLabels = null;
            if (!hasLabels)
            {
                xAxisMode = "xy";
            }
            else if (chartType == "bar")
            {
                if (opts.ExplicitXAxisType == "linear")
                    return FailUnsupported("CHART_UNSUPPORTED_SCALE", "Biểu đồ cột chỉ hỗ trợ trục X dạng danh mục.");
                xAxisMode = "category";
            }
            else
            {
                var allJsonNumbers = rawLabels.All(l => l.ValueKind == JsonValueKind.Number);
                var allNumericOrNumericString = TryParseAllNumericLabels(rawLabels, out var numericValues);
                if (opts.ExplicitXAxisType == "linear")
                {
                    if (!allNumericOrNumericString)
                        return FailMalformed("CHART_NON_NUMERIC_LINEAR_AXIS", "Trục X tuyến tính yêu cầu mọi nhãn là số hữu hạn.");
                    xAxisMode = "numeric";
                    parsedNumericLabels = numericValues;
                }
                else if (opts.ExplicitXAxisType == "category")
                {
                    xAxisMode = "category";
                }
                else if (allJsonNumbers)
                {
                    xAxisMode = "numeric";
                    parsedNumericLabels = numericValues;
                }
                else if (allNumericOrNumericString && anyDatasetHasMathClaim)
                {
                    xAxisMode = "numeric";
                    parsedNumericLabels = numericValues;
                }
                else
                {
                    xAxisMode = "category";
                }
            }

            // Build raw NormalizedPoint arrays preserving exact original order.
            var rawSeriesList = new List<(RawDatasetInput Input, NormalizedPoint[] Points)>(datasetInputs.Count);
            for (var i = 0; i < datasetInputs.Count; i++)
            {
                var input = datasetInputs[i];
                var pts = new List<NormalizedPoint>(input.PointsElement.GetArrayLength());
                var idx = 0;
                foreach (var ptEl in input.PointsElement.EnumerateArray())
                {
                    if (!hasLabels)
                    {
                        if (ptEl.ValueKind != JsonValueKind.Object)
                            return FailMalformed("CHART_INVALID_XY_POINT", "Dữ liệu XY yêu cầu từng phần tử là đối tượng {x, y}.");
                        var propCount = 0;
                        bool hasX = false, hasY = false;
                        double xVal = 0, yVal = 0;
                        foreach (var prop in ptEl.EnumerateObject())
                        {
                            propCount++;
                            if (prop.Name == "x" && TryGetFiniteNumber(prop.Value, out xVal)) hasX = true;
                            else if (prop.Name == "y" && TryGetFiniteNumber(prop.Value, out yVal)) hasY = true;
                            else return FailMalformed("CHART_INVALID_XY_POINT", "Điểm tọa độ chỉ chấp nhận khóa số hữu hạn 'x' và 'y'.");
                        }
                        if (!hasX || !hasY || propCount != 2)
                            return FailMalformed("CHART_INVALID_XY_POINT", "Điểm tọa độ thiếu 'x' hoặc 'y'.");
                        pts.Add(new NormalizedPoint(xVal, yVal));
                    }
                    else
                    {
                        if (!TryGetFiniteNumber(ptEl, out var yVal))
                            return FailMalformed("CHART_INVALID_NUMBER", "Giá trị dữ liệu phải là số hữu hạn trong giới hạn.");
                        var catText = rawLabels[idx].ValueKind == JsonValueKind.Number
                            ? rawLabels[idx].GetDouble().ToString("G", CultureInfo.InvariantCulture)
                            : rawLabels[idx].GetString()!.Trim();
                        var xVal = xAxisMode == "numeric" ? parsedNumericLabels![idx] : idx;
                        pts.Add(new NormalizedPoint(xVal, yVal, catText));
                    }
                    idx++;
                }
                rawSeriesList.Add((input, pts.ToArray()));
            }

            var preservedSeries = rawSeriesList
                .Select(s => new NormalizedSeries(s.Input.Label, s.Points, s.Input.Style, null))
                .ToArray();

            // Verify explicit axis min/max bounds do not silently clip any sample data.
            var allPoints = rawSeriesList.SelectMany(s => s.Points).ToArray();
            if (xAxisMode != "category")
            {
                var minX = allPoints.Min(p => p.X);
                var maxX = allPoints.Max(p => p.X);
                if (opts.XMin.HasValue && opts.XMin.Value > minX + AbsoluteMathTolerance)
                    return FailInconsistent("CHART_AXIS_CLIPS_DATA", "Giới hạn scales.x.min cắt bỏ điểm dữ liệu mẫu.", [], preservedSeries);
                if (opts.XMax.HasValue && opts.XMax.Value < maxX - AbsoluteMathTolerance)
                    return FailInconsistent("CHART_AXIS_CLIPS_DATA", "Giới hạn scales.x.max cắt bỏ điểm dữ liệu mẫu.", [], preservedSeries);
            }
            var minY = allPoints.Min(p => p.Y);
            var maxY = allPoints.Max(p => p.Y);
            if (opts.YMin.HasValue && opts.YMin.Value > minY + AbsoluteMathTolerance)
                return FailInconsistent("CHART_AXIS_CLIPS_DATA", "Giới hạn scales.y.min cắt bỏ điểm dữ liệu mẫu.", [], preservedSeries);
            if (opts.YMax.HasValue && opts.YMax.Value < maxY - AbsoluteMathTolerance)
                return FailInconsistent("CHART_AXIS_CLIPS_DATA", "Giới hạn scales.y.max cắt bỏ điểm dữ liệu mẫu.", [], preservedSeries);

            // Pass 6: Mathematical function claim resolution & verification (never guess from points!).
            var finalizedSeries = new List<NormalizedSeries>(rawSeriesList.Count);
            var hasValidatedQuadratic = false;

            for (var i = 0; i < rawSeriesList.Count; i++)
            {
                var (input, points) = rawSeriesList[i];
                var labelClaims = input.HasExplicitLabel ? ExtractQuadraticClaims(input.Label) : [];
                var structured = input.Math ?? (datasetInputs.Count == 1 ? rootMath : null);

                // Validate invalid a = 0 in label/title claims.
                if (labelClaims.Any(c => c.InvalidZeroA))
                    return FailInconsistent("CHART_MATH_INVALID_EQUATION", $"Phương trình bậc hai ở dãy '{input.Label}' có hệ số a = 0 không hợp lệ.", [], preservedSeries);
                if (datasetInputs.Count == 1 && titleClaims.Any(c => c.InvalidZeroA))
                    return FailInconsistent("CHART_MATH_INVALID_EQUATION", "Phương trình bậc hai ở tiêu đề có hệ số a = 0 không hợp lệ.", [], preservedSeries);

                // Check title vs single-dataset label contradiction.
                if (datasetInputs.Count == 1 && titleClaims.Length == 1 && labelClaims.Length == 1)
                {
                    if (!EquationsAgree(titleClaims[0], labelClaims[0]))
                    {
                        return FailInconsistent(
                            "CHART_MATH_MISMATCH",
                            $"Mâu thuẫn công thức giữa tiêu đề ({titleClaims[0].CanonicalExpression}) và nhãn dữ liệu ({labelClaims[0].CanonicalExpression}).",
                            [],
                            preservedSeries);
                    }
                }

                // Check structured math spec semantic errors (a == 0 or expression mismatch) AFTER preservedSeries is built.
                if (structured?.SemanticError != null)
                    return FailInconsistent(structured.SemanticErrorCode!, structured.SemanticError, [], preservedSeries);

                // Check structured math spec vs dataset label contradiction.
                if (structured != null && labelClaims.Length == 1)
                {
                    if (!CoefficientsAgree(structured.A, structured.B, structured.C, labelClaims[0].A, labelClaims[0].B, labelClaims[0].C))
                    {
                        return FailInconsistent(
                            "CHART_MATH_MISMATCH",
                            $"Mâu thuẫn giữa đặc tả toán học ({FormatQuadratic(structured.A, structured.B, structured.C)}) và nhãn dữ liệu ({labelClaims[0].CanonicalExpression}).",
                            [],
                            preservedSeries);
                    }
                }

                // Resolve active quadratic claim for this series.
                double a = 0, b = 0, c = 0;
                double? explicitDomMin = null, explicitDomMax = null;
                string? claimSource = null;

                if (structured != null)
                {
                    if (Math.Abs(structured.A) <= ZeroCoefficientEpsilon)
                        return FailInconsistent("CHART_MATH_INVALID_EQUATION", "Hàm số bậc hai yêu cầu hệ số a khác 0.", [], preservedSeries);
                    a = structured.A; b = structured.B; c = structured.C;
                    explicitDomMin = structured.DomainMin;
                    explicitDomMax = structured.DomainMax;
                    claimSource = "structured_math";
                }
                else if (labelClaims.Length == 1)
                {
                    a = labelClaims[0].A; b = labelClaims[0].B; c = labelClaims[0].C;
                    claimSource = "dataset_label";
                }
                else if (datasetInputs.Count == 1 && labelClaims.Length == 0 && titleClaims.Length == 1)
                {
                    a = titleClaims[0].A; b = titleClaims[0].B; c = titleClaims[0].C;
                    claimSource = "chart_title";
                }

                if (claimSource == null)
                {
                    finalizedSeries.Add(new NormalizedSeries(input.Label, points, input.Style, null));
                    continue;
                }

                // Cannot validate a continuous quadratic curve on a categorical axis or bar chart.
                if (chartType == "bar" || xAxisMode == "category")
                    return FailInconsistent("CHART_MATH_CATEGORY_AXIS", "Đồ thị hàm số bậc hai không thể dựng trên trục danh mục hoặc biểu đồ cột.", [], preservedSeries);

                // Validate EVERY sample point against y = ax^2 + bx + c.
                var mismatches = new List<MathMismatchDetail>();
                foreach (var pt in points)
                {
                    var expectedY = EvaluateQuadratic(a, b, c, pt.X);
                    var residual = Math.Abs(pt.Y - expectedY);
                    var tolerance = Math.Max(AbsoluteMathTolerance, RelativeMathTolerance * Math.Max(1.0, Math.Abs(expectedY)));
                    if (residual > tolerance)
                        mismatches.Add(new MathMismatchDetail(pt.X, pt.Y, expectedY, residual));
                }

                var canonical = FormatQuadratic(a, b, c);
                if (mismatches.Count > 0)
                {
                    var first = mismatches[0];
                    return FailInconsistent(
                        "CHART_MATH_MISMATCH",
                        $"Dữ liệu mẫu mâu thuẫn với công thức {canonical}: tại x = {FmtNum(first.X)}, giá trị mẫu y = {FmtNum(first.ActualY)} khác giá trị tính toán {FmtNum(first.ExpectedY)} ({mismatches.Count}/{points.Length} điểm lệch).",
                        mismatches.ToArray(),
                        preservedSeries);
                }

                // Determine continuous plotting domain (must never be degenerate!).
                var sampleMinX = points.Min(p => p.X);
                var sampleMaxX = points.Max(p => p.X);
                double domMin, domMax;
                if (explicitDomMin.HasValue && explicitDomMax.HasValue)
                {
                    if (explicitDomMin.Value > sampleMinX + AbsoluteMathTolerance || explicitDomMax.Value < sampleMaxX - AbsoluteMathTolerance)
                        return FailInconsistent("CHART_MATH_DOMAIN_CLIPS_SAMPLES", "Miền xác định math.domain không bao phủ toàn bộ các điểm mẫu.", [], preservedSeries);
                    domMin = explicitDomMin.Value;
                    domMax = explicitDomMax.Value;
                }
                else
                {
                    domMin = opts.XMin.HasValue ? Math.Min(opts.XMin.Value, sampleMinX) : sampleMinX;
                    domMax = opts.XMax.HasValue ? Math.Max(opts.XMax.Value, sampleMaxX) : sampleMaxX;
                }

                if (domMax - domMin <= ZeroCoefficientEpsilon)
                {
                    return FailInconsistent(
                        "CHART_MATH_DEGENERATE_DOMAIN",
                        $"Không thể dựng đường cong {canonical} vì các điểm mẫu có cùng hoành độ và thiếu miền vẽ 'math.domain'.",
                        [],
                        preservedSeries);
                }

                var vx = -b / (2.0 * a);
                var vy = EvaluateQuadratic(a, b, c, vx);
                var quadSpec = new QuadraticSpec(a, b, c, domMin, domMax, vx, vy, a > 0, canonical, claimSource);
                finalizedSeries.Add(new NormalizedSeries(input.Label, points, input.Style, quadSpec));
                hasValidatedQuadratic = true;
            }

            var semanticMode = hasValidatedQuadratic ? ModeQuadraticFunction : ModeDataVisualization;
            var xAxis = new NormalizedAxis(
                xAxisMode == "category" ? "category" : "linear",
                opts.XTitle, opts.XMin, opts.XMax, opts.XSuggestedMin, opts.XSuggestedMax,
                opts.XBeginAtZero, opts.XShowGrid);
            var yAxis = new NormalizedAxis(
                "linear",
                opts.YTitle, opts.YMin, opts.YMax, opts.YSuggestedMin, opts.YSuggestedMax,
                opts.YBeginAtZero, opts.YShowGrid);

            var normalized = new NormalizedChart(
                chartType,
                semanticMode,
                xAxisMode,
                opts.Title,
                opts.Subtitle,
                opts.ShowLegend,
                opts.LegendPosition,
                xAxis,
                yAxis,
                finalizedSeries.ToArray(),
                renderLimitations.Distinct(StringComparer.Ordinal).ToArray());

            return new ChartNormalizationResult(
                OutcomeValidSupported,
                "VISUAL",
                "OK",
                semanticMode == ModeQuadraticFunction
                    ? "Đã chuẩn hóa và kiểm chứng đồ thị hàm số bậc hai."
                    : "Đã chuẩn hóa biểu đồ dữ liệu an toàn.",
                normalized,
                [],
                preservedSeries);
        }
    }

    public static double EvaluateQuadratic(double a, double b, double c, double x) => a * x * x + b * x + c;

    private static ChartNormalizationResult? PreScanTree(JsonElement el, int depth)
    {
        if (depth > MaxNestingDepth)
            return FailMalformed("CHART_LIMIT_EXCEEDED", $"Độ sâu JSON vượt quá giới hạn cho phép ({MaxNestingDepth}).");

        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var prop in el.EnumerateObject())
                {
                    if (!seen.Add(prop.Name))
                        return FailMalformed("CHART_DUPLICATE_KEY", $"Khóa JSON bị trùng lặp: '{prop.Name}'.");
                    if (ForbiddenPrototypeKeys.Contains(prop.Name))
                        return FailUnsafe("CHART_PROTOTYPE_KEY", $"Phát hiện khóa nguy hiểm '{prop.Name}'.");
                    if (ForbiddenCallbackKeys.Contains(prop.Name) || EventKeyPattern.IsMatch(prop.Name))
                        return FailUnsafe("CHART_CALLBACK_FORBIDDEN", $"Không cho phép callback hoặc trình xử lý sự kiện '{prop.Name}'.");
                    var childErr = PreScanTree(prop.Value, depth + 1);
                    if (childErr != null) return childErr;
                }
                return null;
            }
            case JsonValueKind.Array:
            {
                foreach (var item in el.EnumerateArray())
                {
                    var childErr = PreScanTree(item, depth + 1);
                    if (childErr != null) return childErr;
                }
                return null;
            }
            case JsonValueKind.String:
            {
                var text = el.GetString()!;
                if (UnsafeStringPattern.IsMatch(text))
                    return FailUnsafe("CHART_UNSAFE_VALUE", "Phát hiện nội dung nguy hiểm, mã nhúng hoặc liên kết ngoài trong biểu đồ.");
                return null;
            }
            default:
                return null;
        }
    }

    private sealed record ParsedOptions(
        string? Title,
        string? Subtitle,
        bool ShowLegend,
        string LegendPosition,
        string? ExplicitXAxisType,
        string? XTitle,
        double? XMin,
        double? XMax,
        double? XSuggestedMin,
        double? XSuggestedMax,
        bool XBeginAtZero,
        bool XShowGrid,
        string? YTitle,
        double? YMin,
        double? YMax,
        double? YSuggestedMin,
        double? YSuggestedMax,
        bool YBeginAtZero,
        bool YShowGrid,
        double? DefaultTension,
        double? DefaultBorderWidth,
        double? DefaultPointRadius,
        bool? DefaultFill);

    private static (ParsedOptions? Options, ChartNormalizationResult? Error) ParseOptions(
        JsonElement root, string chartType, List<string> limitations)
    {
        string? title = null, subtitle = null;
        bool showLegend = true;
        string legendPos = "top";
        string? xAxisType = null, xTitle = null, yTitle = null;
        double? xMin = null, xMax = null, xSugMin = null, xSugMax = null;
        double? yMin = null, yMax = null, ySugMin = null, ySugMax = null;
        bool xBeginAtZero = false, xShowGrid = true;
        bool yBeginAtZero = true, yShowGrid = true;
        double? defTension = null, defBorderWidth = null, defPointRadius = null;
        bool? defFill = null;

        if (!root.TryGetProperty("options", out var optionsEl))
        {
            return (new ParsedOptions(
                title, subtitle, showLegend, legendPos, xAxisType, xTitle,
                xMin, xMax, xSugMin, xSugMax, xBeginAtZero, xShowGrid,
                yTitle, yMin, yMax, ySugMin, ySugMax, yBeginAtZero, yShowGrid,
                defTension, defBorderWidth, defPointRadius, defFill), null);
        }

        if (optionsEl.ValueKind != JsonValueKind.Object)
            return (null, FailMalformed("CHART_INVALID_OPTIONS", "Trường 'options' phải là đối tượng JSON."));

        foreach (var prop in optionsEl.EnumerateObject())
        {
            if (!AllowedOptionsKeys.Contains(prop.Name))
                return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"Tùy chọn 'options.{prop.Name}' chưa được hỗ trợ."));
        }

        if (optionsEl.TryGetProperty("responsive", out var respEl) && !IsBool(respEl))
            return (null, FailMalformed("CHART_INVALID_OPTION", "options.responsive phải là boolean."));
        if (optionsEl.TryGetProperty("maintainAspectRatio", out var marEl) && !IsBool(marEl))
            return (null, FailMalformed("CHART_INVALID_OPTION", "options.maintainAspectRatio phải là boolean."));
        if (optionsEl.TryGetProperty("aspectRatio", out var arEl) && (!TryGetFiniteNumber(arEl, out var ar) || ar < 0.5 || ar > 4))
            return (null, FailMalformed("CHART_INVALID_OPTION", "options.aspectRatio phải nằm trong [0.5, 4]."));

        if (optionsEl.TryGetProperty("indexAxis", out var idxEl))
        {
            if (idxEl.ValueKind != JsonValueKind.String)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.indexAxis phải là chuỗi."));
            var idxVal = idxEl.GetString()!.Trim();
            if (idxVal == "y")
                return (null, FailUnsupported("CHART_UNSUPPORTED_INDEX_AXIS", "Trục ngang indexAxis='y' làm thay đổi hướng biểu đồ và chưa được hỗ trợ."));
            if (idxVal != "x")
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.indexAxis không hợp lệ."));
        }

        if (optionsEl.TryGetProperty("animation", out var animEl))
        {
            if (animEl.ValueKind == JsonValueKind.False) { /* ok */ }
            else if (animEl.ValueKind == JsonValueKind.True) { /* harmless in static SVG */ }
            else if (animEl.ValueKind == JsonValueKind.Object)
            {
                foreach (var p in animEl.EnumerateObject())
                {
                    if (!AllowedAnimationKeys.Contains(p.Name))
                        return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.animation.{p.Name} chưa được hỗ trợ."));
                    if (p.Name == "duration" && (!TryGetFiniteNumber(p.Value, out var dur) || dur < 0 || dur > 10000))
                        return (null, FailMalformed("CHART_INVALID_OPTION", "options.animation.duration không hợp lệ."));
                }
            }
            else return (null, FailMalformed("CHART_INVALID_OPTION", "options.animation không hợp lệ."));
        }

        if (optionsEl.TryGetProperty("interaction", out var interEl))
        {
            if (interEl.ValueKind != JsonValueKind.Object)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.interaction phải là đối tượng."));
            foreach (var p in interEl.EnumerateObject())
            {
                if (!AllowedInteractionKeys.Contains(p.Name))
                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.interaction.{p.Name} chưa được hỗ trợ."));
                if (p.Name == "mode" && (p.Value.ValueKind != JsonValueKind.String || !AllowedInteractionModes.Contains(p.Value.GetString()!)))
                    return (null, FailMalformed("CHART_INVALID_OPTION", "options.interaction.mode không hợp lệ."));
                if (p.Name == "intersect" && !IsBool(p.Value))
                    return (null, FailMalformed("CHART_INVALID_OPTION", "options.interaction.intersect phải là boolean."));
            }
        }

        if (optionsEl.TryGetProperty("layout", out var layoutEl))
        {
            if (layoutEl.ValueKind != JsonValueKind.Object)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.layout phải là đối tượng."));
            foreach (var p in layoutEl.EnumerateObject())
            {
                if (!AllowedLayoutKeys.Contains(p.Name))
                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.layout.{p.Name} chưa được hỗ trợ."));
                var padErr = ValidatePadding(p.Value, "options.layout.padding");
                if (padErr != null) return (null, padErr);
            }
        }

        if (optionsEl.TryGetProperty("elements", out var elemEl))
        {
            if (elemEl.ValueKind != JsonValueKind.Object)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements phải là đối tượng."));
            foreach (var p in elemEl.EnumerateObject())
            {
                if (!AllowedElementsKeys.Contains(p.Name))
                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.elements.{p.Name} chưa được hỗ trợ."));
                if (p.Value.ValueKind != JsonValueKind.Object)
                    return (null, FailMalformed("CHART_INVALID_OPTION", $"options.elements.{p.Name} phải là đối tượng."));
                if (p.Name == "line")
                {
                    foreach (var lp in p.Value.EnumerateObject())
                    {
                        if (!AllowedElementLineKeys.Contains(lp.Name))
                            return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.elements.line.{lp.Name} chưa được hỗ trợ."));
                        if (lp.Name == "tension")
                        {
                            if (!TryGetFiniteNumber(lp.Value, out var t) || t < 0 || t > 1)
                                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements.line.tension phải thuộc [0, 1]."));
                            defTension = t;
                        }
                        else if (lp.Name == "borderWidth")
                        {
                            if (!TryGetFiniteNumber(lp.Value, out var bw) || bw < 0 || bw > 12)
                                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements.line.borderWidth phải thuộc [0, 12]."));
                            defBorderWidth = bw;
                        }
                        else if (lp.Name == "fill")
                        {
                            if (!IsBool(lp.Value))
                                return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", "options.elements.line.fill chỉ hỗ trợ boolean."));
                            defFill = lp.Value.GetBoolean();
                        }
                        else if (lp.Name == "borderColor")
                        {
                            var colErr = ValidateColor(lp.Value, "options.elements.line.borderColor");
                            if (colErr != null) return (null, colErr);
                        }
                    }
                }
                else if (p.Name == "point")
                {
                    foreach (var pp in p.Value.EnumerateObject())
                    {
                        if (!AllowedElementPointKeys.Contains(pp.Name))
                            return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.elements.point.{pp.Name} chưa được hỗ trợ."));
                        if (pp.Name == "radius")
                        {
                            if (!TryGetFiniteNumber(pp.Value, out var r) || r < 0 || r > 12)
                                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements.point.radius phải thuộc [0, 12]."));
                            defPointRadius = r;
                        }
                        else if (pp.Name == "hoverRadius")
                        {
                            if (!TryGetFiniteNumber(pp.Value, out var hr) || hr < 0 || hr > 16)
                                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements.point.hoverRadius phải thuộc [0, 16]."));
                        }
                        else if (pp.Name == "pointStyle")
                        {
                            if (pp.Value.ValueKind != JsonValueKind.String || !AllowedPointStyles.Contains(pp.Value.GetString()!))
                                return (null, FailMalformed("CHART_INVALID_OPTION", "options.elements.point.pointStyle không hợp lệ."));
                        }
                        else
                        {
                            var colErr = ValidateColor(pp.Value, $"options.elements.point.{pp.Name}");
                            if (colErr != null) return (null, colErr);
                        }
                    }
                }
            }
        }

        if (optionsEl.TryGetProperty("plugins", out var pluginsEl))
        {
            if (pluginsEl.ValueKind != JsonValueKind.Object)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.plugins phải là đối tượng."));
            foreach (var p in pluginsEl.EnumerateObject())
            {
                if (!AllowedPluginsKeys.Contains(p.Name))
                    return (null, FailUnsupported("CHART_UNSUPPORTED_PLUGIN", $"Plugin '{p.Name}' chưa được bộ dựng an toàn hỗ trợ."));
                if (p.Value.ValueKind != JsonValueKind.Object)
                    return (null, FailMalformed("CHART_INVALID_OPTION", $"options.plugins.{p.Name} phải là đối tượng."));

                if (p.Name is "title" or "subtitle")
                {
                    var parsedTitle = ParseTitleObject(p.Value, $"options.plugins.{p.Name}");
                    if (parsedTitle.Error != null) return (null, parsedTitle.Error);
                    if (p.Name == "title" && parsedTitle.Display) title = parsedTitle.Text;
                    if (p.Name == "subtitle" && parsedTitle.Display) subtitle = parsedTitle.Text;
                }
                else if (p.Name == "legend")
                {
                    foreach (var lp in p.Value.EnumerateObject())
                    {
                        if (!AllowedLegendKeys.Contains(lp.Name))
                            return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.plugins.legend.{lp.Name} chưa được hỗ trợ."));
                        if (lp.Name == "display")
                        {
                            if (!IsBool(lp.Value)) return (null, FailMalformed("CHART_INVALID_OPTION", "legend.display phải là boolean."));
                            showLegend = lp.Value.GetBoolean();
                        }
                        else if (lp.Name == "position")
                        {
                            if (lp.Value.ValueKind != JsonValueKind.String || lp.Value.GetString() is not ("top" or "bottom" or "left" or "right"))
                                return (null, FailMalformed("CHART_INVALID_OPTION", "legend.position không hợp lệ."));
                            legendPos = lp.Value.GetString()!;
                        }
                        else if (lp.Name == "align")
                        {
                            if (lp.Value.ValueKind != JsonValueKind.String || lp.Value.GetString() is not ("start" or "center" or "end"))
                                return (null, FailMalformed("CHART_INVALID_OPTION", "legend.align không hợp lệ."));
                        }
                        else if (lp.Name == "labels")
                        {
                            if (lp.Value.ValueKind != JsonValueKind.Object)
                                return (null, FailMalformed("CHART_INVALID_OPTION", "legend.labels phải là đối tượng."));
                            foreach (var llp in lp.Value.EnumerateObject())
                            {
                                if (!AllowedLegendLabelsKeys.Contains(llp.Name))
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"legend.labels.{llp.Name} chưa được hỗ trợ."));
                                if (llp.Name == "color")
                                {
                                    var colErr = ValidateColor(llp.Value, "legend.labels.color");
                                    if (colErr != null) return (null, colErr);
                                }
                                else if (llp.Name is "boxWidth" or "padding")
                                {
                                    if (!TryGetFiniteNumber(llp.Value, out var n) || n < 0 || n > 100)
                                        return (null, FailMalformed("CHART_INVALID_OPTION", $"legend.labels.{llp.Name} không hợp lệ."));
                                }
                                else if (llp.Name == "usePointStyle" && !IsBool(llp.Value))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "legend.labels.usePointStyle phải là boolean."));
                                else if (llp.Name == "font")
                                {
                                    var fontErr = ValidateFont(llp.Value, "legend.labels.font");
                                    if (fontErr != null) return (null, fontErr);
                                }
                            }
                        }
                    }
                }
                else if (p.Name == "tooltip")
                {
                    foreach (var tp in p.Value.EnumerateObject())
                    {
                        if (!AllowedTooltipKeys.Contains(tp.Name))
                            return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"options.plugins.tooltip.{tp.Name} chưa được hỗ trợ."));
                        if (tp.Name is "enabled" or "intersect" && !IsBool(tp.Value))
                            return (null, FailMalformed("CHART_INVALID_OPTION", $"tooltip.{tp.Name} phải là boolean."));
                        if (tp.Name == "mode" && (tp.Value.ValueKind != JsonValueKind.String || !AllowedInteractionModes.Contains(tp.Value.GetString()!)))
                            return (null, FailMalformed("CHART_INVALID_OPTION", "tooltip.mode không hợp lệ."));
                    }
                }
            }
        }

        if (optionsEl.TryGetProperty("scales", out var scalesEl))
        {
            if (scalesEl.ValueKind != JsonValueKind.Object)
                return (null, FailMalformed("CHART_INVALID_OPTION", "options.scales phải là đối tượng."));
            foreach (var sp in scalesEl.EnumerateObject())
            {
                if (!AllowedScalesKeys.Contains(sp.Name))
                    return (null, FailUnsupported("CHART_UNSUPPORTED_SCALE", $"Trục tọa độ 'scales.{sp.Name}' (trục phụ/cực) chưa được hỗ trợ."));
                if (sp.Value.ValueKind != JsonValueKind.Object)
                    return (null, FailMalformed("CHART_INVALID_OPTION", $"options.scales.{sp.Name} phải là đối tượng."));

                var isX = sp.Name == "x";
                foreach (var ap in sp.Value.EnumerateObject())
                {
                    if (!AllowedAxisKeys.Contains(ap.Name))
                        return (null, FailUnsupported("CHART_UNSUPPORTED_SCALE_OPTION", $"Thuộc tính trục 'scales.{sp.Name}.{ap.Name}' chưa được hỗ trợ."));

                    switch (ap.Name)
                    {
                        case "type":
                            if (ap.Value.ValueKind != JsonValueKind.String)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.type phải là chuỗi."));
                            var st = ap.Value.GetString()!.Trim();
                            if (isX)
                            {
                                if (st is not ("linear" or "category"))
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_SCALE_TYPE", $"Kiểu trục X '{st}' chưa được hỗ trợ."));
                                xAxisType = st;
                            }
                            else
                            {
                                if (st != "linear")
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_SCALE_TYPE", $"Kiểu trục Y '{st}' chưa được hỗ trợ."));
                            }
                            break;
                        case "display":
                            if (!IsBool(ap.Value))
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.display phải là boolean."));
                            if (!ap.Value.GetBoolean())
                                return (null, FailUnsupported("CHART_UNSUPPORTED_HIDDEN_AXIS", $"Ẩn trục '{sp.Name}' làm sai lệch đọc tọa độ và không được hỗ trợ."));
                            break;
                        case "stacked":
                            if (!IsBool(ap.Value))
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.stacked phải là boolean."));
                            if (ap.Value.GetBoolean())
                                return (null, FailUnsupported("CHART_UNSUPPORTED_STACKED", "Chế độ xếp chồng (stacked: true) chưa được hỗ trợ."));
                            break;
                        case "reverse":
                            if (!IsBool(ap.Value))
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.reverse phải là boolean."));
                            if (ap.Value.GetBoolean())
                                return (null, FailUnsupported("CHART_UNSUPPORTED_REVERSED_AXIS", "Đảo ngược trục tọa độ (reverse: true) chưa được hỗ trợ."));
                            break;
                        case "position":
                            if (ap.Value.ValueKind != JsonValueKind.String)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.position phải là chuỗi."));
                            var pos = ap.Value.GetString()!.Trim();
                            if ((isX && pos is not ("bottom" or "center")) || (!isX && pos is not ("left" or "center")))
                                return (null, FailUnsupported("CHART_UNSUPPORTED_AXIS_POSITION", $"Vị trí trục '{pos}' chưa được hỗ trợ."));
                            break;
                        case "title":
                            if (ap.Value.ValueKind != JsonValueKind.Object)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.title phải là đối tượng."));
                            var axisTitle = ParseTitleObject(ap.Value, $"scales.{sp.Name}.title");
                            if (axisTitle.Error != null) return (null, axisTitle.Error);
                            if (axisTitle.Display)
                            {
                                if (isX) xTitle = axisTitle.Text;
                                else yTitle = axisTitle.Text;
                            }
                            break;
                        case "min":
                        case "max":
                        case "suggestedMin":
                        case "suggestedMax":
                            if (!TryGetFiniteNumber(ap.Value, out var boundVal))
                                return (null, FailMalformed("CHART_INVALID_NUMBER", $"scales.{sp.Name}.{ap.Name} phải là số hữu hạn."));
                            if (isX)
                            {
                                if (ap.Name == "min") xMin = boundVal;
                                else if (ap.Name == "max") xMax = boundVal;
                                else if (ap.Name == "suggestedMin") xSugMin = boundVal;
                                else xSugMax = boundVal;
                            }
                            else
                            {
                                if (ap.Name == "min") yMin = boundVal;
                                else if (ap.Name == "max") yMax = boundVal;
                                else if (ap.Name == "suggestedMin") ySugMin = boundVal;
                                else ySugMax = boundVal;
                            }
                            break;
                        case "beginAtZero":
                            if (!IsBool(ap.Value))
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.beginAtZero phải là boolean."));
                            if (isX) xBeginAtZero = ap.Value.GetBoolean();
                            else yBeginAtZero = ap.Value.GetBoolean();
                            break;
                        case "ticks":
                            if (ap.Value.ValueKind != JsonValueKind.Object)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.ticks phải là đối tượng."));
                            foreach (var tp in ap.Value.EnumerateObject())
                            {
                                if (!AllowedTicksKeys.Contains(tp.Name))
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"scales.{sp.Name}.ticks.{tp.Name} chưa được hỗ trợ."));
                                if (tp.Name == "stepSize" && (!TryGetFiniteNumber(tp.Value, out var ss) || ss <= 0))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "ticks.stepSize phải là số dương."));
                                else if (tp.Name == "maxTicksLimit" && (!TryGetFiniteNumber(tp.Value, out var mt) || mt < 2 || mt > 20))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "ticks.maxTicksLimit phải thuộc [2, 20]."));
                                else if (tp.Name == "precision" && (!TryGetFiniteNumber(tp.Value, out var pr) || pr < 0 || pr > 6))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "ticks.precision phải thuộc [0, 6]."));
                                else if (tp.Name == "display" && !IsBool(tp.Value))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "ticks.display phải là boolean."));
                                else if (tp.Name == "color")
                                {
                                    var colErr = ValidateColor(tp.Value, $"scales.{sp.Name}.ticks.color");
                                    if (colErr != null) return (null, colErr);
                                }
                                else if (tp.Name == "font")
                                {
                                    var fontErr = ValidateFont(tp.Value, $"scales.{sp.Name}.ticks.font");
                                    if (fontErr != null) return (null, fontErr);
                                }
                            }
                            break;
                        case "grid":
                            if (ap.Value.ValueKind != JsonValueKind.Object)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.grid phải là đối tượng."));
                            foreach (var gp in ap.Value.EnumerateObject())
                            {
                                if (!AllowedGridKeys.Contains(gp.Name))
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"scales.{sp.Name}.grid.{gp.Name} chưa được hỗ trợ."));
                                if (gp.Name == "display")
                                {
                                    if (!IsBool(gp.Value)) return (null, FailMalformed("CHART_INVALID_OPTION", "grid.display phải là boolean."));
                                    if (isX) xShowGrid = gp.Value.GetBoolean();
                                    else yShowGrid = gp.Value.GetBoolean();
                                }
                                else if (gp.Name == "drawBorder" && !IsBool(gp.Value))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "grid.drawBorder phải là boolean."));
                                else if (gp.Name == "lineWidth" && (!TryGetFiniteNumber(gp.Value, out var lw) || lw < 0 || lw > 8))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "grid.lineWidth không hợp lệ."));
                                else if (gp.Name == "color")
                                {
                                    var colErr = ValidateColor(gp.Value, $"scales.{sp.Name}.grid.color");
                                    if (colErr != null) return (null, colErr);
                                }
                            }
                            break;
                        case "border":
                            if (ap.Value.ValueKind != JsonValueKind.Object)
                                return (null, FailMalformed("CHART_INVALID_OPTION", $"scales.{sp.Name}.border phải là đối tượng."));
                            foreach (var bp in ap.Value.EnumerateObject())
                            {
                                if (!AllowedBorderKeys.Contains(bp.Name))
                                    return (null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"scales.{sp.Name}.border.{bp.Name} chưa được hỗ trợ."));
                                if (bp.Name == "display" && !IsBool(bp.Value))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "border.display phải là boolean."));
                                else if (bp.Name == "width" && (!TryGetFiniteNumber(bp.Value, out var bw) || bw < 0 || bw > 8))
                                    return (null, FailMalformed("CHART_INVALID_OPTION", "border.width không hợp lệ."));
                                else if (bp.Name == "color")
                                {
                                    var colErr = ValidateColor(bp.Value, $"scales.{sp.Name}.border.color");
                                    if (colErr != null) return (null, colErr);
                                }
                            }
                            break;
                    }
                }
            }
        }

        if (xMin.HasValue && xMax.HasValue && xMin.Value >= xMax.Value)
            return (null, FailMalformed("CHART_INVALID_BOUNDS", "scales.x.min phải nhỏ hơn scales.x.max."));
        if (yMin.HasValue && yMax.HasValue && yMin.Value >= yMax.Value)
            return (null, FailMalformed("CHART_INVALID_BOUNDS", "scales.y.min phải nhỏ hơn scales.y.max."));

        if (defTension is > 0)
            limitations.Add("Đã bỏ qua thuộc tính làm cong thẩm mỹ (tension) để đảm bảo trung thực dữ liệu và toán học.");
        if (defFill == true)
            limitations.Add("Vùng tô diện tích (fill: true) không hiển thị trong chế độ SVG tĩnh.");

        return (new ParsedOptions(
            title, subtitle, showLegend, legendPos, xAxisType, xTitle,
            xMin, xMax, xSugMin, xSugMax, xBeginAtZero, xShowGrid,
            yTitle, yMin, yMax, ySugMin, ySugMax, yBeginAtZero, yShowGrid,
            defTension, defBorderWidth, defPointRadius, defFill), null);
    }

    private sealed record RawDatasetInput(
        string Label,
        bool HasExplicitLabel,
        JsonElement PointsElement,
        NormalizedSeriesStyle Style,
        QuadraticSpecInput? Math);

    private static (NormalizedSeriesStyle? Style, ChartNormalizationResult? Error) ParseDatasetStyle(
        JsonElement ds,
        string chartType,
        int pointCount,
        double? defaultTension,
        double? defaultBorderWidth,
        double? defaultPointRadius,
        bool? defaultFill,
        List<string> limitations)
    {
        string? borderColor = null;
        string? backgroundColor = null;
        string[]? backgroundColors = null;
        double borderWidth = defaultBorderWidth ?? 2.0;
        double pointRadius = defaultPointRadius ?? 4.0;
        bool showLine = chartType == "line";
        double? tension = defaultTension;
        double[]? borderDash = null;
        bool fill = defaultFill ?? false;

        if (ds.TryGetProperty("borderColor", out var bcEl))
        {
            if (bcEl.ValueKind == JsonValueKind.Array)
            {
                var err = ValidateColorArray(bcEl, pointCount, "borderColor", out var arr);
                if (err != null) return (null, err);
                borderColor = arr![0];
            }
            else
            {
                var err = ValidateColor(bcEl, "borderColor");
                if (err != null) return (null, err);
                borderColor = bcEl.GetString()!.Trim();
            }
        }

        if (ds.TryGetProperty("backgroundColor", out var bgEl))
        {
            if (bgEl.ValueKind == JsonValueKind.Array)
            {
                var err = ValidateColorArray(bgEl, pointCount, "backgroundColor", out backgroundColors);
                if (err != null) return (null, err);
                backgroundColor = backgroundColors![0];
            }
            else
            {
                var err = ValidateColor(bgEl, "backgroundColor");
                if (err != null) return (null, err);
                backgroundColor = bgEl.GetString()!.Trim();
            }
        }

        if (ds.TryGetProperty("pointBackgroundColor", out var pbgEl))
        {
            if (pbgEl.ValueKind == JsonValueKind.Array)
            {
                var err = ValidateColorArray(pbgEl, pointCount, "pointBackgroundColor", out _);
                if (err != null) return (null, err);
            }
            else
            {
                var err = ValidateColor(pbgEl, "pointBackgroundColor");
                if (err != null) return (null, err);
            }
        }

        if (ds.TryGetProperty("pointBorderColor", out var pbcEl))
        {
            if (pbcEl.ValueKind == JsonValueKind.Array)
            {
                var err = ValidateColorArray(pbcEl, pointCount, "pointBorderColor", out _);
                if (err != null) return (null, err);
            }
            else
            {
                var err = ValidateColor(pbcEl, "pointBorderColor");
                if (err != null) return (null, err);
            }
        }

        if (ds.TryGetProperty("borderWidth", out var bwEl))
        {
            if (!TryGetFiniteNumber(bwEl, out borderWidth) || borderWidth < 0 || borderWidth > 12)
                return (null, FailMalformed("CHART_INVALID_STYLE", "borderWidth phải là số trong [0, 12]."));
        }

        if (ds.TryGetProperty("pointRadius", out var prEl))
        {
            if (prEl.ValueKind == JsonValueKind.Array)
            {
                var len = prEl.GetArrayLength();
                if (len < 1 || len > pointCount)
                    return (null, FailMalformed("CHART_INVALID_STYLE", "Mảng pointRadius vượt kích thước dữ liệu."));
                double firstR = 4.0;
                var idx = 0;
                foreach (var item in prEl.EnumerateArray())
                {
                    if (!TryGetFiniteNumber(item, out var rv) || rv < 0 || rv > 12)
                        return (null, FailMalformed("CHART_INVALID_STYLE", "pointRadius phải nằm trong [0, 12]."));
                    if (idx++ == 0) firstR = rv;
                }
                pointRadius = firstR;
            }
            else if (!TryGetFiniteNumber(prEl, out pointRadius) || pointRadius < 0 || pointRadius > 12)
            {
                return (null, FailMalformed("CHART_INVALID_STYLE", "pointRadius phải nằm trong [0, 12]."));
            }
        }

        if (ds.TryGetProperty("pointHoverRadius", out var phrEl))
        {
            if (!TryGetFiniteNumber(phrEl, out var hr) || hr < 0 || hr > 16)
                return (null, FailMalformed("CHART_INVALID_STYLE", "pointHoverRadius phải nằm trong [0, 16]."));
        }

        if (ds.TryGetProperty("pointStyle", out var psEl))
        {
            if (psEl.ValueKind != JsonValueKind.String || !AllowedPointStyles.Contains(psEl.GetString()!))
                return (null, FailMalformed("CHART_INVALID_STYLE", "pointStyle không hợp lệ."));
        }

        if (ds.TryGetProperty("showLine", out var slEl))
        {
            if (!IsBool(slEl))
                return (null, FailMalformed("CHART_INVALID_STYLE", "showLine phải là boolean."));
            showLine = slEl.GetBoolean();
        }

        if (ds.TryGetProperty("tension", out var tEl))
        {
            if (!TryGetFiniteNumber(tEl, out var tv) || tv < 0 || tv > 1)
                return (null, FailMalformed("CHART_INVALID_STYLE", "tension phải nằm trong [0, 1]."));
            tension = tv;
            if (tv > 0)
                limitations.Add("Đã bỏ qua thuộc tính làm cong thẩm mỹ (tension) để đảm bảo trung thực dữ liệu và toán học.");
        }

        if (ds.TryGetProperty("fill", out var fillEl))
        {
            if (!IsBool(fillEl))
                return (null, FailUnsupported("CHART_UNSUPPORTED_FILL", "Thuộc tính 'fill' dạng đối tượng hoặc đích chuỗi chưa được hỗ trợ."));
            fill = fillEl.GetBoolean();
            if (fill)
                limitations.Add("Vùng tô diện tích (fill: true) không hiển thị trong chế độ SVG tĩnh.");
        }

        if (ds.TryGetProperty("borderDash", out var dashEl))
        {
            if (dashEl.ValueKind != JsonValueKind.Array || dashEl.GetArrayLength() > 4)
                return (null, FailMalformed("CHART_INVALID_STYLE", "borderDash phải là mảng tối đa 4 số không âm."));
            var dashes = new List<double>();
            foreach (var item in dashEl.EnumerateArray())
            {
                if (!TryGetFiniteNumber(item, out var dv) || dv < 0 || dv > 40)
                    return (null, FailMalformed("CHART_INVALID_STYLE", "Phần tử borderDash phải thuộc [0, 40]."));
                dashes.Add(dv);
            }
            borderDash = dashes.ToArray();
        }

        if (ds.TryGetProperty("order", out var ordEl))
        {
            if (!TryGetFiniteNumber(ordEl, out var ov) || ov < -100 || ov > 100 || Math.Abs(ov - Math.Truncate(ov)) > 1e-9)
                return (null, FailMalformed("CHART_INVALID_STYLE", "order phải là số nguyên trong [-100, 100]."));
        }

        return (new NormalizedSeriesStyle(
            borderColor, backgroundColor, backgroundColors,
            borderWidth, pointRadius, showLine, tension, borderDash, fill), null);
    }

    private sealed record QuadraticSpecInput(
        double A,
        double B,
        double C,
        double? DomainMin,
        double? DomainMax,
        string? SemanticErrorCode = null,
        string? SemanticError = null);

    private static (QuadraticSpecInput? Spec, ChartNormalizationResult? Error) ParseStructuredMathSpec(JsonElement el, string path)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}' phải là đối tượng JSON."));

        foreach (var p in el.EnumerateObject())
        {
            if (!AllowedMathSpecKeys.Contains(p.Name))
                return (null, FailUnsupported("CHART_UNSUPPORTED_MATH_SPEC", $"Thuộc tính '{path}.{p.Name}' chưa được hỗ trợ."));
        }

        if (!el.TryGetProperty("kind", out var kindEl) || kindEl.ValueKind != JsonValueKind.String)
            return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.kind' là bắt buộc."));
        var kind = kindEl.GetString()!.Trim();
        if (kind != "quadratic")
            return (null, FailUnsupported("CHART_UNSUPPORTED_MATH_KIND", $"Dạng hàm số '{kind}' chưa được hỗ trợ (hiện hỗ trợ 'quadratic')."));

        if (!el.TryGetProperty("a", out var aEl) || !TryGetFiniteNumber(aEl, out var a) || Math.Abs(a) > MaxCoefficientMagnitude)
            return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.a' phải là số hữu hạn hợp lệ."));

        double b = 0, c = 0;
        if (el.TryGetProperty("b", out var bEl) && (!TryGetFiniteNumber(bEl, out b) || Math.Abs(b) > MaxCoefficientMagnitude))
            return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.b' phải là số hữu hạn hợp lệ."));
        if (el.TryGetProperty("c", out var cEl) && (!TryGetFiniteNumber(cEl, out c) || Math.Abs(c) > MaxCoefficientMagnitude))
            return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.c' phải là số hữu hạn hợp lệ."));

        double? domMin = null, domMax = null;
        if (el.TryGetProperty("domain", out var domEl))
        {
            if (domEl.ValueKind != JsonValueKind.Array || domEl.GetArrayLength() != 2)
                return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.domain' phải là cặp [xMin, xMax]."));
            var items = domEl.EnumerateArray().ToArray();
            if (!TryGetFiniteNumber(items[0], out var d0) || !TryGetFiniteNumber(items[1], out var d1) || d0 >= d1)
                return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.domain' phải có xMin < xMax hữu hạn."));
            domMin = d0;
            domMax = d1;
        }

        if (el.TryGetProperty("variable", out var varEl))
        {
            if (varEl.ValueKind != JsonValueKind.String || varEl.GetString()!.Trim() != "x")
                return (null, FailUnsupported("CHART_UNSUPPORTED_MATH_VARIABLE", "Hiện chỉ hỗ trợ biến độc lập 'x'."));
        }

        string? semanticErrCode = null;
        string? semanticErr = null;
        if (Math.Abs(a) <= ZeroCoefficientEpsilon)
        {
            semanticErrCode = "CHART_MATH_INVALID_EQUATION";
            semanticErr = "Đặc tả hàm số bậc hai có hệ số a = 0 không hợp lệ.";
        }
        else if (el.TryGetProperty("expression", out var exprEl))
        {
            if (exprEl.ValueKind != JsonValueKind.String || !IsSafeText(exprEl.GetString()!))
                return (null, FailMalformed("CHART_INVALID_MATH_SPEC", $"'{path}.expression' không hợp lệ."));
            var claims = ExtractQuadraticClaims(exprEl.GetString()!);
            if (claims.Length != 1 || claims[0].InvalidZeroA || !CoefficientsAgree(a, b, c, claims[0].A, claims[0].B, claims[0].C))
            {
                semanticErrCode = "CHART_MATH_MISMATCH";
                semanticErr = $"Biểu thức '{exprEl.GetString()}' mâu thuẫn với hệ số (a, b, c) đã khai báo.";
            }
        }

        return (new QuadraticSpecInput(a, b, c, domMin, domMax, semanticErrCode, semanticErr), null);
    }

    private static (bool Display, string? Text, ChartNormalizationResult? Error) ParseTitleObject(JsonElement el, string path)
    {
        bool display = true;
        string? text = null;
        foreach (var p in el.EnumerateObject())
        {
            if (!AllowedTitleKeys.Contains(p.Name))
                return (false, null, FailUnsupported("CHART_UNSUPPORTED_OPTION", $"{path}.{p.Name} chưa được hỗ trợ."));
            switch (p.Name)
            {
                case "display":
                    if (!IsBool(p.Value)) return (false, null, FailMalformed("CHART_INVALID_OPTION", $"{path}.display phải là boolean."));
                    display = p.Value.GetBoolean();
                    break;
                case "text":
                    if (p.Value.ValueKind == JsonValueKind.String)
                    {
                        var s = p.Value.GetString()!;
                        if (!IsSafeText(s)) return (false, null, FailMalformed("CHART_INVALID_LABEL", $"{path}.text không hợp lệ."));
                        text = s.Trim();
                    }
                    else if (p.Value.ValueKind == JsonValueKind.Array && p.Value.GetArrayLength() is >= 1 and <= 3)
                    {
                        var parts = new List<string>();
                        foreach (var item in p.Value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String || !IsSafeText(item.GetString()!))
                                return (false, null, FailMalformed("CHART_INVALID_LABEL", $"{path}.text chứa dòng không hợp lệ."));
                            parts.Add(item.GetString()!.Trim());
                        }
                        text = string.Join(" ", parts);
                        if (text.Length > MaxTextLength)
                            return (false, null, FailMalformed("CHART_INVALID_LABEL", $"{path}.text vượt giới hạn ký tự."));
                    }
                    else
                    {
                        return (false, null, FailMalformed("CHART_INVALID_LABEL", $"{path}.text phải là chuỗi hợp lệ."));
                    }
                    break;
                case "color":
                    var colErr = ValidateColor(p.Value, $"{path}.color");
                    if (colErr != null) return (false, null, colErr);
                    break;
                case "align":
                    if (p.Value.ValueKind != JsonValueKind.String || p.Value.GetString() is not ("start" or "center" or "end"))
                        return (false, null, FailMalformed("CHART_INVALID_OPTION", $"{path}.align không hợp lệ."));
                    break;
                case "font":
                    var fontErr = ValidateFont(p.Value, $"{path}.font");
                    if (fontErr != null) return (false, null, fontErr);
                    break;
                case "padding":
                    var padErr = ValidatePadding(p.Value, $"{path}.padding");
                    if (padErr != null) return (false, null, padErr);
                    break;
            }
        }
        return (display, text, null);
    }

    private static ChartNormalizationResult? ValidatePadding(JsonElement el, string path)
    {
        if (el.ValueKind == JsonValueKind.Number)
        {
            if (!TryGetFiniteNumber(el, out var p) || p < 0 || p > 200)
                return FailMalformed("CHART_INVALID_OPTION", $"{path} phải thuộc [0, 200].");
            return null;
        }
        if (el.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in el.EnumerateObject())
            {
                if (!AllowedPaddingKeys.Contains(prop.Name))
                    return FailUnsupported("CHART_UNSUPPORTED_OPTION", $"{path}.{prop.Name} chưa được hỗ trợ.");
                if (!TryGetFiniteNumber(prop.Value, out var v) || v < 0 || v > 200)
                    return FailMalformed("CHART_INVALID_OPTION", $"{path}.{prop.Name} phải thuộc [0, 200].");
            }
            return null;
        }
        return FailMalformed("CHART_INVALID_OPTION", $"{path} không hợp lệ.");
    }

    private static ChartNormalizationResult? ValidateFont(JsonElement el, string path)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return FailMalformed("CHART_INVALID_OPTION", $"{path} phải là đối tượng.");
        foreach (var p in el.EnumerateObject())
        {
            if (!AllowedFontKeys.Contains(p.Name))
                return FailUnsupported("CHART_UNSUPPORTED_OPTION", $"{path}.{p.Name} chưa được hỗ trợ.");
            if (p.Name == "size" && (!TryGetFiniteNumber(p.Value, out var sz) || sz < 8 || sz > 36))
                return FailMalformed("CHART_INVALID_OPTION", $"{path}.size phải thuộc [8, 36].");
            else if (p.Name == "weight")
            {
                var ok = (p.Value.ValueKind == JsonValueKind.String && p.Value.GetString() is "normal" or "bold" or "lighter" or "bolder")
                    || (TryGetFiniteNumber(p.Value, out var wn) && wn >= 100 && wn <= 900);
                if (!ok) return FailMalformed("CHART_INVALID_OPTION", $"{path}.weight không hợp lệ.");
            }
            else if (p.Name == "style" && (p.Value.ValueKind != JsonValueKind.String || p.Value.GetString() is not ("normal" or "italic")))
                return FailMalformed("CHART_INVALID_OPTION", $"{path}.style không hợp lệ.");
            else if (p.Name == "family" && (p.Value.ValueKind != JsonValueKind.String || !FontFamilyPattern.IsMatch(p.Value.GetString()!)))
                return FailMalformed("CHART_INVALID_OPTION", $"{path}.family không hợp lệ.");
        }
        return null;
    }

    private static ChartNormalizationResult? ValidateColor(JsonElement el, string path)
    {
        if (el.ValueKind != JsonValueKind.String)
            return FailMalformed("CHART_INVALID_STYLE", $"Màu '{path}' phải là chuỗi.");
        var value = el.GetString()!.Trim();
        if (value.Length is 0 or > 48)
            return FailMalformed("CHART_INVALID_STYLE", $"Màu '{path}' không hợp lệ.");
        if (HexColorPattern.IsMatch(value) || RgbColorPattern.IsMatch(value) || HslColorPattern.IsMatch(value) || AllowedNamedColors.Contains(value))
            return null;
        return FailMalformed("CHART_INVALID_STYLE", $"Định dạng màu '{path}' không nằm trong danh sách an toàn.");
    }

    private static ChartNormalizationResult? ValidateColorArray(JsonElement el, int maxCount, string path, out string[]? colors)
    {
        colors = null;
        var len = el.GetArrayLength();
        if (len < 1 || len > Math.Max(maxCount, MaxPointsPerDataset))
            return FailMalformed("CHART_INVALID_STYLE", $"Mảng màu '{path}' có kích thước không hợp lệ.");
        var result = new List<string>(len);
        foreach (var item in el.EnumerateArray())
        {
            var err = ValidateColor(item, path);
            if (err != null) return err;
            result.Add(item.GetString()!.Trim());
        }
        colors = result.ToArray();
        return null;
    }

    private static bool TryParseAllNumericLabels(JsonElement[] labels, out double[] values)
    {
        values = new double[labels.Length];
        for (var i = 0; i < labels.Length; i++)
        {
            if (labels[i].ValueKind == JsonValueKind.Number && TryGetFiniteNumber(labels[i], out var n))
            {
                values[i] = n;
            }
            else if (labels[i].ValueKind == JsonValueKind.String)
            {
                var raw = labels[i].GetString()!.Trim().Replace('−', '-').Replace(',', '.');
                if (StrictNumericStringPattern.IsMatch(raw)
                    && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    && double.IsFinite(parsed) && Math.Abs(parsed) <= MaxNumberMagnitude)
                {
                    values[i] = parsed;
                }
                else return false;
            }
            else return false;
        }
        return true;
    }

    private static ParsedQuadraticClaim[] ExtractQuadraticClaims(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextLength) return [];
        var normalized = text
            .Replace('−', '-')
            .Replace('–', '-')
            .Replace('—', '-')
            .Replace("^{2}", "^2")
            .Replace("²", "^2")
            .Replace("³", "^3")
            .Replace("\\cdot", "*")
            .Replace("×", "*")
            .Replace("$", "");
        normalized = DecimalCommaPattern.Replace(normalized, "$1.$2");
        normalized = LatexFracPattern.Replace(normalized, "$1/$2");
        normalized = RationalParenPattern.Replace(normalized, "$1/$2");

        var claims = new List<ParsedQuadraticClaim>();
        foreach (Match match in EquationCandidatePattern.Matches(normalized))
        {
            var rhsRaw = match.Groups[1].Value.Trim();
            // Stop at trailing natural-language clauses (e.g., "và y = ...", "(parabol)", "trên ...")
            var rhsTrimmed = TrimToMathExpression(rhsRaw);
            if (string.IsNullOrWhiteSpace(rhsTrimmed)) continue;
            var parsed = ParseQuadraticRhs(rhsTrimmed);
            if (parsed != null) claims.Add(parsed);
        }
        return claims.ToArray();
    }

    private static string TrimToMathExpression(string rhs)
    {
        var sb = new System.Text.StringBuilder();
        var i = 0;
        while (i < rhs.Length)
        {
            var ch = rhs[i];
            if (ch is '(' or ')' or '[' or ']' or ',' or ':' or ';' or '!' or '?') break;
            if (char.IsLetter(ch))
            {
                // Only allow the single variable 'x' (case-insensitive) when not part of a longer word.
                var start = i;
                while (i < rhs.Length && char.IsLetter(rhs[i])) i++;
                var word = rhs[start..i];
                if (word.Equals("x", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append('x');
                    continue;
                }
                // Non-x word: if it looks like a math function (sin/cos/tan/sqrt/log/ln/exp/abs), keep it so parser rejects non-polynomial!
                if (word.ToLowerInvariant() is "sin" or "cos" or "tan" or "sqrt" or "log" or "ln" or "exp" or "abs")
                {
                    sb.Append(word);
                    continue;
                }
                // Natural-language word after expression (e.g., "và", "với", "trên", "tại") -> stop.
                break;
            }
            sb.Append(ch);
            i++;
        }
        return sb.ToString().Trim();
    }

    private static ParsedQuadraticClaim? ParseQuadraticRhs(string rhs)
    {
        var compact = Regex.Replace(rhs, @"\s+", "");
        if (compact.Length == 0) return null;

        // Reject non-quadratic functions or invalid powers outright.
        if (Regex.IsMatch(compact, @"(?i)(?:sin|cos|tan|sqrt|log|ln|exp|abs|/\s*x|x\^(?!2(?:$|[+-])))"))
            return null;

        // Split additive terms keeping leading sign.
        var terms = new List<string>();
        var start = 0;
        for (var i = 1; i < compact.Length; i++)
        {
            if (compact[i] is '+' or '-')
            {
                terms.Add(compact[start..i]);
                start = i;
            }
        }
        terms.Add(compact[start..]);

        double a = 0, b = 0, c = 0;
        var hasQuadTerm = false;

        foreach (var rawTerm in terms)
        {
            if (string.IsNullOrEmpty(rawTerm)) return null;
            var mQuad = Regex.Match(rawTerm, @"^([+-]?(?:\d+(?:\.\d+)?(?:/\d+(?:\.\d+)?)?)?)\*?x\^2$", RegexOptions.IgnoreCase);
            if (mQuad.Success)
            {
                if (!TryParseTermCoeff(mQuad.Groups[1].Value, out var coeff)) return null;
                a += coeff;
                hasQuadTerm = true;
                continue;
            }

            var mLin = Regex.Match(rawTerm, @"^([+-]?(?:\d+(?:\.\d+)?(?:/\d+(?:\.\d+)?)?)?)\*?x$", RegexOptions.IgnoreCase);
            if (mLin.Success)
            {
                if (!TryParseTermCoeff(mLin.Groups[1].Value, out var coeff)) return null;
                b += coeff;
                continue;
            }

            var mConst = Regex.Match(rawTerm, @"^([+-]?\d+(?:\.\d+)?(?:/\d+(?:\.\d+)?)?)$");
            if (mConst.Success)
            {
                if (!TryParseNumberOrFraction(mConst.Groups[1].Value, out var val)) return null;
                c += val;
                continue;
            }

            return null;
        }

        if (!hasQuadTerm) return null;
        if (Math.Abs(a) > MaxCoefficientMagnitude || Math.Abs(b) > MaxCoefficientMagnitude || Math.Abs(c) > MaxCoefficientMagnitude)
            return null;
        if (Math.Abs(a) <= ZeroCoefficientEpsilon)
            return new ParsedQuadraticClaim(0, b, c, FormatQuadratic(0, b, c), InvalidZeroA: true);

        return new ParsedQuadraticClaim(a, b, c, FormatQuadratic(a, b, c));
    }

    private static bool TryParseTermCoeff(string prefix, out double value)
    {
        if (prefix is "" or "+") { value = 1.0; return true; }
        if (prefix == "-") { value = -1.0; return true; }
        return TryParseNumberOrFraction(prefix, out value);
    }

    private static bool TryParseNumberOrFraction(string text, out double value)
    {
        value = 0;
        var slash = text.IndexOf('/');
        if (slash >= 0)
        {
            var left = text[..slash];
            var right = text[(slash + 1)..];
            if (!double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var num)
                || !double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var den)
                || !double.IsFinite(num) || !double.IsFinite(den) || Math.Abs(den) <= ZeroCoefficientEpsilon)
                return false;
            value = num / den;
            return double.IsFinite(value);
        }
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
    }

    private static bool EquationsAgree(ParsedQuadraticClaim left, ParsedQuadraticClaim right) =>
        CoefficientsAgree(left.A, left.B, left.C, right.A, right.B, right.C);

    private static bool CoefficientsAgree(double a1, double b1, double c1, double a2, double b2, double c2) =>
        Math.Abs(a1 - a2) <= Math.Max(AbsoluteMathTolerance, RelativeMathTolerance * Math.Max(1.0, Math.Abs(a1)))
        && Math.Abs(b1 - b2) <= Math.Max(AbsoluteMathTolerance, RelativeMathTolerance * Math.Max(1.0, Math.Abs(b1)))
        && Math.Abs(c1 - c2) <= Math.Max(AbsoluteMathTolerance, RelativeMathTolerance * Math.Max(1.0, Math.Abs(c1)));

    public static string FormatQuadratic(double a, double b, double c)
    {
        var parts = new List<string>();
        if (Math.Abs(a) > ZeroCoefficientEpsilon)
        {
            var aStr = Math.Abs(a - 1.0) <= 1e-9 ? "x²"
                : Math.Abs(a + 1.0) <= 1e-9 ? "-x²"
                : $"{FmtNum(a)}x²";
            parts.Add(aStr);
        }
        if (Math.Abs(b) > ZeroCoefficientEpsilon)
        {
            var sign = b > 0 ? (parts.Count > 0 ? " + " : "") : (parts.Count > 0 ? " - " : "-");
            var absB = Math.Abs(b);
            parts.Add(sign + (Math.Abs(absB - 1.0) <= 1e-9 ? "x" : $"{FmtNum(absB)}x"));
        }
        if (Math.Abs(c) > ZeroCoefficientEpsilon || parts.Count == 0)
        {
            var sign = c >= 0 ? (parts.Count > 0 ? " + " : "") : (parts.Count > 0 ? " - " : "-");
            parts.Add(sign + FmtNum(Math.Abs(c)));
        }
        return "y = " + string.Concat(parts);
    }

    private static string FmtNum(double v)
    {
        if (Math.Abs(v) < 1e-12) return "0";
        return Math.Round(v, 6).ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static bool IsBool(JsonElement el) => el.ValueKind is JsonValueKind.True or JsonValueKind.False;

    private static bool TryGetFiniteNumber(JsonElement el, out double value)
    {
        value = 0;
        return el.ValueKind == JsonValueKind.Number
            && el.TryGetDouble(out value)
            && double.IsFinite(value)
            && Math.Abs(value) <= MaxNumberMagnitude;
    }

    private static bool IsSafeText(string text)
    {
        var trimmed = text.Trim();
        return trimmed.Length is >= 1 and <= MaxTextLength && !UnsafeStringPattern.IsMatch(trimmed);
    }

    private static ChartNormalizationResult FailMalformed(string code, string message) =>
        new(OutcomeMalformedOrUnsafe, "CHART", code, message);

    private static ChartNormalizationResult FailUnsafe(string code, string message) =>
        new(OutcomeMalformedOrUnsafe, "CHART_UNSAFE", code, message);

    private static ChartNormalizationResult FailUnsupported(string code, string message) =>
        new(OutcomeValidUnsupported, "CHART_UNSUPPORTED", code, message);

    private static ChartNormalizationResult FailInconsistent(string code, string message, MathMismatchDetail[] mismatches, NormalizedSeries[]? preserved) =>
        new(OutcomeSemanticallyInconsistent, "CHART_MATH_MISMATCH", code, message, null, mismatches, preserved);
}
