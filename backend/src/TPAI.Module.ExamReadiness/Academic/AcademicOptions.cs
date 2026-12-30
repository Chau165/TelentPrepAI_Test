namespace TPAI.Module.ExamReadiness.Academic;

public sealed class AcademicStagingOptions
{
    /// <summary>Private durable staging root. Empty means %LOCALAPPDATA%\TalentPrepAI\staging (never inside the repo).</summary>
    public string RootPath { get; set; } = "";
    public int MaxRepairAttempts { get; set; } = 3;
    public int MinimumEvidenceLength { get; set; } = 16;
    public long MaxFileBytes { get; set; } = 25L * 1024 * 1024;
    /// <summary>Fail-closed strict DeepTutor contract diagnostics and spine pre-confirmation validation.</summary>
    public bool StrictContractDiagnostics { get; set; } = true;
    /// <summary>Build and evaluate the versioned SourceCoverageManifest from the original PDF.</summary>
    public bool SourceCoverageManifest { get; set; } = true;
    /// <summary>Keep RELATED/APPLIES/UNKNOWN separate from PREREQUISITE relation semantics.</summary>
    public bool RelationSemantics { get; set; } = true;
    /// <summary>Run deterministic duplicate detection (advisory only, never auto-delete).</summary>
    public bool DeterministicDeduplication { get; set; } = true;
    /// <summary>Per-claim provenance v2 (origin, evidence pointers, provider/version, review history).</summary>
    public bool ProvenanceV2 { get; set; } = true;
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
    /// <summary>Optional exact endpoint required by an isolated acceptance runtime. Empty disables the check.</summary>
    public string ExpectedBaseUrl { get; set; } = "";
    /// <summary>When enabled, a missing ExpectedBaseUrl fails closed before any verifier request.</summary>
    public bool RequireExpectedBaseUrl { get; set; }
    public string ComboModel { get; set; } = "";
    public string ApiKeyEnv { get; set; } = "NINEROUTER_API_KEY";
    public int TimeoutSeconds { get; set; } = 30;
    public bool UseResponsesApi { get; set; }
}

public sealed class AcademicValidationPreflightOptions
{
    /// <summary>Require the configured database name to match before an academic validation request can start.</summary>
    public bool RequireDatabaseMatch { get; set; }
    public string ExpectedDatabaseName { get; set; } = "";
}

public sealed class AcademicAuthOptions
{
    public int TokenHours { get; set; } = 8;
    public string BootstrapEmail { get; set; } = "";
    public string BootstrapPasswordEnv { get; set; } = "ACADEMIC_BOOTSTRAP_PASSWORD";
    public string BootstrapFullName { get; set; } = "Quản lý học thuật (địa phương)";
}
