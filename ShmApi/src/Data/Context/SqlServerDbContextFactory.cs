using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;

namespace Shm.Infrastructure.Database.Context;

public sealed class ShmSqlServerDbContextFactory : IDesignTimeDbContextFactory<ShmSqlServerDbContext>
{
    public ShmSqlServerDbContext CreateDbContext(string[] args)
    {
        var apiProjectPath = Path.GetFullPath(
            Path.Combine(Directory.GetCurrentDirectory(), "src", "ShmApi"));
        var environment = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiProjectPath)
            .AddJsonFile("ShmAppSettings.json", optional: true)
            .AddJsonFile($"ShmAppSettings.{environment}.json", optional: true)
            .AddEnvironmentVariables()
            .Build();

        var connectionString = configuration.GetConnectionString("ApplicationDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings:ApplicationDatabase before creating or applying migrations.");
        }

        var expectedDatabaseName = configuration["Database:ExpectedName"];
        var actualDatabaseName = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        if (!string.IsNullOrWhiteSpace(expectedDatabaseName) &&
            !string.Equals(actualDatabaseName, expectedDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The configured database name must be '{expectedDatabaseName}' for this environment.");
        }

        var options = new DbContextOptionsBuilder<ShmSqlServerDbContext>()
            .UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(ShmSqlServerDbContext).Assembly.GetName().Name))
            .Options;

        return new ShmSqlServerDbContext(options);
    }
}
