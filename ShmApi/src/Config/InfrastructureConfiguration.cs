using Azure.Identity;
using Azure.Storage.Blobs;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.EntityFrameworkCore;
using ShmApi.Data;
using ShmApi.Integrations.Razorpay;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Services;

namespace ShmApi.Config;

public static class InfrastructureConfiguration
{
    public static IServiceCollection AddShmInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var databaseProvider = configuration["Database:Provider"]?.Trim() ?? "SqlServer";
        var useOracle = databaseProvider.Equals("Oracle", StringComparison.OrdinalIgnoreCase);
        if (!useOracle && !databaseProvider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Database:Provider must be either 'SqlServer' or 'Oracle'.");
        }

        var oracleConnectionString = useOracle
            ? OracleConnectionStringFactory.Build(configuration)
            : null;

        services.AddDbContext<ShmApiDbContext>(options =>
        {
            if (useOracle)
            {
                options.UseOracle(oracleConnectionString!);
                return;
            }

            var sqlServerConnectionString = configuration.GetConnectionString("DefaultConnection");
            if (!string.IsNullOrWhiteSpace(sqlServerConnectionString))
            {
                options.UseSqlServer(
                    sqlServerConnectionString,
                    sql => sql.EnableRetryOnFailure());
            }
        });

        services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration =
                configuration.GetConnectionString("Redis") ?? "localhost:6379";
            options.InstanceName = "ShmApi:";
        });

        services.Configure<RazorpayOptions>(configuration.GetSection("Razorpay"));
        services.PostConfigure<RazorpayOptions>(options =>
        {
            options.KeyId = FirstConfigured(options.KeyId, configuration["RAZORPAY_KEY_ID"]);
            options.KeySecret = FirstConfigured(options.KeySecret, configuration["RAZORPAY_KEY_SECRET"]);
            options.AccessToken = FirstConfigured(options.AccessToken, configuration["RAZORPAY_ACCESS_TOKEN"]);
            options.OAuthClientId = FirstConfigured(
                options.OAuthClientId,
                configuration["RAZORPAY_OAUTH_CLIENT_ID"]);
            options.OAuthClientSecret = FirstConfigured(
                options.OAuthClientSecret,
                configuration["RAZORPAY_OAUTH_CLIENT_SECRET"]);
        });
        services.Configure<ShiprocketOptions>(configuration.GetSection("Shiprocket"));
        services.PostConfigure<ShiprocketOptions>(options =>
        {
            options.Email = FirstConfigured(options.Email, configuration["SHIPROCKET_EMAIL"]);
            options.Password = FirstConfigured(options.Password, configuration["SHIPROCKET_PASSWORD"]);
            options.LoginBearerToken = FirstConfigured(
                options.LoginBearerToken,
                configuration["SHIPROCKET_LOGIN_BEARER_TOKEN"]);
        });

        services.AddHttpClient(nameof(RazorpayGatewayService), client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false
        });
        services.AddHttpClient(nameof(ShiprocketGatewayService), client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        }).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
        {
            AllowAutoRedirect = false
        });
        services.AddScoped<ShmApi.Integrations.Razorpay.IRazorpayGatewayService, RazorpayGatewayService>();
        services.AddSingleton<IShiprocketGatewayService, ShiprocketGatewayService>();
        services.AddHttpContextAccessor();
        services.AddScoped<IApiAuditStore, SqlApiAuditService>();
        services.AddScoped<IApiAuditStore, OracleApiAuditService>();
        services.AddScoped<IApiAuditService, DualApiAuditService>();
        services.AddScoped<ShmApi.Services.IShiprocketService, LegacyShiprocketServiceAdapter>();
        services.AddScoped<ShmApi.Services.IShiprocketAuditService, LegacyShiprocketAuditServiceAdapter>();
        services.AddScoped<ShmApi.Services.Shipping.ICheckoutShippingService, ShmApi.Services.Shipping.ShiprocketCheckoutShippingService>();
        services.AddScoped<ShmApi.Services.Shipping.IShiprocketOrderWorkflowService, ShmApi.Services.Shipping.ShiprocketOrderWorkflowService>();
        services.AddScoped<ShmApi.Services.IRazorpayService, ShmApi.Services.RazorpayService>();
        services.AddSingleton<ShmApi.Services.IStorageService, ShmApi.Services.JsonStorageService>();
        services.AddSingleton<IPasswordResetEmailSender, SmtpPasswordResetEmailSender>();

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IConfiguration>();
            var connectionString = settings["Storage:BlobConnectionString"];
            if (!string.IsNullOrWhiteSpace(connectionString))
            {
                return new BlobServiceClient(connectionString);
            }

            var serviceUri = settings["Storage:BlobServiceUri"];
            if (Uri.TryCreate(serviceUri, UriKind.Absolute, out var uri))
            {
                return new BlobServiceClient(uri, new DefaultAzureCredential());
            }

            throw new InvalidOperationException(
                "Configure Storage:BlobConnectionString or Storage:BlobServiceUri before using blob storage.");
        });
        services.AddScoped<IImageStorageService, AzureBlobImageStorageService>();
        services.AddScoped<IProductService, ProductService>();

        if (configuration.GetValue<bool>("Hangfire:Enabled"))
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Hangfire is enabled but ConnectionStrings:DefaultConnection is missing.");
            }

            services.AddHangfire(options => options
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UseSqlServerStorage(connectionString, new SqlServerStorageOptions()));
            services.AddHangfireServer();
        }

        return services;
    }

    private static string? FirstConfigured(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

}
