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
    public record Entry(string Id, string Name, string? Address, string? Area, string? Province, string? Updated, string Level, string? Url, string Status);
    public record Ward(string Province, string City, string Code, string Name);
    public record Profile(Guid SchoolId, string? SourceId, string? WardCode, string LevelCode, string Verification);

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
        var used = profiles.Values.Select(p => p.SourceId).ToHashSet();
        var local = await db.Schools.AsNoTracking().Where(s => s.IsActive).ToListAsync(ct);
        var entries = local.Select(s =>
        {
            var p = profiles.GetValueOrDefault(s.Id);
            var source = Schools.FirstOrDefault(e => e.Id == p?.SourceId);
            return new Entry(s.Id.ToString(), s.Name, s.Address, s.Code, s.ProvinceCode, source?.Updated, p?.LevelCode ?? "OTHER", source?.Url, p?.Verification ?? "UNVERIFIED");
        }).Concat(Schools.Where(s => !used.Contains(s.Id)));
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
        req.Headers.Add("X-Goog-FieldMask", details ? "displayName,formattedAddress,attributions" : "places.id,places.displayName,places.formattedAddress,places.attributions");
        if (!details) req.Content = JsonContent.Create(new { textQuery = query + ", Việt Nam", languageCode = "vi", regionCode = "VN", pageSize = 5 });
        using var response = await client.SendAsync(req, ct);
        if (!response.IsSuccessStatusCode) return Error(502, "Google Places chưa trả được địa chỉ. Kiểm tra hạn mức và cấu hình.");
        return Results.Ok(await response.Content.ReadFromJsonAsync<JsonElement>(ct));
    }
}
