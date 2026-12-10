using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace ShmApi.Integrations.Shiprocket;

public sealed class ShiprocketGatewayService(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<ShiprocketOptions> options) : IShiprocketGatewayService, IDisposable
{
    private static readonly Uri ExternalApi = new("https://apiv2.shiprocket.in/v1/external/");
    private static readonly Uri TokenLoginEndpoint =
        new("https://apiv2.shiprocket.in/v1/external/auth/login");
    private static readonly Uri TokenLogoutEndpoint =
        new("https://apiv2.shiprocket.in/v1/external/auth/logout");
    private static readonly Uri ServiceabilityApi = new("https://serviceability.shiprocket.in/v1/external/");
    private readonly SemaphoreSlim _authenticationLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt;

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var credentials = options.CurrentValue;
        var email = credentials.Email;
        var password = credentials.Password;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new ShiprocketApiException(
                StatusCodes.Status503ServiceUnavailable,
                "Shiprocket is not configured. Set its email and password.");
        }
        if (string.IsNullOrWhiteSpace(credentials.LoginBearerToken))
        {
            throw new ShiprocketApiException(
                StatusCodes.Status503ServiceUnavailable,
                "Shiprocket is not configured. Set its login bearer token.");
        }

        await _authenticationLock.WaitAsync(cancellationToken);
        try
        {
            if (HasValidToken())
            {
                return _token!;
            }

            using var loginRequest = new HttpRequestMessage(HttpMethod.Post, TokenLoginEndpoint)
            {
                Content = JsonContent.Create(new ShiprocketLoginRequest(email, password))
            };
            loginRequest.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                credentials.LoginBearerToken.Trim());

            using var response = await httpClientFactory
                .CreateClient(nameof(ShiprocketGatewayService))
                .SendAsync(loginRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new ShiprocketApiException(
                    StatusCodes.Status502BadGateway,
                    $"Shiprocket authentication failed with status {(int)response.StatusCode}.");
            }

            using var document = await ReadJsonAsync(response, cancellationToken);
            if (!document.RootElement.TryGetProperty("token", out var tokenValue) ||
                tokenValue.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(tokenValue.GetString()))
            {
                throw new ShiprocketApiException(
                    StatusCodes.Status502BadGateway,
                    "Shiprocket authentication response did not contain a token.");
            }

            _token = tokenValue.GetString();
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddDays(9);
            return _token!;
        }
        finally
        {
            _authenticationLock.Release();
        }
    }

    public async Task ClearTokenAsync(CancellationToken cancellationToken)
    {
        await _authenticationLock.WaitAsync(cancellationToken);
        try
        {
            _token = null;
            _tokenExpiresAt = DateTimeOffset.MinValue;
        }
        finally
        {
            _authenticationLock.Release();
        }
    }

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        var normalizedRoute = NormalizeRoute(route);
        var token = await GetTokenAsync(cancellationToken);
        var useServiceability = normalizedRoute is "blocked-pincodes" or
            "blocked-pincodes/upload" or "block-pincodes/get";
        var baseUri = useServiceability ? ServiceabilityApi : ExternalApi;
        var upstreamRoute = useServiceability
            ? normalizedRoute switch
            {
                "blocked-pincodes" when method == HttpMethod.Post => "blocked-pincodes/upload",
                "blocked-pincodes" => "block-pincodes/get",
                _ => normalizedRoute
            }
            : normalizedRoute;
        var target = method == HttpMethod.Post &&
                     normalizedRoute.Equals("auth/logout", StringComparison.OrdinalIgnoreCase)
            ? TokenLogoutEndpoint
            : new Uri(baseUri, upstreamRoute + query);
        if (!string.Equals(target.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            throw new ShiprocketApiException(
                StatusCodes.Status400BadRequest,
                "Shiprocket routes cannot change the configured API host.");
        }

        if (method == HttpMethod.Post &&
            normalizedRoute.Equals("auth/logout", StringComparison.OrdinalIgnoreCase) &&
            content is null)
        {
            content = new ByteArrayContent([]);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        using var request = new HttpRequestMessage(method, target) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await httpClientFactory.CreateClient(nameof(ShiprocketGatewayService))
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    public void Dispose() => _authenticationLock.Dispose();

    private bool HasValidToken() =>
        !string.IsNullOrEmpty(_token) && _tokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1);

    private static string NormalizeRoute(string route)
    {
        var normalized = route.TrimStart('/');
        const string externalPrefix = "v1/external/";
        while (normalized.StartsWith(externalPrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[externalPrefix.Length..];
        }
        if (normalized.Equals("v1/external", StringComparison.OrdinalIgnoreCase))
        {
            normalized = string.Empty;
        }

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

        if (ContainsTraversal(normalized) || ContainsTraversal(decoded) ||
            normalized.Equals("auth", StringComparison.OrdinalIgnoreCase) ||
            (normalized.StartsWith("auth/", StringComparison.OrdinalIgnoreCase) &&
             !normalized.Equals("auth/logout", StringComparison.OrdinalIgnoreCase)))
        {
            throw InvalidRoute();
        }

        return normalized;
    }

    private static bool ContainsTraversal(string route) =>
        route.Split('/').Any(segment => segment is "." or "..");

    private static async Task<JsonDocument> ReadJsonAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new ShiprocketApiException(
                StatusCodes.Status502BadGateway,
                "Shiprocket returned an invalid authentication response.");
        }
    }

    private static ShiprocketApiException InvalidRoute() =>
        new(StatusCodes.Status400BadRequest,
            "Provide a valid Shiprocket external API route. Authentication routes are managed by this API.");

    private sealed record ShiprocketLoginRequest(
        [property: JsonPropertyName("Email")] string Email,
        [property: JsonPropertyName("Password")] string Password);
}
