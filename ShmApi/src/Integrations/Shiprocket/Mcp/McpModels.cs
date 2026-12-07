namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed record McpClientRecord(
    string ClientId,
    string[] RedirectUris,
    string[] GrantTypes,
    string TokenEndpointAuthMethod,
    long CreatedAt,
    string? ClientName = null,
    string? ClientUri = null);

public sealed record PendingMcpAuthorization(
    string ClientId,
    string ClientName,
    string RedirectUri,
    string State,
    string CodeChallenge,
    string CodeChallengeMethod,
    string Scope,
    string? Resource,
    bool Consented,
    int FailedLogins = 0);

public sealed record McpTokenRecord(
    string ClientId,
    string ShiprocketToken,
    string Scope,
    string? Resource,
    string GrantId,
    DateTimeOffset ExpiresAt);

public sealed record McpRefreshRecord(
    string ClientId,
    string ShiprocketToken,
    string Scope,
    string? Resource,
    string GrantId,
    string LinkedAccessToken);

public sealed record McpAuthCodeRecord(
    string ClientId,
    string RedirectUri,
    string ShiprocketToken,
    string CodeChallenge,
    string CodeChallengeMethod,
    string Scope,
    string? Resource,
    DateTimeOffset ExpiresAt);

public sealed record McpBearerCredential(string AccessToken, string ShiprocketToken, string Scope, string? Resource, string GrantId, DateTimeOffset ExpiresAt);

public sealed record McpScopeDefinition(string Name, string Description);

public static class McpScopes
{
    public const string Read = "seller:read";
    public const string Write = "seller:write";
    public static readonly string[] All = [Read, Write];
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        [Read] = "View orders, tracking, shipping rates and pickup addresses",
        [Write] = "Create, ship and cancel orders; schedule pickups"
    };

    public static string[] Parse(string? raw) => string.IsNullOrWhiteSpace(raw)
        ? [Read]
        : raw.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal).ToArray();

    public static bool Has(string? raw, string required) => Parse(raw).Contains(required, StringComparer.Ordinal);
}
