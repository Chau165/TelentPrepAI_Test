using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Security;

namespace TPAI.Module.ExamReadiness.Academic;

internal static partial class AcademicEndpointHelpers
{
    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex CodeRegex();

    public static IResult Error(int status, string message, string? code = null) =>
        Results.Json(new { error = message, code }, statusCode: status);

    public static IResult Validation(string message) => Error(422, message, "VALIDATION");
    public static IResult NotFound(string what) => Error(404, $"{what} không tồn tại.", "NOT_FOUND");
    public static IResult Conflict(string message) => Error(409, message, "CONFLICT");

    public static async Task<(AcademicPrincipal? Principal, IResult? Error)> RequireManagerAsync(
        HttpContext http, AcademicAuthService auth, SignedTokenService tokens, CancellationToken ct)
    {
        var header = http.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header["Bearer ".Length..].Trim() : null;
        var claims = tokens.Validate(token);
        if (claims is null) return (null, Error(401, "Chưa đăng nhập hoặc token không hợp lệ/hết hạn.", "UNAUTHORIZED"));
        var principal = await auth.GetPrincipalAsync(claims.UserId, ct);
        if (principal is null) return (null, Error(401, "Tài khoản không còn hiệu lực.", "UNAUTHORIZED"));
        if (!principal.IsAcademicManager) return (null, Error(403, "Vai trò hiện tại không có quyền quản lý học thuật.", "FORBIDDEN"));
        return (principal, null);
    }

    public static async Task AuditQuietlyAsync(AcademicAuthService auth, Guid actorId, string action, string entityType, Guid? entityId, object metadata, CancellationToken ct)
    {
        try
        {
            await auth.AuditAsync(actorId, action, entityType, entityId, JsonSerializer.Serialize(metadata), ct);
        }
        catch
        {
            // Audit is best-effort across separate DbContexts; the business write already committed.
            // Failure here must not turn a successful mutation into a reported failure.
        }
    }

    public static bool ValidCode(string? code) => !string.IsNullOrWhiteSpace(code) && CodeRegex().IsMatch(code.Trim());
    public static bool NonEmpty(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;

    public static bool IsValidJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try { using var _ = JsonDocument.Parse(json); return true; } catch (JsonException) { return false; }
    }

    public static int ClampTake(int? take) => Math.Clamp(take ?? 100, 1, 500);
    public static int ClampSkip(int? skip) => Math.Max(0, skip ?? 0);
}
