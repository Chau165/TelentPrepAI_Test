using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TPAI.Module.Learning.Infrastructure;

namespace TPAI.Module.Learning;

public static class LearningModule
{
    public static IServiceCollection AddLearningModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<LearningDbContext>(options => options.UseSqlServer(connectionString));
        return services;
    }
}
