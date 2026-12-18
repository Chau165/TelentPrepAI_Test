using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using TPAI.Module.ExamReadiness.Domain;
using TPAI.Module.ExamReadiness.Infrastructure;
using static TPAI.Module.ExamReadiness.Academic.AcademicEndpointHelpers;
using System.Globalization;
using System.Text;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;

namespace TPAI.Module.ExamReadiness.Academic;

public static class SchoolDirectory
{
    public record SourceRecord(string Provider, string? ProviderId, string? Url, string? Updated, string? Version, string Status, string? VerificationNote = null);
    public record Entry(string Id, string Name, string? Address, string? Area, string? Province, string? Updated, string Level, string? Url, string Status,
        string? Provider = null, string? ProviderId = null, string? Version = null, SourceRecord[]? Sources = null);
    public record Ward(string Province, string City, string Code, string Name);
    public record LocationCode(string Code, string Name, string ProvinceCode, string ProvinceName);
    public record LocationSuggestion(string? ProvinceCode, string? WardCode, LocationCode[] ProvinceCandidates, LocationCode[] WardCandidates, bool Ambiguous);
    public record Profile(Guid SchoolId, string? SourceId, string? WardCode, string LevelCode, string Verification,
        string? SourceProvider, string? SourceUrl, DateOnly? SourceUpdatedAt, string? SourceVersion,
        Guid? VerifiedBy, DateTime? VerifiedAt, string? VerificationNote);

