namespace TPAI.Module.ExamReadiness.Academic;

public sealed class AcademicStagingOptions
{
    /// <summary>Private durable staging root. Empty means %LOCALAPPDATA%\TalentPrepAI\staging (never inside the repo).</summary>
    public string RootPath { get; set; } = "";
    public int MaxRepairAttempts { get; set; } = 3;
    public int MinimumEvidenceLength { get; set; } = 16;
    public long MaxFileBytes { get; set; } = 25L * 1024 * 1024;
}

public sealed class DeepTutorOptions
{
    public string BaseUrl { get; set; } = "";
    /// <summary>Optional KB name used only by the explicit deep readiness preflight (empty = skip embedding probe).</summary>
    public string ProbeKnowledgeBaseName { get; set; } = "";
    /// <summary>Names of environment variables holding the DeepTutor service-account credentials (never values in config files).</summary>
    public string UsernameEnv { get; set; } = "DEEPTUTOR_SERVICE_USERNAME";
    public string PasswordEnv { get; set; } = "DEEPTUTOR_SERVICE_PASSWORD";
    public int TimeoutSeconds { get; set; } = 120;
    public int GenerationTimeoutSeconds { get; set; } = 600;
}

public sealed class NineRouterOptions
{
    public string BaseUrl { get; set; } = "";
    public string ComboModel { get; set; } = "";
    public string ApiKeyEnv { get; set; } = "NINEROUTER_API_KEY";
    public int TimeoutSeconds { get; set; } = 30;
}

public sealed class AcademicAuthOptions
{
    public int TokenHours { get; set; } = 8;
    public string BootstrapEmail { get; set; } = "";
    public string BootstrapPasswordEnv { get; set; } = "ACADEMIC_BOOTSTRAP_PASSWORD";
    public string BootstrapFullName { get; set; } = "Quản lý học thuật (địa phương)";
}
