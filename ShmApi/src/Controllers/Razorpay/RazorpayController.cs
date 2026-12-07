using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using ShmApi.Data;
using ShmApi.Integrations.Razorpay;
using ShmApi.Models;
using ShmApi.Utilities;

namespace ShmApi.Controllers.Razorpay;

[ApiController]
[Authorize(Policy = "Administrators")]
[Route("api/razorpay")]
public sealed class RazorpayController(
    IRazorpayGatewayService gateway,
    IApiAuditService audit,
    IOptions<RazorpayOptions> options) : ControllerBase
{
    /// <summary>Build the Razorpay OAuth authorization URL.</summary>
    [HttpGet("oauth/authorize-url")]
    [ProducesResponseType<RazorpayAuthorizeUrlResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public ActionResult<RazorpayAuthorizeUrlResponse> GetAuthorizeUrl(
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery] string? state)
    {
        var configuredClientId = options.Value.OAuthClientId;
        if (string.IsNullOrWhiteSpace(configuredClientId))
        {
            return Problem(
                title: "Razorpay OAuth is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        if ((!string.IsNullOrWhiteSpace(clientId) &&
             !string.Equals(clientId, configuredClientId, StringComparison.Ordinal)) ||
            string.IsNullOrWhiteSpace(state) ||
            state.Length > 512 ||
            state.Any(char.IsControl))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provide a valid redirect_uri and state for the configured Razorpay client."
            });
        }

        if (string.IsNullOrWhiteSpace(redirectUri) || redirectUri.Length > 2048)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provide a valid HTTP(S) redirect_uri."
            });
        }

        if (!Uri.TryCreate(redirectUri, UriKind.Absolute, out Uri? parsedRedirectUri))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provide a valid HTTP(S) redirect_uri."
            });
        }

        if (parsedRedirectUri is null)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provide a valid HTTP(S) redirect_uri."
            });
        }

        var validatedRedirectUri = parsedRedirectUri!;
        if ((validatedRedirectUri.Scheme != Uri.UriSchemeHttps &&
             validatedRedirectUri.Scheme != Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(validatedRedirectUri.UserInfo) ||
            !string.IsNullOrEmpty(validatedRedirectUri.Fragment))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "The redirect_uri must be HTTP(S) and cannot contain credentials or a fragment."
            });
        }

        var scopes = Request.Query["scope[]"]
            .Concat(Request.Query["scope"])
            .Concat(Request.Query["scopes"])
            .SelectMany(value =>
                value?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>())
            .ToArray();
        if (scopes.Length is 0 or > 20 ||
            scopes.Any(scope => scope.Length > 100 || scope.Any(char.IsControl)))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Provide between 1 and 20 valid OAuth scopes."
            });
        }

        var parameters = new List<KeyValuePair<string, string?>>
        {
            new("response_type", "code"),
            new("client_id", configuredClientId),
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
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The onboarding signature is invalid."
                });
            }

            parameters.Add(new KeyValuePair<string, string?>(
                "onboarding_signature",
                onboardingSignature));
        }

        var authorizeUrl = QueryHelpers.AddQueryString(
            "https://auth.razorpay.com/authorize",
            parameters);
        return Ok(new RazorpayAuthorizeUrlResponse(authorizeUrl));
    }

    /// <summary>Forward a request to the Razorpay API.</summary>
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE")]
    [Route("{**route}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Proxy(
        [FromRoute] string route,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        long auditCallId;
        try
        {
            auditCallId = await audit.BeginAsync(
                "Razorpay",
                Request.Method,
                route,
                cancellationToken);
        }
        catch (ApiAuditException)
        {
            return Problem(
                title: "Razorpay audit persistence is unavailable in both databases.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        HttpContent? content = null;
        try
        {
            if (Request.ContentLength > 0 || Request.Headers.ContainsKey("Transfer-Encoding"))
            {
                content = new StreamContent(Request.Body);
                if (!string.IsNullOrEmpty(Request.ContentType))
                {
                    content.Headers.TryAddWithoutValidation("Content-Type", Request.ContentType);
                }
            }

            using var upstream = await gateway.SendAsync(
                new HttpMethod(Request.Method),
                route,
                Request.QueryString.Value ?? string.Empty,
                content,
                Request.Headers["X-Razorpay-Device-Mode"].ToString(),
                cancellationToken);
            await CompleteAuditAsync(auditCallId, (int)upstream.StatusCode, timer);
            return await UpstreamResponseWriter.WriteAsync(
                upstream,
                Response,
                cancellationToken);
        }
        catch (RazorpayGatewayException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(RazorpayGatewayException), timer);
            return Problem(
                title: exception.Message,
                statusCode: exception.StatusCode);
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return Problem(
                title: "The Razorpay API request failed.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return Problem(
                title: "The Razorpay API request timed out.",
                statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (OperationCanceledException)
        {
            await TryFailAuditAsync(auditCallId, "ClientCancelled", timer);
            throw;
        }
        finally
        {
            content?.Dispose();
        }
    }

    private async Task CompleteAuditAsync(long apiCallId, int statusCode, Stopwatch timer)
    {
        timer.Stop();
        try
        {
            await audit.CompleteAsync(
                "Razorpay",
                apiCallId,
                statusCode,
                timer.ElapsedMilliseconds,
                CancellationToken.None);
        }
        catch (ApiAuditException)
        {
            Response.Headers["X-Razorpay-Audit-Warning"] =
                "The upstream response was returned, but neither audit database could record its completion.";
        }
    }

    private async Task TryFailAuditAsync(long apiCallId, string errorCode, Stopwatch timer)
    {
        timer.Stop();
        try
        {
            await audit.FailAsync(
                "Razorpay",
                apiCallId,
                errorCode,
                timer.ElapsedMilliseconds,
                CancellationToken.None);
        }
        catch (ApiAuditException)
        {
            Response.Headers["X-Razorpay-Audit-Warning"] =
                "The upstream request failed and neither audit database could record the failure.";
        }
    }
}
