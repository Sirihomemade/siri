using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using ShmApi.Services;

namespace ShmApi.Controllers.Razorpay;

[ApiController]
[NonController]
[Route("api/razorpay/oauth")]
public sealed class ShmRazorpayOAuthController : ShmRazorpayControllerBase
{
    public ShmRazorpayOAuthController(
        IRazorpayGatewayService gateway,
        IRazorpayAuditService audit)
        : base(gateway, audit, "oauth")
    {
    }

    /// <summary>Exchanges a Razorpay OAuth authorization code for tokens.</summary>
    [HttpPost("token")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> ExchangeToken(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "token", useOAuthHost: true, cancellationToken);

    /// <summary>Revokes a Razorpay OAuth token.</summary>
    [HttpPost("revoke")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public Task<IActionResult> RevokeToken(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "revoke", useOAuthHost: true, cancellationToken);

    /// <summary>Builds a Razorpay OAuth authorization URL without exposing server credentials.</summary>
    [HttpGet("authorize-url")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetAuthorizeUrl(
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery] string? state)
    {
        if (!IsAdmin())
        {
            return Unauthorized(new { error = "An administrator session is required." });
        }

        if (string.IsNullOrWhiteSpace(clientId) ||
            clientId.Length > 256 ||
            clientId.Any(char.IsControl) ||
            string.IsNullOrWhiteSpace(state) ||
            state.Length > 512 ||
            state.Any(char.IsControl))
        {
            return BadRequest(new
            {
                error = "Provide client_id, an HTTP(S) redirect_uri, and a non-empty state value."
            });
        }

        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out var parsedRedirectUri) ||
            parsedRedirectUri is null)
        {
            return BadRequest(new
            {
                error = "Provide client_id, an HTTP(S) redirect_uri, and a non-empty state value."
            });
        }

        if (parsedRedirectUri.Scheme != Uri.UriSchemeHttps &&
            parsedRedirectUri.Scheme != Uri.UriSchemeHttp)
        {
            return BadRequest(new
            {
                error = "Provide client_id, an HTTP(S) redirect_uri, and a non-empty state value."
            });
        }

        var validatedRedirectUri = parsedRedirectUri!;
        if (!string.IsNullOrEmpty(validatedRedirectUri.UserInfo) ||
            !string.IsNullOrEmpty(validatedRedirectUri.Fragment))
        {
            return BadRequest(new { error = "redirect_uri cannot contain credentials or a fragment." });
        }

        var scopes = Request.Query["scope[]"]
            .Concat(Request.Query["scope"])
            .Concat(Request.Query["scopes"])
            .SelectMany(value => (value ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(scope => !string.IsNullOrWhiteSpace(scope))
            .ToArray();
        if (scopes.Length == 0 || scopes.Length > 20 ||
            scopes.Any(scope => scope.Length > 100 || scope.Any(char.IsControl)))
        {
            return BadRequest(new { error = "Provide between 1 and 20 valid OAuth scopes." });
        }

        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("response_type", "code"),
            new("client_id", clientId),
            new("redirect_uri", validatedRedirectUri.AbsoluteUri),
            new("state", state)
        };
        parameters.AddRange(scopes.Select(scope =>
            new KeyValuePair<string, string?>("scope[]", scope)));

        var onboardingSignature = Request.Query["onboarding_signature"].ToString();
        if (!string.IsNullOrWhiteSpace(onboardingSignature))
        {
            if (onboardingSignature.Length > 2048 || onboardingSignature.Any(char.IsControl))
            {
                return BadRequest(new { error = "onboarding_signature is invalid." });
            }

            parameters.Add(new KeyValuePair<string, string?>(
                "onboarding_signature", onboardingSignature));
        }

        var authorizeUrl = QueryHelpers.AddQueryString(
            "https://auth.razorpay.com/authorize", parameters);
        return Ok(new { authorizeUrl });
    }
}
