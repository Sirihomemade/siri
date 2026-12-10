using System.Net.Http.Json;
using System.Text.Json;

namespace ShmApi.Services;

public sealed class ShiprocketService : IShiprocketService
{
    private static readonly Uri ExternalApi = new("https://apiv2.shiprocket.in/v1/external/");
    private static readonly Uri ServiceabilityApi = new("https://serviceability.shiprocket.in/v1/external/");
    private readonly IConfiguration _configuration;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly SemaphoreSlim _authenticationLock = new(1, 1);
    private string? _token;
    private DateTimeOffset _tokenExpiresAt;

    public ShiprocketService(IConfiguration configuration, IHttpClientFactory httpClientFactory)
    {
        _configuration = configuration;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var email = _configuration["SHIPROCKET_EMAIL"];
        var password = _configuration["SHIPROCKET_PASSWORD"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            throw new ShiprocketApiException(StatusCodes.Status503ServiceUnavailable,
                "Shiprocket is not configured. Set SHIPROCKET_EMAIL and SHIPROCKET_PASSWORD.");
        }

        if (!string.IsNullOrEmpty(_token) && _tokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
        {
            return _token;
        }

        await _authenticationLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrEmpty(_token) && _tokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1))
            {
                return _token;
            }

            using var response = await _httpClientFactory.CreateClient(nameof(ShiprocketService))
                .PostAsJsonAsync(new Uri(ExternalApi, "auth/login"), new { email, password }, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new ShiprocketApiException(StatusCodes.Status502BadGateway,
                    $"Shiprocket authentication failed with status {(int)response.StatusCode}.");
            }

            JsonDocument document;
            try
            {
                document = await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            }
            catch (JsonException)
            {
                throw new ShiprocketApiException(StatusCodes.Status502BadGateway,
                    "Shiprocket returned an invalid authentication response.");
            }
            using (document)
            {
                if (!document.RootElement.TryGetProperty("token", out var tokenValue) ||
                    tokenValue.ValueKind != JsonValueKind.String ||
                    string.IsNullOrWhiteSpace(tokenValue.GetString()))
                {
                    throw new ShiprocketApiException(StatusCodes.Status502BadGateway,
                        "Shiprocket authentication response did not contain a token.");
                }

                var token = tokenValue.GetString()!;
                _token = token;
                _tokenExpiresAt = DateTimeOffset.UtcNow.AddDays(9);
                return token;
            }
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
        var serviceabilityRequest = IsServiceabilityRoute(normalizedRoute);
        var baseUri = serviceabilityRequest ? ServiceabilityApi : ExternalApi;
        var relativeRoute = serviceabilityRequest
            ? normalizedRoute switch
            {
                "blocked-pincodes" when method == HttpMethod.Post => "blocked-pincodes/upload",
                "blocked-pincodes" => "block-pincodes/get",
                _ => normalizedRoute
            }
            : normalizedRoute;
        var target = new Uri(baseUri, relativeRoute + query);
        if (!string.Equals(target.Host, baseUri.Host, StringComparison.OrdinalIgnoreCase))
        {
            throw new ShiprocketApiException(StatusCodes.Status400BadRequest,
                "Shiprocket routes cannot change the configured API host.");
        }
        using var request = new HttpRequestMessage(method, target)
        {
            Content = content
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await _httpClientFactory.CreateClient(nameof(ShiprocketService))
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
    }

    private static bool IsServiceabilityRoute(string route) =>
        route is "blocked-pincodes" or "blocked-pincodes/upload" or "block-pincodes/get";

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
            normalized.Contains(':') ||
            normalized.Contains('\\') ||
            normalized.Contains('?') ||
            normalized.Contains('#') ||
            normalized.Split('/').Any(segment => segment is "." or "..") ||
            (normalized.StartsWith("auth/", StringComparison.OrdinalIgnoreCase) &&
             !normalized.Equals("auth/logout", StringComparison.OrdinalIgnoreCase)) ||
            normalized.Equals("auth", StringComparison.OrdinalIgnoreCase))
        {
            throw new ShiprocketApiException(StatusCodes.Status400BadRequest,
                "Provide a valid Shiprocket external API route. Authentication routes are managed by this API.");
        }

        return normalized;
    }
}

public sealed class ShiprocketApiException : Exception
{
    public ShiprocketApiException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}
