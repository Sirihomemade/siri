using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace ShmApi.Integrations.Shiprocket.Mcp;

public static class ShiprocketMcpEndpoints
{
    public const string CredentialItem = "ShiprocketMcpCredential";
    private const string ProtectedResourcePath = "/.well-known/oauth-protected-resource";

    public static IEndpointRouteBuilder MapShiprocketMcpOAuth(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(ProtectedResourcePath, (IOptions<ShiprocketMcpOptions> options, HttpRequest request) =>
        {
            var issuer = Issuer(options.Value, request);
            return Results.Json(new { resource = issuer, authorization_servers = new[] { issuer }, bearer_methods_supported = new[] { "header" }, scopes_supported = McpScopes.All });
        });
        endpoints.MapGet("/.well-known/oauth-authorization-server", (IOptions<ShiprocketMcpOptions> options, HttpRequest request) =>
        {
            var issuer = Issuer(options.Value, request);
            return Results.Json(new
            {
                issuer,
                authorization_endpoint = issuer + "/oauth/authorize",
                token_endpoint = issuer + "/oauth/token",
                registration_endpoint = issuer + "/oauth/register",
                revocation_endpoint = issuer + "/oauth/revoke",
                revocation_endpoint_auth_methods_supported = new[] { "none" },
                response_types_supported = new[] { "code" },
                grant_types_supported = new[] { "authorization_code", "refresh_token" },
                code_challenge_methods_supported = new[] { "S256" },
                token_endpoint_auth_methods_supported = new[] { "none" },
                scopes_supported = McpScopes.All,
                client_id_metadata_document_supported = true
            });
        });
        foreach (var path in new[] { "/oauth/register", "/register" })
            endpoints.MapPost(path, RegisterClientAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        foreach (var path in new[] { "/oauth/authorize", "/authorize" })
            endpoints.MapGet(path, AuthorizeAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        foreach (var path in new[] { "/oauth/consent", "/consent" })
            endpoints.MapPost(path, ConsentAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        foreach (var path in new[] { "/oauth/authorize", "/authorize" })
            endpoints.MapPost(path, LoginAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        foreach (var path in new[] { "/oauth/token", "/token" })
            endpoints.MapPost(path, TokenAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        foreach (var path in new[] { "/oauth/revoke", "/revoke" })
            endpoints.MapPost(path, RevokeAsync).RequireRateLimiting("ShiprocketMcpOAuth");
        return endpoints;
    }

    public static IApplicationBuilder UseShiprocketMcpBearer(this IApplicationBuilder app)
    {
        return app.Use(async (context, next) =>
        {
            if (!context.Request.Path.Equals("/mcp", StringComparison.OrdinalIgnoreCase))
            {
                await next();
                return;
            }

            var token = context.Request.Headers.Authorization.ToString();
            token = token.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? token[7..].Trim() : "";
            var store = context.RequestServices.GetRequiredService<IMcpOAuthStore>();
            var credential = string.IsNullOrEmpty(token) ? null : await store.GetAccessTokenAsync(token, context.RequestAborted);
            if (credential is null || credential.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                var options = context.RequestServices.GetRequiredService<IOptions<ShiprocketMcpOptions>>().Value;
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{Issuer(options, context.Request)}{ProtectedResourcePath}\"";
                await context.Response.WriteAsJsonAsync(new { error = "unauthorized", error_description = "A valid bearer token is required." }, context.RequestAborted);
                return;
            }
            context.Items[CredentialItem] = credential;
            context.User = new ClaimsPrincipal(new ClaimsIdentity(
                McpScopes.Parse(credential.Scope).Select(scope => new Claim("scope", scope)),
                authenticationType: "ShiprocketMcp"));
            await next();
        });
    }

    private static async Task<IResult> RegisterClientAsync(HttpRequest request, IMcpOAuthStore store, CancellationToken ct)
    {
        JsonDocument body;
        try { body = await JsonDocument.ParseAsync(request.Body, cancellationToken: ct); }
        catch (JsonException) { return OAuthError(400, "invalid_client_metadata", "Request body must be valid JSON."); }
        using (body)
        {
        var root = body.RootElement;
        var redirects = ReadStringArray(root, "redirect_uris");
        if (redirects is null || redirects.Length == 0 || redirects.Length > 10 || redirects.Any(uri => !IsAllowedRedirect(uri)))
            return OAuthError(400, "invalid_client_metadata", "redirect_uris must contain 1 to 10 valid HTTPS or localhost callback URLs.");
        var grants = ReadStringArray(root, "grant_types") ?? ["authorization_code", "refresh_token"];
        if (grants.Any(value => value is not ("authorization_code" or "refresh_token")))
            return OAuthError(400, "invalid_client_metadata", "Only authorization_code and refresh_token grants are supported.");
        var authMethod = ReadString(root, "token_endpoint_auth_method") ?? "none";
        if (authMethod != "none") return OAuthError(400, "invalid_client_metadata", "Only public clients using token_endpoint_auth_method=none are supported.");
        var name = ReadString(root, "client_name")?.Trim();
        if (name?.Length > 100) name = name[..100];
        var uri = ReadString(root, "client_uri");
        if (uri?.Length > 500) uri = uri[..500];
        var client = await store.RegisterClientAsync(redirects, grants, authMethod, name, uri, ct);
        return Results.Json(new
        {
            client_id = client.ClientId,
            redirect_uris = client.RedirectUris,
            grant_types = client.GrantTypes,
            token_endpoint_auth_method = client.TokenEndpointAuthMethod,
            client_name = client.ClientName,
            client_uri = client.ClientUri,
            client_id_issued_at = client.CreatedAt / 1000
        }, statusCode: 201);
        }
    }

    private static async Task<IResult> AuthorizeAsync(
        HttpRequest request,
        IMcpOAuthStore store,
        McpClientMetadataResolver metadata,
        CancellationToken ct)
    {
        var query = request.Query;
        var clientId = query["client_id"].ToString();
        var redirect = query["redirect_uri"].ToString();
        var responseType = query["response_type"].ToString();
        var state = query["state"].ToString();
        var challenge = query["code_challenge"].ToString();
        var challengeMethod = query["code_challenge_method"].ToString();
        if (challengeMethod.Length == 0) challengeMethod = "S256";
        if (responseType != "code") return ErrorPage("Only response_type=code is supported.");
        if (string.IsNullOrWhiteSpace(redirect)) return ErrorPage("redirect_uri is required.");
        var registered = await store.GetClientAsync(clientId, ct);
        string[] redirects;
        string clientName;
        if (registered is not null)
        {
            redirects = registered.RedirectUris;
            clientName = registered.ClientName ?? "An unnamed application";
        }
        else
        {
            var document = await metadata.ResolveAsync(clientId, ct);
            if (document is null) return ErrorPage("Unknown client. Register it first or provide a valid HTTPS metadata document URL.");
            redirects = document.Value.RedirectUris;
            clientName = document.Value.Name;
            if (redirects.Any(uri => !IsAllowedRedirect(uri))) return ErrorPage("Client metadata contains an unsupported redirect URI.");
        }
        if (!redirects.Any(uri => RedirectMatches(uri, redirect))) return ErrorPage("redirect_uri is not registered for this client.");
        if (string.IsNullOrWhiteSpace(challenge)) return ErrorPage("PKCE code_challenge is required.");
        if (challengeMethod != "S256") return RedirectError(redirect, "invalid_request", "Only S256 PKCE is supported.", state);

        var requested = query["scope"].ToString();
        var scopes = McpScopes.Parse(requested);
        var unknown = requested.Split(' ', StringSplitOptions.RemoveEmptyEntries).Except(McpScopes.All, StringComparer.Ordinal).ToArray();
        if (unknown.Length > 0) return RedirectError(redirect, "invalid_scope", "Unknown scope: " + string.Join(' ', unknown), state);

        var pending = new PendingMcpAuthorization(clientId, clientName, redirect, state, challenge, "S256", string.Join(' ', scopes),
            query["resource"].ToString() is { Length: > 0 } resource ? resource : null, false);
        var txn = await store.CreatePendingAsync(pending, ct);
        return Results.Content(ConsentHtml(txn, clientName, new Uri(redirect).Host, scopes), "text/html; charset=utf-8");
    }

    private static async Task<IResult> ConsentAsync(HttpRequest request, IMcpOAuthStore store, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        var txn = form["txn"].ToString();
        var pending = await store.GetPendingAsync(txn, ct);
        if (pending is null) return ErrorPage("This authorization request expired or was already used. Start again from your application.");
        if (form["decision"] != "allow")
        {
            await store.ConsumePendingAsync(txn, ct);
            return RedirectError(pending.RedirectUri, "access_denied", "The seller declined the request.", pending.State);
        }
        var allowed = await store.UpdatePendingAsync(txn, item => item with { Consented = true }, ct);
        return allowed is null ? ErrorPage("This authorization request expired or was already used.") :
            Results.Content(LoginHtml(txn, pending.ClientName), "text/html; charset=utf-8");
    }

    private static async Task<IResult> LoginAsync(HttpRequest request, IMcpOAuthStore store, IHttpClientFactory clients, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        var txn = form["txn"].ToString();
        var pending = await store.GetPendingAsync(txn, ct);
        if (pending is null || !pending.Consented) return ErrorPage("Consent is required before signing in.");
        string shiprocketToken;
        try
        {
            using var response = await clients.CreateClient(nameof(ShiprocketMcpClient)).PostAsJsonAsync(
                "https://apiv2.shiprocket.in/v1/external/auth/login",
                new { email = form["email"].ToString(), password = form["password"].ToString() }, ct);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException("Shiprocket login failed.");
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            shiprocketToken = ReadString(json.RootElement, "token") ?? throw new HttpRequestException("Shiprocket login did not return a token.");
        }
        catch
        {
            var updated = await store.UpdatePendingAsync(txn, item => item with { FailedLogins = item.FailedLogins + 1 }, ct);
            if (updated is null || updated.FailedLogins >= 5)
            {
                await store.ConsumePendingAsync(txn, ct);
                return ErrorPage("This authorization request expired or was already used. Start again.");
            }
            return Results.Content(LoginHtml(txn, pending.ClientName, "Invalid email or password. Please try again."), "text/html; charset=utf-8", statusCode: 401);
        }

        var consumed = await store.ConsumePendingAsync(txn, ct);
        if (consumed is null) return ErrorPage("This authorization request expired or was already used.");
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        await store.PutCodeAsync(code, new McpAuthCodeRecord(consumed.ClientId, consumed.RedirectUri, shiprocketToken,
            consumed.CodeChallenge, consumed.CodeChallengeMethod, consumed.Scope, consumed.Resource, DateTimeOffset.UtcNow.AddSeconds(60)), ct);
        var target = new UriBuilder(consumed.RedirectUri);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(target.Query).ToDictionary(pair => pair.Key, pair => (string?)pair.Value.ToString());
        query["code"] = code;
        if (consumed.State.Length > 0) query["state"] = consumed.State;
        target.Query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("", query).TrimStart('?');
        return Results.Redirect(target.Uri.ToString());
    }

    private static async Task<IResult> TokenAsync(HttpRequest request, IMcpOAuthStore store, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        var grantType = form["grant_type"].ToString();
        if (grantType == "authorization_code")
        {
            var code = form["code"].ToString();
            if (code.Length == 0) return OAuthError(400, "invalid_request", "code is required");
            var record = await store.ConsumeCodeAsync(code, ct);
            if (record is null || record.ExpiresAt <= DateTimeOffset.UtcNow) return OAuthError(400, "invalid_grant", "Invalid or expired authorization code");
            if (record.RedirectUri != form["redirect_uri"].ToString()) return OAuthError(400, "invalid_grant", "redirect_uri mismatch");
            if (form["client_id"].Count > 0 && form["client_id"] != record.ClientId) return OAuthError(400, "invalid_grant", "client_id mismatch");
            var verifier = form["code_verifier"].ToString();
            if (!VerifyPkce(verifier, record.CodeChallenge)) return OAuthError(400, "invalid_grant", "code_verifier does not match code_challenge");
            var issued = await store.IssueTokensAsync(record.ClientId, record.ShiprocketToken, record.Scope, record.Resource, null, ct);
            return TokenResponse(issued.AccessToken, issued.RefreshToken, record.Scope, record.Resource);
        }
        if (grantType == "refresh_token")
        {
            var refresh = form["refresh_token"].ToString();
            if (refresh.Length == 0) return OAuthError(400, "invalid_request", "refresh_token is required");
            var issued = await store.RotateRefreshTokenAsync(refresh, ct);
            return issued is null ? OAuthError(400, "invalid_grant", "Invalid or expired refresh token") :
                TokenResponse(issued.Value.AccessToken, issued.Value.RefreshToken, issued.Value.Credential.Scope, issued.Value.Credential.Resource);
        }
        return OAuthError(400, "unsupported_grant_type", "Supported grants: authorization_code and refresh_token.");
    }

    private static async Task<IResult> RevokeAsync(HttpRequest request, IMcpOAuthStore store, CancellationToken ct)
    {
        var form = await request.ReadFormAsync(ct);
        var token = form["token"].ToString();
        if (token.Length == 0) return OAuthError(400, "invalid_request", "token is required");
        await store.RevokeAsync(token, form["token_type_hint"].ToString(), ct);
        return Results.Json(new { });
    }

    private static IResult TokenResponse(string access, string refresh, string scope, string? resource) => Results.Json(new
    {
        access_token = access,
        token_type = "Bearer",
        expires_in = 3600,
        refresh_token = refresh,
        scope,
        aud = resource
    });

    private static bool VerifyPkce(string verifier, string challenge)
    {
        if (verifier.Length is < 43 or > 128) return false;
        var computed = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(computed), Encoding.ASCII.GetBytes(challenge));
    }

    private static bool RedirectMatches(string registered, string requested)
    {
        if (!Uri.TryCreate(registered, UriKind.Absolute, out var a) || !Uri.TryCreate(requested, UriKind.Absolute, out var b)) return false;
        var loopback = a.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || a.Host == "127.0.0.1" || a.Host == "[::1]";
        return loopback ? a.Scheme == b.Scheme && a.Host == b.Host && a.AbsolutePath == b.AbsolutePath : registered == requested;
    }

    private static bool IsAllowedRedirect(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        (uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp) && string.IsNullOrEmpty(uri.UserInfo);

    private static string[]? ReadStringArray(JsonElement root, string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array
        ? value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String) ? value.EnumerateArray().Select(item => item.GetString()!).ToArray() : null
        : null;

    private static string? ReadString(JsonElement root, string name) => root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static IResult OAuthError(int status, string error, string description) => Results.Json(new { error, error_description = description }, statusCode: status);
    private static IResult ErrorPage(string message) => Results.Content($"<!doctype html><meta charset=utf-8><title>Shiprocket sign-in</title><h1>Unable to connect</h1><p>{E(message)}</p>", "text/html; charset=utf-8", statusCode: 400);
    private static IResult RedirectError(string redirect, string error, string description, string state)
    {
        var builder = new UriBuilder(redirect);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(builder.Query).ToDictionary(pair => pair.Key, pair => (string?)pair.Value.ToString());
        query["error"] = error;
        query["error_description"] = description;
        if (state.Length > 0) query["state"] = state;
        builder.Query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString("", query).TrimStart('?');
        return Results.Redirect(builder.Uri.ToString());
    }

    private static string ConsentHtml(string txn, string client, string host, IEnumerable<string> scopes)
    {
        var scopeList = string.Join("", scopes.Select(scope => $"<li>{E(McpScopes.Descriptions[scope])}</li>"));
        return $"<!doctype html><meta charset=utf-8><title>Authorize Shiprocket</title><h1>Authorize {E(client)}</h1><p>Access will be given to the app at {E(host)}.</p><ul>{scopeList}</ul><form method=post action=/oauth/consent><input type=hidden name=txn value=\"{E(txn)}\"><button name=decision value=deny>Deny</button><button name=decision value=allow>Allow</button></form>";
    }

    private static string LoginHtml(string txn, string client, string? error = null) =>
        $"<!doctype html><meta charset=utf-8><title>Sign in to Shiprocket</title><h1>Sign in to Shiprocket</h1><p>to connect {E(client)}</p>{(error is null ? "" : $"<p>{E(error)}</p>")}<form method=post action=/oauth/authorize><input type=hidden name=txn value=\"{E(txn)}\"><label>Email <input type=email name=email required autocomplete=email></label><label>Password <input type=password name=password required autocomplete=current-password></label><button>Login</button></form>";

    private static string E(string value) => System.Net.WebUtility.HtmlEncode(value);

    private static string Issuer(ShiprocketMcpOptions options, HttpRequest request) => !string.IsNullOrWhiteSpace(options.OAuthIssuer)
        ? options.OAuthIssuer.TrimEnd('/')
        : $"{request.Scheme}://{request.Host}";
}
