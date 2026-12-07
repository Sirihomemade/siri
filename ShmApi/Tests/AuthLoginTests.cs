using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShmApi.Config;
using ShmApi.Controllers.Auth;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using Xunit;

namespace ShmApi.Tests;

public sealed class AuthLoginTests
{
    [Fact]
    public async Task AdminBootstrapStoresUsernameAndLoginAcceptsUsernameOrEmail()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-auth-login-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var tokens = new List<string>();
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DATA_FILE"] = Path.Combine(directory, "data.json"),
                    ["ADMIN_BOOTSTRAP_KEY"] = "test-bootstrap-key"
                })
                .Build();
            var storage = new JsonStorageService(configuration);
            await storage.InitializeAsync();
            var controller = CreateController(configuration, storage);
            const string password = "Strong-password-123!";

            var bootstrapResult = await controller.BootstrapAdmin(new BootstrapAdminRequest
            {
                BootstrapKey = "test-bootstrap-key",
                Username = "store-manager",
                Email = "admin@example.com",
                Name = "Store Manager",
                Password = password,
                ConfirmPassword = password
            });

            Assert.Equal(StatusCodes.Status201Created, ((IStatusCodeActionResult)bootstrapResult).StatusCode);
            var bootstrapResponse = Assert.IsType<AuthResponse>(Assert.IsType<ObjectResult>(bootstrapResult).Value);
            Assert.Equal("store-manager", bootstrapResponse.Customer.Username);
            tokens.Add(bootstrapResponse.Token);

            var usernameResult = await controller.Login(new LoginRequest
            {
                Username = "STORE-MANAGER",
                Password = password
            });
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)usernameResult).StatusCode);
            tokens.Add(Assert.IsType<AuthResponse>(Assert.IsType<OkObjectResult>(usernameResult).Value).Token);

            var emailResult = await controller.Login(new LoginRequest
            {
                Email = "ADMIN@example.com",
                Password = password
            });
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)emailResult).StatusCode);
            tokens.Add(Assert.IsType<AuthResponse>(Assert.IsType<OkObjectResult>(emailResult).Value).Token);

            controller.ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, bootstrapResponse.Customer.Id),
                        new Claim(ClaimTypes.Role, "Admin")
                    ], "test"))
                }
            };
            var updateResult = await controller.UpdateAdminUsername(
                new UpdateAdminUsernameRequest { Username = "new-manager" });
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)updateResult.Result!).StatusCode);
            var updatedCustomer = Assert.IsType<CustomerDto>(
                Assert.IsType<OkObjectResult>(updateResult.Result).Value);
            Assert.Equal("new-manager", updatedCustomer.Username);

            var updatedUsernameResult = await controller.Login(new LoginRequest
            {
                Username = "NEW-MANAGER",
                Password = password
            });
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)updatedUsernameResult).StatusCode);
            tokens.Add(Assert.IsType<AuthResponse>(Assert.IsType<OkObjectResult>(updatedUsernameResult).Value).Token);
        }
        finally
        {
            foreach (var token in tokens)
            {
                SessionStore.RemoveSession(token);
            }
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task AdminBootstrapRejectsUsernameAlreadyUsedByAnotherCustomer()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-auth-username-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DATA_FILE"] = Path.Combine(directory, "data.json"),
                    ["ADMIN_BOOTSTRAP_KEY"] = "test-bootstrap-key"
                })
                .Build();
            var storage = new JsonStorageService(configuration);
            await storage.InitializeAsync();
            await storage.SaveCustomersAsync(
            [
                new Customer
                {
                    Id = "customer-1",
                    Name = "Existing Customer",
                    Username = "store-manager",
                    Email = "customer@example.com",
                    PasswordHash = "unused",
                    Role = "customer"
                }
            ]);
            var controller = CreateController(configuration, storage);
            const string password = "Strong-password-123!";

            var result = await controller.BootstrapAdmin(new BootstrapAdminRequest
            {
                BootstrapKey = "test-bootstrap-key",
                Username = "store-manager",
                Email = "admin@example.com",
                Password = password,
                ConfirmPassword = password
            });

            Assert.Equal(StatusCodes.Status409Conflict, ((IStatusCodeActionResult)result).StatusCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task AdminSessionTokenIsAcceptedByBearerAuthentication()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddShmAuthentication(configuration);
        using var provider = services.BuildServiceProvider();

        var token = Guid.NewGuid().ToString("N");
        SessionStore.SetSession(token, "admin@example.com", "admin-1", "admin");
        try
        {
            var options = provider
                .GetRequiredService<IOptionsMonitor<JwtBearerOptions>>()
                .Get(JwtBearerDefaults.AuthenticationScheme);
            var httpContext = new DefaultHttpContext();
            httpContext.Request.Headers.Authorization = $"Bearer {token}";
            var context = new MessageReceivedContext(
                httpContext,
                new AuthenticationScheme(
                    JwtBearerDefaults.AuthenticationScheme,
                    JwtBearerDefaults.AuthenticationScheme,
                    typeof(JwtBearerHandler)),
                options);

            await options.Events.OnMessageReceived(context);

            Assert.NotNull(context.Principal);
            Assert.True(context.Principal.IsInRole("Admin"));
            Assert.Equal("admin-1", context.Principal.FindFirstValue(ClaimTypes.NameIdentifier));
        }
        finally
        {
            SessionStore.RemoveSession(token);
        }
    }

    private static AuthController CreateController(IConfiguration configuration, IStorageService storage) =>
        new(
            configuration,
            new TestTokenService(),
            storage,
            new TestPasswordResetEmailSender(),
            NullLogger<AuthController>.Instance);

    private sealed class TestTokenService : ITokenService
    {
        public AuthTokenResponse CreateToken(string subject, string email) =>
            new("test-token", DateTimeOffset.UtcNow.AddHours(1));
    }

    private sealed class TestPasswordResetEmailSender : IPasswordResetEmailSender
    {
        public bool IsConfigured => false;
        public string CreateResetUrl(string token) => throw new NotSupportedException();
        public Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
