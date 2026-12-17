using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TPAI.SharedKernel.Security;

/// <summary>Minimal HMAC-SHA256 signed bearer token for the local Academic Manager slice (no JWT package dependency).</summary>
public sealed class SignedTokenService
{
    private readonly byte[] _key;
    public SignedTokenService(string signingKey)
    {
        if (string.IsNullOrWhiteSpace(signingKey) || signingKey.Length < 32)
            throw new InvalidOperationException("AcademicAuth:SigningKey phải có ít nhất 32 ký tự (đặt qua user-secrets/biến môi trường cục bộ, không commit).");
        _key = Encoding.UTF8.GetBytes(signingKey);
    }

    public sealed record TokenClaims(Guid UserId, string Email, IReadOnlyList<string> Roles, DateTimeOffset ExpiresAt);

    public (string Token, DateTimeOffset ExpiresAt) Issue(Guid userId, string email, IReadOnlyList<string> roles, TimeSpan lifetime)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime);
        var payload = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["sub"] = userId.ToString(),
            ["email"] = email,
            ["roles"] = roles,
            ["exp"] = expires.ToUnixTimeSeconds()
        });
        var payloadPart = Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
        var signature = Sign(payloadPart);
        return ($"{payloadPart}.{signature}", expires);
    }

    public TokenClaims? Validate(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var parts = token.Split('.');
        if (parts.Length != 2) return null;
        var expected = Sign(parts[0]);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(parts[1]))) return null;
        try
        {
            var json = Encoding.UTF8.GetString(Base64UrlDecode(parts[0]));
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!Guid.TryParse(root.GetProperty("sub").GetString(), out var userId)) return null;
            var email = root.GetProperty("email").GetString() ?? "";
            var roles = root.GetProperty("roles").EnumerateArray().Select(e => e.GetString() ?? "").Where(r => r.Length > 0).ToArray();
            var exp = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("exp").GetInt64());
            if (exp <= DateTimeOffset.UtcNow) return null;
            return new TokenClaims(userId, email, roles, exp);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    private string Sign(string payloadPart)
    {
        using var hmac = new HMACSHA256(_key);
        return Base64UrlEncode(hmac.ComputeHash(Encoding.ASCII.GetBytes(payloadPart)));
    }

    private static string Base64UrlEncode(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Base64UrlDecode(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
