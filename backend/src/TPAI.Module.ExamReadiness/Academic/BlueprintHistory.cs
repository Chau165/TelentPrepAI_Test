using System.Text.Json;
using System.Text.Json.Serialization;

namespace TPAI.Module.ExamReadiness.Academic;

// References are scoped to one JSON document. API and approved content always contain full blocks.
public static class BlueprintHistory
{
    public static BlueprintRevision[] Read(string json) =>
        JsonSerializer.Deserialize<BlueprintRevision[]>(json, Options()) ?? [];

    public static string Write(IEnumerable<BlueprintRevision> revisions)
    {
        var json = JsonSerializer.Serialize(revisions, Options());
        if (json.Length > 16_000_000)
            throw new AcademicValidationException("Lịch sử quá lớn. Hãy chia nhỏ tài liệu trước khi lưu.");
        return json;
    }

    static JsonSerializerOptions Options() => new() { Converters = { new Snapshots() } };

    sealed class Snapshots : JsonConverter<LessonBlock>
    {
        readonly List<LessonBlock> snapshots = [];
        readonly Dictionary<string,int> indices = new(StringComparer.Ordinal);

        public override LessonBlock Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var doc = JsonDocument.ParseValue(ref reader);
            var value = doc.RootElement;
            if (value.TryGetProperty("SnapshotIndex",out var reference))
            {
                if (!reference.TryGetInt32(out var index) || index < 0 || index >= snapshots.Count)
                    throw new AcademicValidationException("Không tìm thấy khối trong lịch sử.");
                return snapshots[index];
            }
            var block = value.Deserialize<LessonBlock>() ?? throw new JsonException();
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
