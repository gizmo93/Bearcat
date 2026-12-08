using Bearcat.Infrastructure.Database.MaterializedValues;
using EntityFramework.Exceptions.PostgreSQL;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bearcat.Infrastructure.Database;

public static class PostgresDbContextOptionsBuilderExtensions
{
    private const string MigrationsAssemblyName = "Bearcat.Infrastructure.Migrations.Postgres";

    private const string JitOffOption = "-c jit=off";

    private static readonly MaterializedValuesSaveChangesInterceptor MaterializedValuesInterceptor =
        new();

    extension(DbContextOptionsBuilder builder)
    {
        public DbContextOptionsBuilder UseBearcatPostgres(string? connectionString)
        {
            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

            return builder
                .UseNpgsql(BuildConnectionStringWithJitOff(connectionString), options =>
                    options
                        .MigrationsAssembly(MigrationsAssemblyName)
                        .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)
                )
                .AddInterceptors(MaterializedValuesInterceptor)
                .UseExceptionProcessor();
        }
    }

    private static string BuildConnectionStringWithJitOff(string? connectionString)
    {
        var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString);

        connectionStringBuilder.Options = string.IsNullOrWhiteSpace(connectionStringBuilder.Options)
            ? JitOffOption
            : $"{JitOffOption} {connectionStringBuilder.Options}";

        return connectionStringBuilder.ConnectionString;
    }
}
