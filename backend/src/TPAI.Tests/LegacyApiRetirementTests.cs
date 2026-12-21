using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.ExamReadiness.Academic;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using TPAI.SharedKernel.Security;
using Xunit;

namespace TPAI.Tests;

public sealed class LegacyApiRetirementTests
{
    [Fact]
    public async Task RetiredLegacyAiGenerationEndpoints_Return410GoneWithMigrationTarget()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");

        const string dummyCs = "Server=(localdb)\\MSSQLLocalDB;Database=ModelOnly_Test;Trusted_Connection=True;TrustServerCertificate=True";
        builder.Services.AddDbContext<ExamReadinessDbContext>(o => o.UseSqlServer(dummyCs));
        builder.Services.AddDbContext<LearningDbContext>(o => o.UseSqlServer(dummyCs));
        builder.Services.AddDbContext<PlatformWorkspacesDbContext>(o => o.UseSqlServer(dummyCs));
        builder.Services.AddSingleton(new SignedTokenService("legacy-retirement-test-key-012345678901234567890123456789"));
        builder.Services.AddSingleton(new AcademicAuthOptions());
        builder.Services.AddSingleton(new AcademicStagingOptions());
        builder.Services.AddSingleton(new DeepTutorOptions());
        builder.Services.AddSingleton(new NineRouterOptions());
        builder.Services.AddSingleton<SourceStagingService>();
        builder.Services.AddScoped<AcademicAuthService>();
        builder.Services.AddSingleton<NineRouterReadinessChecker>();
        builder.Services.AddHttpClient();
        builder.Services.AddHttpClient<DeepTutorClient>("deeptutor");
        builder.Services.AddTransient<IAcademicSourceIngestionPort>(sp => sp.GetRequiredService<DeepTutorClient>());
        builder.Services.AddTransient<IAcademicContentGenerationPort>(sp => sp.GetRequiredService<DeepTutorClient>());

        var app = builder.Build();
        app.MapAcademicCurriculumEndpoints();
        await app.StartAsync();

        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };

            var legacyCurriculumGen = await client.PostAsJsonAsync(
                $"/api/academic/curricula/{Guid.NewGuid()}/generate-draft",
                new { userIntent = "legacy" });
            Assert.Equal(HttpStatusCode.Gone, legacyCurriculumGen.StatusCode);
            var body1 = await legacyCurriculumGen.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("ENDPOINT_RETIRED", body1.GetProperty("code").GetString());
            Assert.Equal("/api/academic/flow/{id}/revisions", body1.GetProperty("migrationTarget").GetString());

            var legacyQuestionGen = await client.PostAsync("/api/academic/questions/generate-drafts", null);
            Assert.Equal(HttpStatusCode.Gone, legacyQuestionGen.StatusCode);
            var body2 = await legacyQuestionGen.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("ENDPOINT_RETIRED", body2.GetProperty("code").GetString());
            Assert.Equal("/api/academic/questions", body2.GetProperty("migrationTarget").GetString());
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
