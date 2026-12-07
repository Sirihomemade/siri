using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;

namespace ShmApi.Integrations.Razorpay;

public sealed class RazorpayGatewayService(
    IHttpClientFactory httpClientFactory,
    IOptions<RazorpayOptions> options) : IRazorpayGatewayService
{
    private static readonly Uri ApiBase = new("https://api.razorpay.com/");
    private static readonly Uri OAuthBase = new("https://auth.razorpay.com/");

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        string? deviceMode,
        CancellationToken cancellationToken)
    {
        var (normalizedRoute, useOAuthHost) = NormalizeRoute(route);
        var baseUri = useOAuthHost ? OAuthBase : ApiBase;
        var target = new Uri(baseUri, normalizedRoute + query);
        if (!string.Equals(target.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            throw new RazorpayGatewayException(
                StatusCodes.Status400BadRequest,
                "Razorpay routes cannot change the configured API host.");
        }

        using var request = new HttpRequestMessage(method, target) { Content = content };
        if (useOAuthHost)
        {
            ConfigureOAuthAuthorization(request);
        }
        else
        {
            ConfigureApiAuthorization(request, normalizedRoute, deviceMode);
        }

        return await httpClientFactory.CreateClient(nameof(RazorpayGatewayService))
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private void ConfigureOAuthAuthorization(HttpRequestMessage request)
    {
        var clientId = options.Value.OAuthClientId;
        var clientSecret = options.Value.OAuthClientSecret;
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            throw new RazorpayGatewayException(
                StatusCodes.Status503ServiceUnavailable,
                "Configure Razorpay OAuth client credentials before making OAuth requests.");
        }

        request.Headers.Authorization = BasicAuthorization($"{clientId}:{clientSecret}");
    }

    private void ConfigureApiAuthorization(
        HttpRequestMessage request,
        string route,
        string? deviceMode)
    {
        var settings = options.Value;
        var isDeviceActivity = route.StartsWith("v1/devices/activity", StringComparison.OrdinalIgnoreCase);
        if (isDeviceActivity)
        {
            if (string.IsNullOrWhiteSpace(settings.KeyId))
            {
                throw new RazorpayGatewayException(
                    StatusCodes.Status503ServiceUnavailable,
                    "Razorpay device activity requires a configured key ID.");
            }

            if (deviceMode is null ||
                (!deviceMode.Equals("wired", StringComparison.OrdinalIgnoreCase) &&
                 !deviceMode.Equals("wireless", StringComparison.OrdinalIgnoreCase)))
            {
                throw new RazorpayGatewayException(
                    StatusCodes.Status400BadRequest,
                    "Set X-Razorpay-Device-Mode to wired or wireless for device activity requests.");
            }

            request.Headers.Authorization = BasicAuthorization(settings.KeyId);
            request.Headers.TryAddWithoutValidation(
                "X-Razorpay-Device-Mode",
                deviceMode.ToLowerInvariant());
            return;
        }

        if (!string.IsNullOrWhiteSpace(settings.AccessToken))
        {
            if (settings.AccessToken.Length > 4096 ||
                settings.AccessToken.Any(char.IsWhiteSpace) ||
                settings.AccessToken.Any(char.IsControl))
            {
                throw new RazorpayGatewayException(
                    StatusCodes.Status503ServiceUnavailable,
                    "The configured Razorpay access token is invalid.");
            }

            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", settings.AccessToken);
            return;
        }

        if (string.IsNullOrWhiteSpace(settings.KeyId) ||
            string.IsNullOrWhiteSpace(settings.KeySecret))
        {
            throw new RazorpayGatewayException(
                StatusCodes.Status503ServiceUnavailable,
                "Configure a Razorpay access token or both API key credentials.");
        }

        request.Headers.Authorization =
            BasicAuthorization($"{settings.KeyId}:{settings.KeySecret}");
    }

    private static AuthenticationHeaderValue BasicAuthorization(string credentials)
    {
        return new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
    }

    private static (string Route, bool UseOAuthHost) NormalizeRoute(string route)
    {
        var normalized = route.Trim('/');
        if (string.IsNullOrWhiteSpace(normalized) ||
            normalized.Length > 512 ||
            normalized.Any(char.IsControl) ||
            normalized.Contains(':') ||
            normalized.Contains('\\') ||
            normalized.Contains('?') ||
            normalized.Contains('#'))
        {
            throw InvalidRoute();
        }

        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(normalized);
        }
        catch (UriFormatException)
        {
            throw InvalidRoute();
        }

        if (ContainsTraversal(normalized) || ContainsTraversal(decoded))
        {
            throw InvalidRoute();
        }

        var useOAuthHost = normalized.StartsWith("oauth/", StringComparison.OrdinalIgnoreCase);
        if (useOAuthHost)
        {
            normalized = normalized["oauth/".Length..];
            if (normalized is not ("token" or "revoke"))
            {
                throw new RazorpayGatewayException(
                    StatusCodes.Status400BadRequest,
                    "Only Razorpay OAuth token and revoke routes are available.");
            }
        }

        return (normalized, useOAuthHost);
    }

    private static bool ContainsTraversal(string route) =>
        route.Split('/').Any(segment => segment is "." or "..");

    private static RazorpayGatewayException InvalidRoute() =>
        new(StatusCodes.Status400BadRequest, "Provide a valid Razorpay API route.");
}
