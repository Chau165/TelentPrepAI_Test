using Microsoft.EntityFrameworkCore;
using TPAI.Api.Migrations;
using TPAI.Module.CommerceScheduling;
using TPAI.Module.ExamReadiness;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.Learning;
using TPAI.Module.PlatformWorkspaces;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.SharedKernel.Data;
using TPAI.SharedKernel.Security;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
// Gate 0: in Development the database is REQUIRED. Fail loudly with an actionable message
// instead of silently skipping DbContexts (opt out only explicitly via Database:Required=false).
var databaseRequired = builder.Configuration.GetValue<bool?>("Database:Required") ?? builder.Environment.IsDevelopment();
if (databaseRequired && string.IsNullOrWhiteSpace(connectionString) && !builder.Environment.IsEnvironment("Testing"))
    throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection là bắt buộc ở môi trường này. Hãy đặt chuỗi kết nối SQL Server qua user-secrets/biến môi trường " +
        "(ví dụ ConnectionStrings__DefaultConnection) hoặc đặt Database:Required=false cho chế độ không có DB.");

if (!string.IsNullOrWhiteSpace(connectionString))
    builder.Services.AddSingleton(_ => new SqlConnectionFactory(connectionString));

// Academic Manager token signing key: config giá trị thật chỉ qua user-secrets/env cục bộ.
// Development fallback: create the signing key in OS-managed local app data, outside the repository.
builder.Services.AddSingleton(_ => new SignedTokenService(ResolveSigningKey(builder.Configuration, builder.Environment)));
builder.Services.AddSingleton(builder.Configuration.GetSection("AcademicAuth").Get<AcademicAuthOptions>() ?? new AcademicAuthOptions());

// Register 4 Modular Monolith Vertical Slice modules
if (!string.IsNullOrWhiteSpace(connectionString))
{
    builder.Services.AddLearningModule(connectionString);
    builder.Services.AddExamReadinessModule(connectionString, builder.Configuration);
    builder.Services.AddCommerceSchedulingModule(connectionString);
    builder.Services.AddPlatformWorkspacesModule(connectionString);
}

// CORS
var allowedOrigins = (builder.Configuration["CORS_ALLOWED_ORIGINS"] ?? "http://localhost:5173,http://localhost:3000")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

// Database writes remain opt-in; local scaffold/tests do not apply migrations.
if (!app.Environment.IsEnvironment("Testing") && builder.Configuration.GetValue<bool>("Database:ApplyMigrations"))
{
    if (string.IsNullOrWhiteSpace(connectionString))
        throw new InvalidOperationException("ConnectionStrings:DefaultConnection is required to apply database migrations.");
    var applyToken = Environment.GetEnvironmentVariable("TPAI_APPLY_LOCAL_TEST_MIGRATIONS");
    if (applyToken != "I_UNDERSTAND_LOCALDB_TEST_ONLY")
        throw new InvalidOperationException("Migrations require the explicit local-test acknowledgement TPAI_APPLY_LOCAL_TEST_MIGRATIONS=I_UNDERSTAND_LOCALDB_TEST_ONLY.");
    var migrationTarget = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
    if (!migrationTarget.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
        || !migrationTarget.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Automatic migrations are restricted to LocalDB catalogs ending _Test.");

    DatabaseMigrator.Migrate(connectionString);
}

// Bootstrap only an explicitly opted-in local disposable database, never an arbitrary configured database.
var bootstrapManager = builder.Configuration.GetValue<bool>("AcademicAuth:BootstrapManager");
if (bootstrapManager && !string.IsNullOrWhiteSpace(connectionString) && !app.Environment.IsEnvironment("Testing"))
{
    var bootstrapTarget = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
    var managerToken = Environment.GetEnvironmentVariable("TPAI_ENABLE_LOCAL_MANAGER_BOOTSTRAP");
    if (managerToken != "I_UNDERSTAND_LOCALDB_TEST_ONLY")
        throw new InvalidOperationException("Manager bootstrap requires the explicit local-test acknowledgement TPAI_ENABLE_LOCAL_MANAGER_BOOTSTRAP=I_UNDERSTAND_LOCALDB_TEST_ONLY.");
    if (!bootstrapTarget.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
        || !bootstrapTarget.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("Manager bootstrap is restricted to an explicitly disposable local SQL Server test database.");
    var authOptions = app.Services.GetRequiredService<AcademicAuthOptions>();
    var bootstrapPassword = Environment.GetEnvironmentVariable(authOptions.BootstrapPasswordEnv);
    if (!string.IsNullOrWhiteSpace(authOptions.BootstrapEmail) && !string.IsNullOrWhiteSpace(bootstrapPassword))
    {
        using var scope = app.Services.CreateScope();
        var authService = scope.ServiceProvider.GetRequiredService<AcademicAuthService>();
        await authService.EnsureBootstrapManagerAsync(authOptions.BootstrapEmail, bootstrapPassword, authOptions.BootstrapFullName, CancellationToken.None);
    }
}

app.UseCors();

// Domain exception mapping for the Academic slice (no stack traces / secrets leaked).
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var ex = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
        (int status, string message) = ex switch
        {
            AcademicValidationException v => (422, v.Message),
            AcademicEndpoints.AcademicConflictException c => (409, c.Message),
            InvalidOperationException io when io.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) => (409, "Dữ liệu trùng khóa duy nhất trong cơ sở dữ liệu."),
            _ => (500, "Đã xảy ra lỗi nội bộ.")
        };
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new { error = message });
    });
});

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

if (!string.IsNullOrWhiteSpace(connectionString))
{
    app.MapAcademicEndpoints();
    app.MapAcademicCurriculumEndpoints();
    app.MapAcademicInteractiveEndpoints();
    app.MapStudentInteractiveEndpoints();
    app.MapGet("/ready", async (IServiceProvider sp, CancellationToken ct) =>
    {
        try
        {
            var db = sp.GetRequiredService<ExamReadinessDbContext>();
            await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
            return Results.Ok(new { status = "ready", database = "connected" });
        }
        catch (Exception)
        {
            return Results.Json(new { status = "not-ready", database = "unreachable" }, statusCode: 503);
        }
    });
}

app.Run();

static string ResolveSigningKey(IConfiguration configuration, IWebHostEnvironment environment)
{
    var configured = configuration["AcademicAuth:SigningKey"] ?? Environment.GetEnvironmentVariable("ACADEMIC_TOKEN_SIGNING_KEY");
    if (!string.IsNullOrWhiteSpace(configured)) return configured;
    if (environment.IsProduction())
        throw new InvalidOperationException("AcademicAuth:SigningKey là bắt buộc ở Production (đặt qua user-secrets/env, không commit).");
    var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TalentPrepAI", "secrets");
    Directory.CreateDirectory(dir);
    var path = Path.Combine(dir, "academic_token_signing_key.txt");
    if (File.Exists(path))
    {
        var existing = File.ReadAllText(path).Trim();
        if (existing.Length >= 32) return existing;
    }
    var generated = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(48)).ToLowerInvariant();
    File.WriteAllText(path, generated);
    return generated;
}
