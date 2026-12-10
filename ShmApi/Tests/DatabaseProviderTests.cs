using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShmApi.Config;
using ShmApi.Data;
using Xunit;

namespace ShmApi.Tests;

public sealed class DatabaseProviderTests
{
    [Theory]
    [InlineData("Development", "Oracle")]
    [InlineData("Production", "SqlServer")]
    public void AppSettings_SelectExpectedDatabaseProvider(string environment, string expectedProvider)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile($"appsettings.{environment}.json")
            .Build();

        Assert.Equal(expectedProvider, configuration["Database:Provider"]);
    }

    [Fact]
    public void AddShmInfrastructure_UsesConfiguredOracleProvider()
    {
        var providerName = GetProviderName(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "Oracle",
            ["Oracle:Host"] = "localhost",
            ["Oracle:Port"] = "1521",
            ["Oracle:ServiceName"] = "FREEPDB1",
            ["Oracle:Username"] = "test-user",
            ["Oracle:Password"] = "test-password"
        });

        Assert.Equal("Oracle.EntityFrameworkCore", providerName);
    }

    [Fact]
    public void AddShmInfrastructure_UsesConfiguredSqlServerProvider()
    {
        var providerName = GetProviderName(new Dictionary<string, string?>
        {
            ["Database:Provider"] = "SqlServer",
            ["ConnectionStrings:DefaultConnection"] =
                "Server=localhost;Database=ShmApi;User Id=test-user;Password=test-password;TrustServerCertificate=True"
        });

        Assert.Equal("Microsoft.EntityFrameworkCore.SqlServer", providerName);
    }

    [Fact]
    public void AddShmInfrastructure_RejectsOracleWithoutCredentials()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "Oracle",
                ["Oracle:Host"] = "localhost",
                ["Oracle:Port"] = "1521",
                ["Oracle:ServiceName"] = "FREEPDB1",
                ["Oracle:Username"] = "test-user"
            })
            .Build();

        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddShmInfrastructure(configuration));
    }

    private static string? GetProviderName(IDictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddShmInfrastructure(configuration);

        using var serviceProvider = services.BuildServiceProvider();
        using var scope = serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<ShmApiDbContext>();
        _ = dbContext.Model;
        return dbContext.Database.ProviderName;
    }
}
