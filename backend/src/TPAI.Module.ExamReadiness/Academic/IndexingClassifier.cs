using System.Text.Json;

namespace TPAI.Module.ExamReadiness.Academic;

public enum IndexingState { InProgress, Succeeded, Failed, Unknown }

/// <summary>
/// Classifies DeepTutor indexing progress payloads. Terminal success requires BOTH an explicit
/// success status AND credible evidence the intended file was incorporated (file/stem mention or a
/// non-empty indexed-documents collection). Parser readiness (`indexing-readiness.ready`) and
/// percent==100 alone are never success. Payload checks are defensive; the live payload captured
/// during Gate F acceptance is the authority and fixtures must be updated from it if shapes differ.
/// </summary>
public static class IndexingClassifier
{
    private static readonly string[] StatusKeys = ["status", "state", "phase", "stage", "task_status", "indexing_status", "run_status"];
    private static readonly string[] DocumentKeys = ["documents", "files", "indexed_files", "indexed_documents", "sources", "indexed_sources", "items"];

    public static (IndexingState State, string Evidence) Classify(JsonElement? progress, JsonElement? readiness, string? expectedFileName)
    {
        var stem = string.IsNullOrWhiteSpace(expectedFileName) ? null : Path.GetFileNameWithoutExtension(expectedFileName);
        if (progress is null)
        {
            var note = readiness is not null ? " (indexing-readiness chỉ là tiền kiểm parser/cấu hình, không phải bằng chứng lập chỉ mục xong)" : "";
            return (IndexingState.Unknown, "Không có payload tiến độ lập chỉ mục." + note);
        }
        var root = progress.Value;
        var statuses = new List<string>();
        CollectStatusStrings(root, 0, statuses);
        var statusText = string.Join(";", statuses).ToLowerInvariant();
        var errorText = FirstErrorText(root);
        var fileEvidence = !string.IsNullOrWhiteSpace(expectedFileName) && ContainsFileMention(root, expectedFileName!, stem);
        var docEvidence = HasNonEmptyDocuments(root);
        var indexedCount = FindIndexedCount(root);

        bool IsFailed() => statusText.Contains("fail") || statusText.Contains("error") || statusText.Contains("cancel") || statusText.Contains("abort") || statusText.Contains("exception");
        bool IsSuccessStatus() => statusText.Contains("complet") || statusText.Contains("success") || statusText.Contains("succeed") || statusText.Contains("finished") || statusText.Contains("done") || statusText.Contains("indexed") || statusText.Contains("ready");

        if (IsFailed())
            return (IndexingState.Failed, $"status='{string.Join(";", statuses)}' error='{Truncate(errorText ?? "", 200)}'");
        if (IsSuccessStatus() && (fileEvidence || docEvidence || indexedCount is >= 1))
            return (IndexingState.Succeeded, $"status='{string.Join(";", statuses)}' fileEvidence={expectedFileName}:{fileEvidence} documentsPresent={docEvidence} indexed_count={indexedCount?.ToString() ?? "0"}");
        if (statusText.Contains("process") || statusText.Contains("index") || statusText.Contains("embed") || statusText.Contains("pars") || statusText.Contains("running") || statusText.Contains("pending") || statusText.Contains("queued") || statusText.Contains("working") || statusText.Contains("upload"))
            return (IndexingState.InProgress, $"status='{string.Join(";", statuses)}' (chưa có bằng chứng terminal + tệp)");

        return (IndexingState.Unknown, $"status='{string.Join(";", statuses)}' fileEvidence={fileEvidence} documentsPresent={docEvidence} (không đủ căn cứ để tuyên bố hoàn tất)");
    }

    private static void CollectStatusStrings(JsonElement el, int depth, List<string> values)
    {
        if (depth > 6) return;
        if (el.ValueKind == JsonValueKind.Array) { foreach (var item in el.EnumerateArray()) CollectStatusStrings(item, depth + 1, values); return; }
        if (el.ValueKind != JsonValueKind.Object) return;
        foreach (var prop in el.EnumerateObject())
        {
            if (StatusKeys.Contains(prop.Name.ToLowerInvariant()) && prop.Value.ValueKind == JsonValueKind.String)
            {
                var v = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(v)) values.Add(v);
            }
            CollectStatusStrings(prop.Value, depth + 1, values);
        }
    }

    private static string? FirstErrorText(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray()) { var t = FirstErrorText(item); if (t is not null) return t; }
            return null;
        }
        if (el.ValueKind != JsonValueKind.Object) return null;
        foreach (var prop in el.EnumerateObject())
        {
            var key = prop.Name.ToLowerInvariant();
            if ((key == "error" || key == "error_message" || key == "failure_reason") && prop.Value.ValueKind == JsonValueKind.String)
            {
                var v = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(v)) return v;
            }
            var nested = FirstErrorText(prop.Value);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static bool ContainsFileMention(JsonElement el, string fileName, string? stem)
    {
        if (el.ValueKind == JsonValueKind.String)
        {
            var v = el.GetString() ?? "";
            return v.Contains(fileName, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(stem) && v.Contains(stem, StringComparison.OrdinalIgnoreCase));
        }
        if (el.ValueKind == JsonValueKind.Array) return el.EnumerateArray().Any(i => ContainsFileMention(i, fileName, stem));
        if (el.ValueKind == JsonValueKind.Object) return el.EnumerateObject().Any(p => ContainsFileMention(p.Value, fileName, stem));
        return false;
    }

    private static bool HasNonEmptyDocuments(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Array) return el.EnumerateArray().Any(i => HasNonEmptyDocuments(i));
        if (el.ValueKind != JsonValueKind.Object) return false;
        foreach (var prop in el.EnumerateObject())
        {
            if (DocumentKeys.Contains(prop.Name.ToLowerInvariant()) && prop.Value.ValueKind == JsonValueKind.Array && prop.Value.GetArrayLength() > 0)
                return true;
            if (HasNonEmptyDocuments(prop.Value)) return true;
        }
        return false;
    }

    /// <summary>Live pinned DeepTutor terminal payload carries indexed_count (file_name may be empty).</summary>
    private static int? FindIndexedCount(JsonElement el)
    {
        if (el.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in el.EnumerateArray()) { var v = FindIndexedCount(item); if (v is not null) return v; }
            return null;
        }
        if (el.ValueKind != JsonValueKind.Object) return null;
        foreach (var prop in el.EnumerateObject())
        {
            var key = prop.Name.ToLowerInvariant();
            if ((key == "indexed_count" || key == "documents_indexed" || key == "indexed_documents" || key == "indexed_files_count" || key == "num_indexed" || key == "chunks_indexed")
                && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out var n))
                return n;
            var nested = FindIndexedCount(prop.Value);
            if (nested is not null) return nested;
        }
        return null;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "...";
}
