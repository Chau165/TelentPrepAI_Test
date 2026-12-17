using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Reflection;
using TPAI.Module.CommerceScheduling.Infrastructure;
using TPAI.Module.ExamReadiness.Infrastructure;
using TPAI.Module.Learning.Infrastructure;
using TPAI.Module.PlatformWorkspaces.Infrastructure;
using Xunit;

namespace TPAI.Tests;

[Trait("Category", "SqlServerReadOnly")]
public sealed class SqlServerReadSmokeTests
{
    [SqlServerFact]
    public async Task SqlClientAndEfCore_InspectEmptyReadOnlyCatalogAndGenerateModelQueries()
    {
        var connectionString = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING")!;

        await using (var connection = new SqlConnection(connectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT DB_NAME(), (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0 AND name NOT IN ('TPAI_SqlServerSchemaVersions','sysdiagrams'));";
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal(new SqlConnectionStringBuilder(connectionString).InitialCatalog, reader.GetString(0));
            Assert.Equal(0, reader.GetInt32(1));
        }

        DbContext[] modelContexts =
        [
            new LearningDbContext(new DbContextOptionsBuilder<LearningDbContext>().UseSqlServer(connectionString).Options),
            new PlatformWorkspacesDbContext(new DbContextOptionsBuilder<PlatformWorkspacesDbContext>().UseSqlServer(connectionString).Options),
            new ExamReadinessDbContext(new DbContextOptionsBuilder<ExamReadinessDbContext>().UseSqlServer(connectionString).Options),
            new CommerceSchedulingDbContext(new DbContextOptionsBuilder<CommerceSchedulingDbContext>().UseSqlServer(connectionString).Options)
        ];

        var expectedTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var context in modelContexts)
        {
            await using (context)
            {
                foreach (var entity in context.Model.GetEntityTypes().Where(entity => !entity.IsOwned() && entity.GetTableName() is not null))
                {
                    var table = entity.GetTableName()!;
                    var schema = entity.GetSchema() ?? "dbo";
                    Assert.True(expectedTables.Add(table), $"Duplicate module ownership for {schema}.{table}.");
                    var select = (string)CreateProjectionSql.MakeGenericMethod(entity.ClrType).Invoke(null, [context])!;
                    Assert.Contains($"[{schema}].[{table}]", select, StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        Assert.Equal(60, expectedTables.Count);
    }

    private static readonly MethodInfo CreateProjectionSql = typeof(SqlServerReadSmokeTests)
        .GetMethod(nameof(GetProjectionSql), BindingFlags.Static | BindingFlags.NonPublic)!;
    private static string GetProjectionSql<TEntity>(DbContext context) where TEntity : class =>
        context.Set<TEntity>().AsNoTracking().Take(0).ToQueryString();

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("TPAI_RUN_SQLSERVER_READONLY") != "1")
            {
                Skip = "Read-only SQL smoke is opt-in through scripts/test-local.ps1 -RunSqlServerReadOnlySmoke.";
                return;
            }

            var configured = Environment.GetEnvironmentVariable("TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING");
            if (string.IsNullOrWhiteSpace(configured))
            {
                Skip = "Set an explicit read-only LocalDB connection string.";
                return;
            }

            var builder = new SqlConnectionStringBuilder(configured);
            if (builder.ApplicationIntent != ApplicationIntent.ReadOnly
                || !builder.InitialCatalog.EndsWith("_Test", StringComparison.OrdinalIgnoreCase)
                || !builder.DataSource.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
                || !builder.IntegratedSecurity
                || !string.IsNullOrEmpty(builder.Password))
                Skip = "Empty-catalog smoke requires Windows-authenticated ApplicationIntent=ReadOnly and LocalDB catalog ending _Test.";
        }
    }
}
