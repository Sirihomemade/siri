using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using ShmApi.Integrations.Shiprocket.Mcp;
using Xunit;

namespace ShmApi.Tests;

public sealed class ShiprocketMcpTests
{
    private static McpSecretProtector CreateProtector() => new(
        Options.Create(new ShiprocketMcpOptions { TokenEncryptionKey = Convert.ToBase64String(Enumerable.Repeat((byte)7, 32).ToArray()) }),
        new TestHostEnvironment());

    [Fact]
    public void SecretProtector_round_trips_and_authenticates_seller_token()
    {
        var protector = CreateProtector();
        const string token = "shiprocket.jwt.secret";

        var encrypted = protector.Protect(token);

        Assert.StartsWith("v1.", encrypted);
        Assert.DoesNotContain(token, encrypted);
        Assert.Equal(token, protector.Unprotect(encrypted));
        var parts = encrypted.Split('.');
        var cipher = parts[2];
        parts[2] = (cipher[0] == 'A' ? 'B' : 'A') + cipher[1..];
        Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(
            () => protector.Unprotect(string.Join('.', parts)));
    }

    [Fact]
    public async Task OAuth_codes_are_one_time_and_tokens_rotate_and_revoke_as_a_pair()
    {
        var store = new McpOAuthStore(CreateProtector());
        var pending = new PendingMcpAuthorization("client", "Test", "https://client.example/callback", "state",
            "challenge", "S256", McpScopes.Read, null, false);
        var txn = await store.CreatePendingAsync(pending, CancellationToken.None);

        Assert.Equal(pending, await store.ConsumePendingAsync(txn, CancellationToken.None));
        Assert.Null(await store.ConsumePendingAsync(txn, CancellationToken.None));

        var code = "code_" + Guid.NewGuid().ToString("N");
        await store.PutCodeAsync(code, new McpAuthCodeRecord("client", pending.RedirectUri, "seller.jwt", "challenge", "S256",
            McpScopes.Read, null, DateTimeOffset.UtcNow.AddMinutes(1)), CancellationToken.None);
        Assert.Equal("seller.jwt", (await store.ConsumeCodeAsync(code, CancellationToken.None))?.ShiprocketToken);
        Assert.Null(await store.ConsumeCodeAsync(code, CancellationToken.None));

        var issued = await store.IssueTokensAsync("client", "seller.jwt", McpScopes.Read, null, null, CancellationToken.None);
        var access = await store.GetAccessTokenAsync(issued.AccessToken, CancellationToken.None);
        Assert.Equal("seller.jwt", access?.ShiprocketToken);
        Assert.Equal(McpScopes.Read, access?.Scope);

        var rotated = await store.RotateRefreshTokenAsync(issued.RefreshToken, CancellationToken.None);
        Assert.NotNull(rotated);
        Assert.Null(await store.GetAccessTokenAsync(issued.AccessToken, CancellationToken.None));
        Assert.NotNull(await store.GetAccessTokenAsync(rotated!.Value.AccessToken, CancellationToken.None));
        Assert.Null(await store.RotateRefreshTokenAsync(issued.RefreshToken, CancellationToken.None));

        await store.RevokeAsync(rotated.Value.RefreshToken, "refresh_token", CancellationToken.None);
        Assert.Null(await store.GetAccessTokenAsync(rotated.Value.AccessToken, CancellationToken.None));
    }

    [Fact]
    public void Scope_parser_defaults_to_read_and_never_grants_unknown_scopes()
    {
        Assert.Equal([McpScopes.Read], McpScopes.Parse(null));
        Assert.True(McpScopes.Has(McpScopes.Read, McpScopes.Read));
        Assert.False(McpScopes.Has("mcp seller:other", McpScopes.Write));
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "ShmApi.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
