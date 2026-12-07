namespace ShmApi.Integrations.Shiprocket.Mcp;

public interface IMcpOAuthStore
{
    Task<McpClientRecord> RegisterClientAsync(string[] redirects, string[] grants, string authMethod, string? name, string? uri, CancellationToken ct);
    Task<McpClientRecord?> GetClientAsync(string clientId, CancellationToken ct);
    Task<string> CreatePendingAsync(PendingMcpAuthorization pending, CancellationToken ct);
    Task<PendingMcpAuthorization?> GetPendingAsync(string transaction, CancellationToken ct);
    Task<PendingMcpAuthorization?> UpdatePendingAsync(string transaction, Func<PendingMcpAuthorization, PendingMcpAuthorization> update, CancellationToken ct);
    Task<PendingMcpAuthorization?> ConsumePendingAsync(string transaction, CancellationToken ct);
    Task PutCodeAsync(string code, McpAuthCodeRecord data, CancellationToken ct);
    Task<McpAuthCodeRecord?> ConsumeCodeAsync(string code, CancellationToken ct);
    Task<(string AccessToken, string RefreshToken)> IssueTokensAsync(string clientId, string sellerToken, string scope, string? resource, string? grantId, CancellationToken ct);
    Task<McpBearerCredential?> GetAccessTokenAsync(string token, CancellationToken ct);
    Task<(string AccessToken, string RefreshToken, McpBearerCredential Credential)?> RotateRefreshTokenAsync(string token, CancellationToken ct);
    Task RevokeAsync(string token, string? hint, CancellationToken ct);
}