    private static string Read(string suffix)
    {
        var assembly = typeof(SchoolDirectory).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + suffix)))!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    public static readonly Ward[] Wards = Read("wards.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(x => x.Trim().Split('|')).Select(x => new Ward(x[0], x[1], x[2], x[3])).ToArray();
    public static readonly Entry[] Schools = JsonSerializer.Deserialize<Entry[]>(Read("schools.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    public static string Fold(string s) => new string(s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
        .Replace("trung hoc pho thong", "thpt").Replace("trung hoc co so", "thcs").Trim();

    private static string FoldAdministrativeName(string value)
    {
        var folded = Fold(value);
        foreach (var prefix in new[] { "thanh pho ", "tinh ", "city of ", "province of ", "phuong ", "xa ", "thi tran ", "ward ", "commune " })
            if (folded.StartsWith(prefix, StringComparison.Ordinal)) return folded[prefix.Length..].Trim();
        return folded;
    }

    public static LocationSuggestion SuggestLocation(JsonElement place)
    {
        if (!place.TryGetProperty("addressComponents", out var components) || components.ValueKind != JsonValueKind.Array)
            return new(null, null, [], [], false);
        var texts = components.EnumerateArray().SelectMany(component => new[] { "longText", "shortText" }
            .Where(key => component.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
            .Select(key => component.GetProperty(key).GetString()!)).Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        var foldedParts = texts.Select(FoldAdministrativeName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var provinceCandidates = Wards.GroupBy(w => w.Province).Select(group => new LocationCode(
                group.Key, group.First().City, group.Key, group.First().City))
            .Where(candidate => foldedParts.Contains(FoldAdministrativeName(candidate.Name)))
            .DistinctBy(candidate => candidate.Code).ToArray();
        var provinceCode = provinceCandidates.Length == 1 ? provinceCandidates[0].Code : null;
        var wardCandidates = Wards.Where(w => provinceCode == null || w.Province == provinceCode)
            .Where(w => foldedParts.Contains(FoldAdministrativeName(w.Name)))
            .Select(w => new LocationCode(w.Code, w.Name, w.Province, w.City))
            .DistinctBy(candidate => candidate.Code).ToArray();
        var wardCode = provinceCode != null && wardCandidates.Length == 1 ? wardCandidates[0].Code : null;
        return new(provinceCode, wardCode, provinceCandidates, wardCandidates,
            provinceCandidates.Length > 1 || wardCandidates.Length > 1);
    }

    public static bool Matches(string name, string q)
    {
        var haystack = Fold(name);
        return Fold(q).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(word =>
            haystack.Contains(word) || word.Length >= 4 && haystack.Split(' ').Any(token => Near(word, token)));
    }

    private static bool Near(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        int i = 0, j = 0, errors = 0;
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j]) { i++; j++; continue; }
            if (++errors > 1) return false;
            if (a.Length >= b.Length) i++;
            if (b.Length >= a.Length) j++;
        }
        return errors + a.Length - i + b.Length - j <= 1;
    }

    internal static async Task<IResult> Search(ExamReadinessDbContext db, string? q, string? province, string? level, CancellationToken ct)
    {
        var profiles = await db.Database.SqlQuery<Profile>($"SELECT * FROM dbo.school_directory_profiles").ToDictionaryAsync(p => p.SchoolId, ct);
        var used = profiles.Values.Select(p => p.SourceId).Where(id => id != null).ToHashSet(StringComparer.Ordinal);
        var local = await db.Schools.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct);
        var entries = local.Select(s =>
        {
            var p = profiles.GetValueOrDefault(s.Id);
            var source = Schools.FirstOrDefault(e => e.ProviderId == p?.SourceId && e.Provider == p?.SourceProvider)
                ?? Schools.FirstOrDefault(e => e.Id == p?.SourceId);
            return new Entry(s.Id.ToString(), s.Name, s.Address, s.Code, s.ProvinceCode,
                p?.SourceUpdatedAt?.ToString("yyyy-MM-dd") ?? source?.Updated, p?.LevelCode ?? "OTHER",
                p?.SourceUrl ?? source?.Url, p?.Verification ?? "UNVERIFIED", p?.SourceProvider ?? source?.Provider,
                p?.SourceId ?? source?.ProviderId ?? source?.Id, p?.SourceVersion ?? source?.Version, source?.Sources);
        }).Concat(Schools.Where(s => !used.Contains(s.Id) && !used.Contains(s.ProviderId ?? s.Id)));
        return Results.Ok(entries.Where(s => (string.IsNullOrEmpty(province) || s.Province == province)
            && (string.IsNullOrEmpty(level) || s.Level == level) && Matches(s.Name + " " + s.Area + " " + s.Id, q ?? ""))
            .OrderBy(s => s.Name).Take(60));
    }

    internal static async Task<IResult> Places(HttpContext http, IConfiguration config, IHttpClientFactory clients, string? query, string? placeId, CancellationToken ct)
    {
        http.Response.Headers.CacheControl = "private, no-store";
        var key = config["GooglePlaces:ApiKey"];
        if (string.IsNullOrWhiteSpace(key)) return Error(503, "Chưa cấu hình Google Places. Có thể nhập trường thủ công.");
        var details = !string.IsNullOrEmpty(placeId);
        if (details ? !System.Text.RegularExpressions.Regex.IsMatch(placeId!, "^[A-Za-z0-9_-]{5,256}$") : !NonEmpty(query, 200))
            return Validation("Kiểm tra tên trường hoặc địa điểm.");
        using var client = clients.CreateClient();
        using var req = new HttpRequestMessage(details ? HttpMethod.Get : HttpMethod.Post,
            "https://places.googleapis.com/v1/places" + (details ? "/" + placeId + "?languageCode=vi" : ":searchText"));
        req.Headers.Add("X-Goog-Api-Key", key);
        req.Headers.Add("X-Goog-FieldMask", details ? "id,displayName,formattedAddress,attributions,addressComponents" : "places.id,places.displayName,places.formattedAddress,places.attributions");
        if (!details) req.Content = JsonContent.Create(new { textQuery = query + ", Việt Nam", languageCode = "vi", regionCode = "VN", pageSize = 5 });
        using var response = await client.SendAsync(req, ct);
        if (!response.IsSuccessStatusCode) return Error(502, "Google Places chưa trả được địa chỉ. Kiểm tra hạn mức và cấu hình.");
        var payload = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!details) return Results.Ok(payload);
        var displayName = payload.TryGetProperty("displayName", out var name) ? name : default;
        var formattedAddress = payload.TryGetProperty("formattedAddress", out var address) ? address.GetString() : null;
        var attributions = payload.TryGetProperty("attributions", out var attribution) ? attribution : default;
        var id = payload.TryGetProperty("id", out var placeIdentity) ? placeIdentity.GetString() : placeId;
        return Results.Ok(new { id, displayName, formattedAddress, attributions, locationSuggestion = SuggestLocation(payload) });
    }
}
