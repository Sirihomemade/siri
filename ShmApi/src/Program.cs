using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using ShmApi.Services;
using Serilog;
using ShmApi.OpenApi;
using ShmApi.Config;
using ShmApi.Middleware;
using ShmApi.Integrations.Shiprocket.Mcp;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Server;
using StackExchange.Redis;
using Microsoft.Extensions.Hosting;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

if (string.Equals(Environment.GetEnvironmentVariable("MCP_TRANSPORT"), "STDIO", StringComparison.OrdinalIgnoreCase))
{
    await RunShiprocketMcpStdioAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
var mcpSection = builder.Configuration.GetSection("ShiprocketMcp");
string? McpValue(string key, string envName) =>
    string.IsNullOrWhiteSpace(mcpSection[key]) ? builder.Configuration[envName] : mcpSection[key];
var mcpOptions = new ShiprocketMcpOptions
{
    Enabled = mcpSection.GetValue("Enabled", false),
    OAuthIssuer = McpValue("OAUTH_ISSUER", "OAUTH_ISSUER"),
    TokenEncryptionKey = McpValue("TOKEN_ENC_KEY", "TOKEN_ENC_KEY"),
    RedisHost = McpValue("REDIS_HOST", "REDIS_HOST"),
    RedisPort = int.TryParse(McpValue("REDIS_PORT", "REDIS_PORT"), out var redisPort) ? redisPort : 6379,
    RedisPassword = McpValue("REDIS_PASSWORD", "REDIS_PASSWORD"),
    RedisTls = bool.TryParse(McpValue("REDIS_TLS", "REDIS_TLS"), out var redisTls) && redisTls
};
if (mcpOptions.Enabled && builder.Environment.IsProduction())
{
    if (string.IsNullOrWhiteSpace(mcpOptions.OAuthIssuer) || string.IsNullOrWhiteSpace(mcpOptions.TokenEncryptionKey) || string.IsNullOrWhiteSpace(mcpOptions.RedisHost))
        throw new InvalidOperationException("Shiprocket MCP production requires OAUTH_ISSUER, TOKEN_ENC_KEY, and REDIS_HOST.");
}

builder.Host.UseSerilog((context, services, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());

builder.Services.AddApplicationInsightsTelemetry();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Siri HomeMades API",
        Version = "v1",
        Description = "API for Siri HomeMades commerce, payments, and shipping integrations."
    });
    options.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "ShmApi.xml"));
    options.TagActionsBy(description =>
    [
        SwaggerTag(description.ActionDescriptor.RouteValues.TryGetValue("controller", out var controller)
            ? controller
            : null)
    ]);
    options.CustomOperationIds(description =>
    {
        var hasController = description.ActionDescriptor.RouteValues.TryGetValue("controller", out var controllerName)
            && !string.IsNullOrWhiteSpace(controllerName);
        var hasAction = description.ActionDescriptor.RouteValues.TryGetValue("action", out var actionName)
            && !string.IsNullOrWhiteSpace(actionName);
        var method = description.HttpMethod ?? "HTTP";
        if (!hasController && !hasAction)
        {
            var route = System.Text.RegularExpressions.Regex.Replace(
                description.RelativePath ?? "Api",
                "[^A-Za-z0-9]+",
                "_").Trim('_');
            return $"{method}_{route}";
        }

        var controller = hasController ? controllerName! : "Api";
        var action = hasAction ? actionName! : "Operation";
        if (controller.StartsWith("Shm", StringComparison.Ordinal))
        {
            controller = controller["Shm".Length..];
        }
        return $"{method}_{controller}_{action}";
    });
    options.OperationFilter<EndpointTitleOperationFilter>();
    options.ResolveConflictingActions(actions => actions
        .OrderByDescending(action =>
            action.ActionDescriptor.DisplayName?.StartsWith(
                "ShmApi.",
                StringComparison.Ordinal) == true)
        .First());
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Enter an administrator JWT."
    });
    options.OperationFilter<AdminBearerSecurityOperationFilter>();
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var appOrigins = builder.Configuration["APP_ORIGINS"]
    ?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    ?? Array.Empty<string>();
if (appOrigins.Length == 0)
{
    appOrigins =
    [
        "http://localhost:5173",
        "http://127.0.0.1:5173",
        "http://localhost:5174",
        "http://127.0.0.1:5174"
    ];
}
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(appOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("PasswordReset", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true
        }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { error = "Too many password reset requests. Try again later." },
            cancellationToken);
    };
});
builder.Services.AddShmAuthentication(builder.Configuration);
builder.Services.AddShmInfrastructure(builder.Configuration);
if (mcpOptions.Enabled)
{
    builder.Services.Configure<ShiprocketMcpOptions>(options =>
    {
        options.Enabled = mcpOptions.Enabled;
        options.OAuthIssuer = mcpOptions.OAuthIssuer;
        options.TokenEncryptionKey = mcpOptions.TokenEncryptionKey;
        options.RedisHost = mcpOptions.RedisHost;
        options.RedisPort = mcpOptions.RedisPort;
        options.RedisPassword = mcpOptions.RedisPassword;
        options.RedisTls = mcpOptions.RedisTls;
    });
    if (!string.IsNullOrWhiteSpace(mcpOptions.RedisHost))
    {
        builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redis = new ConfigurationOptions
            {
                AbortOnConnectFail = false,
                Ssl = mcpOptions.RedisTls
            };
            redis.EndPoints.Add(mcpOptions.RedisHost, mcpOptions.RedisPort);
            if (!string.IsNullOrWhiteSpace(mcpOptions.RedisPassword)) redis.Password = mcpOptions.RedisPassword;
            return ConnectionMultiplexer.Connect(redis);
        });
    }
    builder.Services.AddSingleton<McpSecretProtector>();
    builder.Services.AddSingleton<IMcpOAuthStore, McpOAuthStore>();
    builder.Services.AddSingleton<McpClientMetadataResolver>();
    builder.Services.AddSingleton<McpCredentialContext>();
    builder.Services.AddSingleton<ShiprocketMcpClient>();
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("ShiprocketMcpRead", policy => policy.RequireAuthenticatedUser().RequireClaim("scope", McpScopes.Read));
        options.AddPolicy("ShiprocketMcpWrite", policy => policy.RequireAuthenticatedUser().RequireClaim("scope", McpScopes.Write));
    });
    builder.Services.AddHttpClient(nameof(ShiprocketMcpClient), client => client.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddMcpServer()
        .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
        .AddAuthorizationFilters()
        .WithTools<ShiprocketMcpTools>();
    builder.Services.AddRateLimiter(options =>
    {
        options.AddPolicy("ShiprocketMcpOAuth", context => RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
        options.OnRejected = async (context, cancellationToken) =>
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.HttpContext.Response.WriteAsJsonAsync(
                new { error = "too_many_requests", error_description = "Rate limit exceeded. Try again later." },
                cancellationToken);
        };
    });
}

