using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using StackExchange.Redis;

namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class McpOAuthStore(
    McpSecretProtector protector,
    IConnectionMultiplexer? redis = null) : IMcpOAuthStore
{
    private sealed record CacheEntry(string Value, DateTimeOffset? ExpiresAt);
    private static readonly ConcurrentDictionary<string, CacheEntry> Memory = new(StringComparer.Ordinal);
    private static readonly TimeSpan PendingTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CodeTtl = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan AccessTtl = TimeSpan.FromHours(1);
    private static readonly TimeSpan RefreshTtl = TimeSpan.FromDays(30);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IDatabase? _database = redis?.GetDatabase();

    public async Task<McpClientRecord> RegisterClientAsync(string[] redirects, string[] grants, string authMethod, string? name, string? uri, CancellationToken ct)
    {
        var id = "sr_client_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var client = new McpClientRecord(id, redirects, grants, authMethod, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), name, uri);
        await PutAsync("client:" + id, client, null, false, ct);
        return client;
    }

    public Task<McpClientRecord?> GetClientAsync(string clientId, CancellationToken ct) => GetAsync<McpClientRecord>("client:" + clientId, false, ct);

    public async Task<string> CreatePendingAsync(PendingMcpAuthorization pending, CancellationToken ct)
    {
        var transaction = "txn_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await PutAsync("txn:" + transaction, pending, PendingTtl, false, ct);
        return transaction;
    }

    public Task<PendingMcpAuthorization?> GetPendingAsync(string transaction, CancellationToken ct) => GetAsync<PendingMcpAuthorization>("txn:" + transaction, false, ct);

    public async Task<PendingMcpAuthorization?> UpdatePendingAsync(string transaction, Func<PendingMcpAuthorization, PendingMcpAuthorization> update, CancellationToken ct)
    {
        var current = await GetPendingAsync(transaction, ct);
        if (current is null) return null;
        var changed = update(current);
        await PutAsync("txn:" + transaction, changed, PendingTtl, false, ct);
        return changed;
    }

    public Task<PendingMcpAuthorization?> ConsumePendingAsync(string transaction, CancellationToken ct) => TakeAsync<PendingMcpAuthorization>("txn:" + transaction, false, ct);

    public Task PutCodeAsync(string code, McpAuthCodeRecord data, CancellationToken ct) => PutAsync("code:" + code, data, CodeTtl, true, ct);
    public Task<McpAuthCodeRecord?> ConsumeCodeAsync(string code, CancellationToken ct) => TakeAsync<McpAuthCodeRecord>("code:" + code, true, ct);

    public async Task<(string AccessToken, string RefreshToken)> IssueTokensAsync(string clientId, string sellerToken, string scope, string? resource, string? grantId, CancellationToken ct)
    {
        var access = "mcp_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var refresh = "mcp_r_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        var grant = grantId ?? "grant_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var token = new McpBearerCredential(access, sellerToken, scope, resource, grant, DateTimeOffset.UtcNow.Add(AccessTtl));
        var refreshData = new McpRefreshRecord(clientId, sellerToken, scope, resource, grant, access);
        await PutAsync("access:" + access, token, AccessTtl, true, ct);
        await PutAsync("refresh:" + refresh, refreshData, RefreshTtl, true, ct);
        await PutAsync("access-refresh:" + access, refresh, RefreshTtl, false, ct);
        return (access, refresh);
    }

    public Task<McpBearerCredential?> GetAccessTokenAsync(string token, CancellationToken ct) => GetAsync<McpBearerCredential>("access:" + token, true, ct);

    public async Task<(string AccessToken, string RefreshToken, McpBearerCredential Credential)?> RotateRefreshTokenAsync(string token, CancellationToken ct)
    {
        var record = await TakeAsync<McpRefreshRecord>("refresh:" + token, true, ct);
        if (record is null) return null;
        await DeleteAsync("access:" + record.LinkedAccessToken, ct);
        await DeleteAsync("access-refresh:" + record.LinkedAccessToken, ct);
        var issued = await IssueTokensAsync(record.ClientId, record.ShiprocketToken, record.Scope, record.Resource, record.GrantId, ct);
        var credential = await GetAccessTokenAsync(issued.AccessToken, ct);
        return credential is null ? null : (issued.AccessToken, issued.RefreshToken, credential);
    }

    public async Task RevokeAsync(string token, string? hint, CancellationToken ct)
    {
        if (hint != "refresh_token")
        {
            var refresh = await GetRawAsync("shm:mcp:access-refresh:" + token, ct);
            if (refresh is not null)
            {
                await DeleteAsync("access:" + token, ct);
                await DeleteAsync("access-refresh:" + token, ct);
                await DeleteAsync("refresh:" + refresh, ct);
                return;
            }
        }
        var refreshData = await TakeAsync<McpRefreshRecord>("refresh:" + token, true, ct);
        if (refreshData is not null)
        {
            await DeleteAsync("access:" + refreshData.LinkedAccessToken, ct);
            await DeleteAsync("access-refresh:" + refreshData.LinkedAccessToken, ct);
        }
    }

    private async Task PutAsync<T>(string key, T value, TimeSpan? ttl, bool sensitive, CancellationToken ct)
    {
        var serialized = Serialize(value, sensitive);
        if (_database is not null)
        {
            await _database.StringSetAsync("shm:mcp:" + key, serialized, ttl);
            return;
        }
        Memory["shm:mcp:" + key] = new CacheEntry(serialized, ttl is null ? null : DateTimeOffset.UtcNow.Add(ttl.Value));
    }

    private async Task<T?> GetAsync<T>(string key, bool sensitive, CancellationToken ct)
    {
        var raw = await GetRawAsync("shm:mcp:" + key, ct);
        return raw is null ? default : Deserialize<T>(raw, sensitive);
    }

    private async Task<T?> TakeAsync<T>(string key, bool sensitive, CancellationToken ct)
    {
        var fullKey = "shm:mcp:" + key;
        string? raw;
        if (_database is not null) raw = await _database.StringGetDeleteAsync(fullKey);
        else raw = Memory.TryRemove(fullKey, out var entry) && (entry.ExpiresAt is null || entry.ExpiresAt > DateTimeOffset.UtcNow) ? entry.Value : null;
        return raw is null ? default : Deserialize<T>(raw, sensitive);
    }

    private async Task<string?> GetRawAsync(string key, CancellationToken ct)
    {
        if (_database is not null)
        {
            var value = await _database.StringGetAsync(key);
            return value.HasValue ? value.ToString() : null;
        }
        if (!Memory.TryGetValue(key, out var entry)) return null;
        if (entry.ExpiresAt is not null && entry.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            Memory.TryRemove(key, out _);
            return null;
        }
        return entry.Value;
    }

    private Task DeleteAsync(string key, CancellationToken ct)
    {
        if (_database is not null) return _database.KeyDeleteAsync("shm:mcp:" + key);
        Memory.TryRemove("shm:mcp:" + key, out _);
        return Task.CompletedTask;
    }

    private string Serialize<T>(T value, bool sensitive)
    {
        var node = JsonSerializer.SerializeToNode(value, Json);
        if (sensitive && node is JsonObject obj && obj["shiprocketToken"] is JsonValue token && token.TryGetValue<string>(out var plain))
            obj["shiprocketToken"] = protector.Protect(plain);
        return node?.ToJsonString(Json) ?? "null";
    }

    private T? Deserialize<T>(string raw, bool sensitive)
    {
        try
        {
            var node = JsonNode.Parse(raw);
            if (sensitive && node is JsonObject obj && obj["shiprocketToken"] is JsonValue token && token.TryGetValue<string>(out var encrypted))
                obj["shiprocketToken"] = protector.Unprotect(encrypted);
            return node is null ? default : node.Deserialize<T>(Json);
        }
        catch (Exception exception) when (exception is JsonException or CryptographicException or FormatException)
        {
            return default;
        }
    }
}
