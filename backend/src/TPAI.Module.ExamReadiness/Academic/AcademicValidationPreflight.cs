namespace TPAI.Module.ExamReadiness.Academic;

/// <summary>
/// Small, opt-in guards for isolated academic-validation runs. Production behavior
/// remains unchanged when the expected values are not configured.
/// </summary>
public static class AcademicValidationPreflight
{
    public static string? ValidateDatabase(string actualDatabaseName, AcademicValidationPreflightOptions options)
    {
        if (!options.RequireDatabaseMatch) return null;
        if (string.IsNullOrWhiteSpace(options.ExpectedDatabaseName))
            return "Academic validation preflight is incomplete: expected database is not configured.";
        return string.Equals(actualDatabaseName.Trim(), options.ExpectedDatabaseName.Trim(), StringComparison.OrdinalIgnoreCase)
            ? null
            : "Academic validation preflight failed: unexpected database configuration.";
    }

    public static string? ValidateVerifierEndpoint(NineRouterOptions options)
    {
        if (options.RequireExpectedBaseUrl && string.IsNullOrWhiteSpace(options.ExpectedBaseUrl))
            return "Academic validation preflight is incomplete: expected verifier endpoint is not configured.";
        if (string.IsNullOrWhiteSpace(options.ExpectedBaseUrl)) return null;
        return SameEndpoint(options.BaseUrl, options.ExpectedBaseUrl)
            ? null
            : "Academic validation preflight failed: unexpected verifier endpoint.";
    }

    public static bool SameEndpoint(string? configured, string? expected)
    {
        if (!TryEndpoint(configured, out var configuredUri) || !TryEndpoint(expected, out var expectedUri))
            return false;
        return string.Equals(configuredUri, expectedUri, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryEndpoint(string? value, out string endpoint)
    {
        endpoint = "";
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return false;
        endpoint = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return endpoint.Length > 0;
    }
}
