using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.ExamReadiness.Interactive;
using TPAI.Module.ExamReadiness.Interactive.Infrastructure;

namespace TPAI.Module.ExamReadiness;

public static class ExamReadinessModule
{
    public static IServiceCollection AddExamReadinessModule(this IServiceCollection services, string connectionString, IConfiguration? configuration = null)
    {
        services.AddDbContext<ExamReadinessDbContext>(options => options.UseSqlServer(connectionString));
        services.AddDbContext<InteractiveDbContext>(options => options.UseSqlServer(connectionString));

        var staging = configuration?.GetSection("AcademicStaging").Get<AcademicStagingOptions>() ?? new AcademicStagingOptions();
        var deepTutor = configuration?.GetSection("DeepTutor").Get<DeepTutorOptions>() ?? new DeepTutorOptions();
        var nineRouter = configuration?.GetSection("NineRouter").Get<NineRouterOptions>() ?? new NineRouterOptions();
        var validationPreflight = configuration?.GetSection("AcademicValidationPreflight").Get<AcademicValidationPreflightOptions>() ?? new AcademicValidationPreflightOptions();
        var providerDispatchBudget = configuration?.GetSection("AcademicProviderDispatchBudget").Get<AcademicProviderDispatchBudgetOptions>()
            ?? new AcademicProviderDispatchBudgetOptions();
        var interactiveOptions = configuration?.GetSection("InteractiveBuilder").Get<InteractiveBuilderOptions>() ?? new InteractiveBuilderOptions();
        services.AddSingleton(staging);
        services.AddSingleton(deepTutor);
        services.AddSingleton(nineRouter);
        services.AddSingleton(validationPreflight);
        services.AddSingleton(providerDispatchBudget);
        services.AddSingleton<IAcademicProviderDispatchBudget, AcademicProviderDispatchBudget>();
        services.AddSingleton(interactiveOptions);
        services.AddSingleton<SourceStagingService>();

        services.AddHttpClient();
        // Per-operation timeouts are enforced via CancellationTokenSource in the clients;
        // the HttpClient default 100s timeout must not cut long DeepTutor generations (~minutes/page).
        services.AddHttpClient("ninerouter").ConfigureHttpClient(c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient<DeepTutorClient>("deeptutor").ConfigureHttpClient(c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddTransient<IAcademicSourceIngestionPort>(sp => sp.GetRequiredService<DeepTutorClient>());
        services.AddTransient<IAcademicContentGenerationPort>(sp => sp.GetRequiredService<DeepTutorClient>());
        services.AddSingleton<NineRouterReadinessChecker>();
        services.AddSingleton<AcademicAutoValidator>();

        // Separate Interactive Builder service/worker boundary (does not couple to DeepTutor book executor)
        services.AddScoped<IInteractiveActivityRepository, SqlInteractiveActivityRepository>();
        services.AddScoped<ISourcePublicationGate, SqlSourcePublicationGate>();
        services.AddScoped<ILearningEvidenceRecorder, SqlLearningEvidenceRecorder>();
        services.AddScoped<IInteractivePrincipalResolver, SqlInteractivePrincipalResolver>();
        services.AddSingleton<InteractiveRateLimiter>();
        services.AddTransient<IInteractiveSpecProvider, NineRouterInteractiveSpecProvider>();
        services.AddScoped<InteractiveOutboxService>();
        services.AddScoped<IInteractiveApprovalHook, InteractiveApprovalHook>();
        services.AddHostedService<InteractiveBuilderBackgroundService>();
        return services;
    }
}
