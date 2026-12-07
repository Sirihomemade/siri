using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShmApi.Services;
using ShmApi.Integrations.Razorpay;
using Shm.Infrastructure.Database.Context;

namespace Shm.Infrastructure;

public static class ShmDependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ApplicationDatabase");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Set ConnectionStrings:ApplicationDatabase using a local configuration or environment variable.");
        }

        var expectedDatabaseName = configuration["Database:ExpectedName"];
        var actualDatabaseName = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        if (!string.IsNullOrWhiteSpace(expectedDatabaseName) &&
            !string.Equals(actualDatabaseName, expectedDatabaseName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The configured database name must be '{expectedDatabaseName}' for this environment.");
        }

        services.AddDbContext<ShmSqlServerDbContext>(options =>
            options.UseSqlServer(connectionString, sql =>
                sql.MigrationsAssembly(typeof(ShmSqlServerDbContext).Assembly.GetName().Name)));

        services.AddSingleton<IStorageService, JsonStorageService>();
        services.AddSingleton<IShiprocketAuditService, SqlShiprocketAuditService>();
        services.AddSingleton<IRazorpayAuditService, SqlRazorpayAuditService>();
        services.Configure<RazorpayOptions>(configuration.GetSection("Razorpay"));
        services.AddScoped<IRazorpayService, ShmApi.Services.RazorpayService>();
        services.AddScoped<ShmApi.Integrations.Razorpay.IRazorpayGatewayService, RazorpayGatewayService>();
        services.AddHttpClient(nameof(RazorpayGatewayService), client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient(nameof(ShiprocketService), client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton<IShiprocketService, ShiprocketService>();

        return services;
    }
}
