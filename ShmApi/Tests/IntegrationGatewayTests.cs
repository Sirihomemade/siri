using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using ShmApi.Integrations.Razorpay;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Data;
using ShmApi.Utilities;
using Xunit;

namespace ShmApi.Tests;

public sealed class IntegrationGatewayTests
{
    [Fact]
    public async Task RazorpayGatewayRejectsMissingCredentials()
    {
        var service = new RazorpayGatewayService(
            new TestHttpClientFactory(),
            Options.Create(new RazorpayOptions()));

        var exception = await Assert.ThrowsAsync<RazorpayGatewayException>(() =>
            service.SendAsync(
                HttpMethod.Get,
                "v1/orders",
                string.Empty,
                null,
                null,
                CancellationToken.None));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.StatusCode);
    }

    [Fact]
    public async Task RazorpayGatewayRejectsExternalHostsInRoutes()
    {
        var service = new RazorpayGatewayService(
            new TestHttpClientFactory(),
            Options.Create(new RazorpayOptions()));

        var exception = await Assert.ThrowsAsync<RazorpayGatewayException>(() =>
            service.SendAsync(
                HttpMethod.Get,
                "https://example.com/v1/orders",
                string.Empty,
                null,
                null,
                CancellationToken.None));

        Assert.Equal(StatusCodes.Status400BadRequest, exception.StatusCode);
    }

    [Fact]
    public async Task ShiprocketGatewayRejectsMissingCredentials()
    {
        var service = new ShiprocketGatewayService(
            new TestHttpClientFactory(),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions()));

        var exception = await Assert.ThrowsAsync<ShiprocketApiException>(
            () => service.GetTokenAsync(CancellationToken.None));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.StatusCode);
    }

    [Fact]
    public async Task ShiprocketGatewayRejectsMissingLoginBearerToken()
    {
        var service = new ShiprocketGatewayService(
            new TestHttpClientFactory(),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions
            {
                Email = "api@example.com",
                Password = "test-password"
            }));

        var exception = await Assert.ThrowsAsync<ShiprocketApiException>(
            () => service.GetTokenAsync(CancellationToken.None));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, exception.StatusCode);
    }

    [Fact]
    public async Task ShiprocketGatewayRejectsExternalHostsInRoutes()
    {
        var service = new ShiprocketGatewayService(
            new TestHttpClientFactory(),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions()));

        var exception = await Assert.ThrowsAsync<ShiprocketApiException>(() =>
            service.SendAsync(
                HttpMethod.Get,
                "https://example.com/orders",
                string.Empty,
                null,
                CancellationToken.None));

        Assert.Equal(StatusCodes.Status400BadRequest, exception.StatusCode);
    }

    [Fact]
    public async Task ShiprocketAuthenticationUsesDocumentedFullUrls()
    {
        var handler = new RecordingHttpMessageHandler();
        var service = new ShiprocketGatewayService(
            new RecordingHttpClientFactory(handler),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions
            {
                Email = "api@example.com",
                Password = "test-password",
                LoginBearerToken = "pre-login-token"
            }));

        await service.GetTokenAsync(CancellationToken.None);
        using var logoutResponse = await service.SendAsync(
            HttpMethod.Post,
            "auth/logout",
            string.Empty,
            null,
            CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(
            "https://apiv2.shiprocket.in/v1/external/auth/login",
            handler.Requests[0].RequestUri!.AbsoluteUri);
        using var loginBody = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("api@example.com", loginBody.RootElement.GetProperty("Email").GetString());
        Assert.Equal("test-password", loginBody.RootElement.GetProperty("Password").GetString());
        Assert.Equal("Bearer pre-login-token", handler.Requests[0].Authorization);
        Assert.Equal(
            "https://apiv2.shiprocket.in/v1/external/auth/logout",
            handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Equal("application/json", handler.Requests[1].ContentType);
        Assert.Equal("Bearer test-token", handler.Requests[1].Authorization);
    }

    [Fact]
    public async Task ShiprocketOperationsUseDocumentedFullApiBases()
    {
        var handler = new RecordingHttpMessageHandler();
        var service = new ShiprocketGatewayService(
            new RecordingHttpClientFactory(handler),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions
            {
                Email = "api@example.com",
                Password = "test-password",
                LoginBearerToken = "pre-login-token"
            }));

        using var ordersResponse = await service.SendAsync(
            HttpMethod.Get, "orders", "", null, CancellationToken.None);
        using var blockedPincodesResponse = await service.SendAsync(
            HttpMethod.Get, "block-pincodes/get", "", null, CancellationToken.None);
        using var serviceabilityResponse = await service.SendAsync(
            HttpMethod.Get, "courier/serviceability/", "?pickup_postcode=560015", null, CancellationToken.None);

        Assert.Equal(
            "https://apiv2.shiprocket.in/v1/external/orders",
            handler.Requests[1].RequestUri!.AbsoluteUri);
        Assert.Equal(
            "https://serviceability.shiprocket.in/v1/external/block-pincodes/get",
            handler.Requests[2].RequestUri!.AbsoluteUri);
        Assert.Equal(
            "https://apiv2.shiprocket.in/v1/external/courier/serviceability/?pickup_postcode=560015",
            handler.Requests[3].RequestUri!.AbsoluteUri);
        Assert.Equal(1, handler.Requests.Count(request =>
            request.RequestUri!.AbsolutePath.EndsWith("/auth/login", StringComparison.Ordinal)));
        Assert.Equal("Bearer test-token", handler.Requests[1].Authorization);
        Assert.Equal("Bearer test-token", handler.Requests[2].Authorization);
        Assert.Equal("Bearer test-token", handler.Requests[3].Authorization);
    }

    [Fact]
    public async Task ShiprocketGatewayDoesNotDuplicateExternalPrefix()
    {
        var handler = new RecordingHttpMessageHandler();
        var service = new ShiprocketGatewayService(
            new RecordingHttpClientFactory(handler),
            new TestOptionsMonitor<ShiprocketOptions>(new ShiprocketOptions
            {
                Email = "api@example.com",
                Password = "test-password",
                LoginBearerToken = "pre-login-token"
            }));

        using var response = await service.SendAsync(
            HttpMethod.Get,
            "v1/external/v1/external/orders",
            string.Empty,
            null,
            CancellationToken.None);

        Assert.Equal(
            "https://apiv2.shiprocket.in/v1/external/orders",
            handler.Requests[1].RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task SqlAuditRejectsRequestsWithoutConfiguredDatabase()
    {
        var configuration = new ConfigurationBuilder().Build();
        var audit = new SqlApiAuditService(configuration);

        await Assert.ThrowsAsync<ApiAuditException>(() =>
            audit.BeginAsync(
                "Razorpay",
                HttpMethods.Get,
                "v1/orders",
                CancellationToken.None));
    }

    [Fact]
    public void JwtTokenServiceAssignsAdminRoleOnlyToAllowlistedEmail()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:SigningKey"] = new string('k', 32),
                ["Authentication:AdminEmails:0"] = "admin@example.com"
            })
            .Build();
        var service = new JwtTokenService(configuration);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(
            service.CreateToken("admin-id", "admin@example.com").AccessToken);

        Assert.Contains(token.Claims, claim =>
            claim.Type == ClaimTypes.Role && claim.Value == "Admin");
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new HttpClientHandler());
    }

    private sealed class RecordingHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class RecordingHttpMessageHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(
                request.RequestUri,
                request.Content?.Headers.ContentType?.MediaType,
                request.Headers.Authorization?.ToString(),
                body));

            var isLogin = request.RequestUri?.AbsolutePath.EndsWith(
                "/auth/login", StringComparison.Ordinal) == true;
            var response = new HttpResponseMessage(
                isLogin ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.NoContent);
            if (isLogin)
            {
                response.Content = new StringContent("{\"token\":\"test-token\"}");
                response.Content.Headers.ContentType =
                    new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            }

            return response;
        }
    }

    private sealed record RecordedRequest(
        Uri? RequestUri,
        string? ContentType,
        string? Authorization,
        string? Body);

    private sealed class TestOptionsMonitor<TOptions>(TOptions value) : IOptionsMonitor<TOptions>
        where TOptions : class
    {
        public TOptions CurrentValue => value;

        public TOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<TOptions, string?> listener) => null;
    }
}
