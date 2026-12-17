using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;

namespace TPAI.Module.ExamReadiness;

public static class ExamReadinessModule
{
    public static IServiceCollection AddExamReadinessModule(this IServiceCollection services, string connectionString, IConfiguration? configuration = null)
    {
        services.AddDbContext<ExamReadinessDbContext>(options => options.UseSqlServer(connectionString));

        var staging = configuration?.GetSection("AcademicStaging").Get<AcademicStagingOptions>() ?? new AcademicStagingOptions();
        var deepTutor = configuration?.GetSection("DeepTutor").Get<DeepTutorOptions>() ?? new DeepTutorOptions();
        var nineRouter = configuration?.GetSection("NineRouter").Get<NineRouterOptions>() ?? new NineRouterOptions();
        services.AddSingleton(staging);
        services.AddSingleton(deepTutor);
        services.AddSingleton(nineRouter);
        services.AddSingleton<SourceStagingService>();

        services.AddHttpClient();
        // Per-operation timeouts are enforced via CancellationTokenSource in the clients;
        // the HttpClient default 100s timeout must not cut long DeepTutor generations (~minutes/page).
        services.AddHttpClient("ninerouter").ConfigureHttpClient(c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddHttpClient<DeepTutorClient>("deeptutor").ConfigureHttpClient(c => c.Timeout = Timeout.InfiniteTimeSpan);
        services.AddTransient<IAcademicSourceIngestionPort>(sp => sp.GetRequiredService<DeepTutorClient>());
        services.AddTransient<IAcademicContentGenerationPort>(sp => sp.GetRequiredService<DeepTutorClient>());
        services.AddSingleton<NineRouterReadinessChecker>();
        return services;
    }
}
