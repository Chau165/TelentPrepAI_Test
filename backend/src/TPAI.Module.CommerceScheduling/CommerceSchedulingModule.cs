using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.CommerceScheduling.Infrastructure;

namespace TPAI.Module.CommerceScheduling;

public static class CommerceSchedulingModule
{
    public static IServiceCollection AddCommerceSchedulingModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CommerceSchedulingDbContext>(options => options.UseSqlServer(connectionString));
        return services;
    }
}
