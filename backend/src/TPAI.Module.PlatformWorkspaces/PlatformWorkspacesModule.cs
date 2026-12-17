using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.PlatformWorkspaces.Features;
using TPAI.Module.PlatformWorkspaces.Infrastructure;

namespace TPAI.Module.PlatformWorkspaces;

public static class PlatformWorkspacesModule
{
    public static IServiceCollection AddPlatformWorkspacesModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<PlatformWorkspacesDbContext>(options => options.UseSqlServer(connectionString));
        services.AddScoped<AcademicAuthService>();
        return services;
    }
}
