using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Controllers.Auth;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using Xunit;

namespace ShmApi.Tests;

public sealed class PasswordResetTests
{
    [Fact]
    public async Task ResetLinkChangesPasswordAndCanOnlyBeUsedOnce()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-password-reset-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["DATA_FILE"] = Path.Combine(directory, "data.json")
                })
                .Build();
            var storage = new JsonStorageService(configuration);
            await storage.InitializeAsync();
            var customer = new Customer
            {
                Id = "customer-1",
                Name = "Test Customer",
                Email = "customer@example.com",
                PasswordHash = "invalid"
            };
            await storage.SaveCustomersAsync([customer]);

            var emailSender = new CapturingPasswordResetEmailSender();
            var controller = new AuthController(
                configuration,
                new TestTokenService(),
                storage,
                emailSender,
                NullLogger<AuthController>.Instance);

            var forgotResult = await controller.ForgotPassword(
                new ForgotPasswordRequest { Email = customer.Email },
                CancellationToken.None);
            Assert.Equal(StatusCodes.Status202Accepted, ((IStatusCodeActionResult)forgotResult).StatusCode);
            Assert.NotNull(customer.PasswordResetTokenHash);
            Assert.DoesNotContain(customer.PasswordResetTokenHash, emailSender.ResetUrl);

            var token = Uri.UnescapeDataString(emailSender.ResetUrl!.Split("resetToken=")[1]);
            var resetRequest = new ResetPasswordRequest
            {
                Token = token,
                Password = "new-password-123",
                ConfirmPassword = "new-password-123"
            };
            var resetResult = await controller.ResetPassword(resetRequest);
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)resetResult).StatusCode);
            Assert.Null(customer.PasswordResetTokenHash);
            Assert.Null(customer.PasswordResetExpiresAt);

            var loginResult = await controller.Login(new LoginRequest
            {
                Email = customer.Email,
                Password = resetRequest.Password
            });
            Assert.Equal(StatusCodes.Status200OK, ((IStatusCodeActionResult)loginResult).StatusCode);

            var reusedTokenResult = await controller.ResetPassword(resetRequest);
            Assert.Equal(StatusCodes.Status400BadRequest, ((IStatusCodeActionResult)reusedTokenResult).StatusCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void ResetLinkUsesConfiguredStorefrontAndKeepsTokenInFragment()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PasswordReset:BaseUrl"] = "https://shop.example.com",
                ["PasswordReset:Smtp:Host"] = "smtp.example.com",
                ["PasswordReset:Smtp:FromEmail"] = "store@example.com"
            })
            .Build();
        var sender = new SmtpPasswordResetEmailSender(configuration);

        Assert.True(sender.IsConfigured);
        Assert.Equal(
            "https://shop.example.com/account#resetToken=secret-token",
            sender.CreateResetUrl("secret-token"));
    }

    private sealed class CapturingPasswordResetEmailSender : IPasswordResetEmailSender
    {
        public bool IsConfigured => true;
        public string? ResetUrl { get; private set; }

        public string CreateResetUrl(string token) =>
            $"http://localhost:5173/account#resetToken={Uri.EscapeDataString(token)}";

        public Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken)
        {
            ResetUrl = resetUrl;
            return Task.CompletedTask;
        }
    }

    private sealed class TestTokenService : ITokenService
    {
        public AuthTokenResponse CreateToken(string subject, string email) =>
            new("test-token", DateTimeOffset.UtcNow.AddHours(1));
    }
}
