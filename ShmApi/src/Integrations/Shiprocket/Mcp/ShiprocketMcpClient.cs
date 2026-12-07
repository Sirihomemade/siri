using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class ShiprocketMcpClient(IHttpClientFactory clients, IMcpOAuthStore store, McpCredentialContext credentialContext)
{
    private static readonly Uri Api = new("https://apiv2.shiprocket.in/v1/external/");
    private static readonly Uri Serviceability = new("https://serviceability.shiprocket.in/v1/external/");

    public async Task<JsonDocument> GetAsync(string token, string route, CancellationToken ct, bool serviceability = false)
    {
        using var request = Create(HttpMethod.Get, serviceability ? new Uri(Serviceability, route) : new Uri(Api, route), token);
        using var response = await clients.CreateClient(nameof(ShiprocketMcpClient)).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        await HandleUnauthorizedAsync(response, ct);
        return await ReadAsync(response, ct);
    }

    public async Task<JsonDocument> PostAsync(string token, string route, object body, CancellationToken ct)
    {
        using var request = Create(HttpMethod.Post, new Uri(Api, route), token);
        request.Content = JsonContent.Create(body);
        using var response = await clients.CreateClient(nameof(ShiprocketMcpClient)).SendAsync(request, ct);
        await HandleUnauthorizedAsync(response, ct);
        return await ReadAsync(response, ct);
    }

    public async Task<string> LoginAsync(string email, string password, CancellationToken ct)
    {
        using var response = await clients.CreateClient(nameof(ShiprocketMcpClient)).PostAsJsonAsync(
            "https://apiv2.shiprocket.in/v1/external/auth/login", new { email, password }, ct);
        using var result = await ReadAsync(response, ct);
        return result.RootElement.TryGetProperty("token", out var token) && token.ValueKind == JsonValueKind.String
            ? token.GetString()!
            : throw new HttpRequestException("Shiprocket login response did not contain a token.");
    }

    private async Task HandleUnauthorizedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized) return;
        if (credentialContext.Current is { AccessToken.Length: > 0 } credential)
            await store.RevokeAsync(credential.AccessToken, "access_token", ct);
        throw new UnauthorizedAccessException("Shiprocket credentials expired. Reconnect the Shiprocket MCP integration.");
    }

    private static HttpRequestMessage Create(HttpMethod method, Uri uri, string token)
    {
        var request = new HttpRequestMessage(method, uri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var json = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Shiprocket returned HTTP {(int)response.StatusCode}: {Limit(json)}", null, response.StatusCode);
        try { return JsonDocument.Parse(json); }
        catch (JsonException exception) { throw new HttpRequestException("Shiprocket returned invalid JSON.", exception, response.StatusCode); }
    }

    private static string Limit(string text) => text.Length <= 2048 ? text : text[..2048];
}
