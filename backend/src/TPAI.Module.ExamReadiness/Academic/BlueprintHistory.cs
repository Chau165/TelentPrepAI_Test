using System.Text.Json;
using System.Text.Json.Serialization;

namespace TPAI.Module.ExamReadiness.Academic;

// References are scoped to one JSON document. API and approved content always contain full blocks.
public static class BlueprintHistory
{
    public static BlueprintRevision[] Read(string json, int? revision = null)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(json)) throw new JsonException();
            var rows = JsonSerializer.Deserialize<BlueprintRevision[]>(json, Options());
            if (rows is null || revision.HasValue && revision != rows.Length ||
                rows.Any(r => r?.Lessons is not { Length: > 0 } || r.Lessons.Any(l =>
                    l is null || l.Blocks is null || l.Blocks.Any(b => b is null || b.SourceAnchors is null) ||
                    l.SourceAnchors is null || l.CitationReviews?.Any(c => c is null) == true)))
                throw new JsonException();
            return rows;
        }
        catch (JsonException)
        {
            throw new AcademicValidationException("Lịch sử bản thiết kế không hợp lệ. Cần kiểm tra phiên bản đã lưu.");
        }
    }

    public static string Write(IEnumerable<BlueprintRevision> revisions)
    {
        var json = JsonSerializer.Serialize(revisions, Options());
        if (json.Length > 16_000_000)
            throw new AcademicValidationException("Lịch sử quá lớn. Hãy chia nhỏ tài liệu trước khi lưu.");
        return json;
    }

    static JsonSerializerOptions Options() => new() { Converters = { new Snapshots(), new ManifestSnapshots() } };

    sealed class ManifestSnapshots : JsonConverter<SourceCoverageManifest>
    {
        readonly List<SourceCoverageManifest> snapshots = [];
        readonly Dictionary<string,int> indices = new(StringComparer.Ordinal);

        public override SourceCoverageManifest Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object) throw new JsonException();
            if (value.TryGetProperty("SnapshotIndex",out var reference))
            {
                if (value.EnumerateObject().Count() != 1 || reference.ValueKind != JsonValueKind.Number ||
                    !reference.TryGetInt32(out var index) || index < 0 || index >= snapshots.Count)
                    throw new AcademicValidationException("Không tìm thấy manifest nguồn trong lịch sử.");
                return snapshots[index];
            }
            var manifest = value.Deserialize<SourceCoverageManifest>() ?? throw new JsonException();
            snapshots.Add(manifest);
            return manifest;
        }

        public override void Write(Utf8JsonWriter writer, SourceCoverageManifest value, JsonSerializerOptions options)
        {
            var json = JsonSerializer.Serialize(value);
            if (indices.TryGetValue(json,out var index)) JsonSerializer.Serialize(writer,new { SnapshotIndex = index });
            else
            {
                indices.Add(json,indices.Count);
                writer.WriteRawValue(json);
            }
        }
    }

    sealed class Snapshots : JsonConverter<LessonBlock>
    {
        readonly List<LessonBlock> snapshots = [];
        readonly Dictionary<string,int> indices = new(StringComparer.Ordinal);

        public override LessonBlock Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var value = doc.RootElement;
            if (value.ValueKind != JsonValueKind.Object) throw new JsonException();
            if (value.TryGetProperty("SnapshotIndex",out var reference))
            {
                if (value.EnumerateObject().Count() != 1 || reference.ValueKind != JsonValueKind.Number ||
                    !reference.TryGetInt32(out var index) || index < 0 || index >= snapshots.Count)
                    throw new AcademicValidationException("Không tìm thấy khối trong lịch sử.");
                return snapshots[index];
            }
            var block = value.Deserialize<LessonBlock>() ?? throw new JsonException();
            if (string.IsNullOrWhiteSpace(block.Id) || string.IsNullOrWhiteSpace(block.Type) ||
                block.Payload.ValueKind != JsonValueKind.Object) throw new JsonException();
            snapshots.Add(block);
            return block;
        }

        public override void Write(Utf8JsonWriter writer, LessonBlock value, JsonSerializerOptions options)
        {
            var json = JsonSerializer.Serialize(value);
            if (indices.TryGetValue(json,out var index)) JsonSerializer.Serialize(writer,new { SnapshotIndex = index });
            else
            {
                indices.Add(json,indices.Count);
                writer.WriteRawValue(json);
            }
        }
    }
}