var app = builder.Build();
await app.Services.GetRequiredService<IStorageService>().InitializeAsync();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSerilogRequestLogging();
app.UseSwagger();
app.UseSwaggerUI(options =>
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "ShmApi v1"));
app.UseHttpsRedirection();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
if (mcpOptions.Enabled)
{
    app.UseShiprocketMcpBearer();
}
app.MapOpenApi();
app.MapControllers();
app.MapFallbackToFile("index.html");
if (mcpOptions.Enabled)
{
    app.MapShiprocketMcpOAuth();
    app.MapMcp("/mcp");
}

app.Run();

static string SwaggerTag(string? controller)
{
    if (string.IsNullOrWhiteSpace(controller)) return "API";
    if (controller.StartsWith("ShmShiprocket", StringComparison.Ordinal))
    {
        var category = controller["ShmShiprocket".Length..];
        return category switch
        {
            "CreateUpdateOrder" => "Shiprocket - Orders",
            "HyperlocalOrders" => "Shiprocket - Hyperlocal Orders",
            "HyperlocalCouriers" => "Shiprocket - Hyperlocal Couriers",
            "LabelsManifestsInvoice" => "Shiprocket - Labels, Manifests and Invoices",
            "ReturnExchangeOrders" => "Shiprocket - Returns and Exchanges",
            "StatementDetails" => "Shiprocket - Account Statements",
            "PickupAddresses" => "Shiprocket - Pickup Addresses",
            "Authentication" => "Shiprocket - Authentication",
            "DiscrepancyDetails" => "Shiprocket - Billing Discrepancies",
            "FileImports" => "Shiprocket - File Imports",
            "Ndr" => "Shiprocket - NDR",
            "Wrapper" => "Shiprocket - Wrapper API",
            _ => $"Shiprocket - {Humanize(category)}"
        };
    }

    return controller switch
    {
        "ShmProducts" => "Products - Legacy API",
        "Products" => "Products",
        "Payments" or "ShmPayments" => "Razorpay Payments",
        "ShmSupport" => "Support",
        "Razorpay" => "Razorpay API",
        "ShmCrm" => "CRM and Reporting",
        "ShmCheckout" => "Checkout",
        "Auth" => "Authentication",
        _ => Humanize(controller)
    };
}

static string Humanize(string value) =>
    System.Text.RegularExpressions.Regex.Replace(value, "(?<=[a-z0-9])(?=[A-Z])", " ");

static async Task RunShiprocketMcpStdioAsync(string[] args)
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
    var mcpSection = builder.Configuration.GetSection("ShiprocketMcp");
    var options = new ShiprocketMcpOptions
    {
        TokenEncryptionKey = string.IsNullOrWhiteSpace(mcpSection["TOKEN_ENC_KEY"])
            ? builder.Configuration["TOKEN_ENC_KEY"]
            : mcpSection["TOKEN_ENC_KEY"]
    };
    builder.Services.Configure<ShiprocketMcpOptions>(value => value.TokenEncryptionKey = options.TokenEncryptionKey);
    builder.Services.AddHttpContextAccessor();
    builder.Services.AddSingleton<McpSecretProtector>();
    builder.Services.AddSingleton<IMcpOAuthStore, McpOAuthStore>();
    builder.Services.AddSingleton<McpCredentialContext>();
    builder.Services.AddSingleton<ShiprocketMcpClient>();
    builder.Services.AddHttpClient(nameof(ShiprocketMcpClient), client => client.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddMcpServer()
        .WithStdioServerTransport()
        .WithTools<ShiprocketMcpTools>();

    var host = builder.Build();
    var email = Environment.GetEnvironmentVariable("SELLER_EMAIL");
    var password = Environment.GetEnvironmentVariable("SELLER_PASSWORD");
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        throw new InvalidOperationException("SELLER_EMAIL and SELLER_PASSWORD are required for stdio MCP mode.");
    var sellerToken = await host.Services.GetRequiredService<ShiprocketMcpClient>().LoginAsync(email, password, CancellationToken.None);
    host.Services.GetRequiredService<McpCredentialContext>().StdioCredential = new McpBearerCredential(
        "", sellerToken, string.Join(' ', McpScopes.All), null, "stdio", DateTimeOffset.MaxValue);
    await host.RunAsync();
}

public partial class Program
{
}
