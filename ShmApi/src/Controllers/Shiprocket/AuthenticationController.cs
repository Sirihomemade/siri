using System.Diagnostics;
using ShmApi.Data;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketAuthenticationController : ShmShiprocketController
{
    private readonly IShiprocketService _shiprocket;

    public ShmShiprocketAuthenticationController(
        IShiprocketService shiprocket,
        IApiAuditService audit)
        : base(shiprocket, audit)
    {
        _shiprocket = shiprocket;
    }

    /// <summary>Generate and cache a Shiprocket bearer token using server-side credentials</summary>
    [HttpPost("auth/login")]
    public async Task<IActionResult> GenerateToken(CancellationToken cancellationToken)
    {
        if (!IsAdmin())
        {
            return Unauthorized(new { error = "An administrator session is required." });
        }

        var timer = Stopwatch.StartNew();
        long auditCallId;
        try
        {
            var requestPayload = await ApiAuditPayloadCapture.CaptureRequestAsync(
                Request,
                cancellationToken);
            auditCallId = await BeginAuditAsync(
                "authentication",
                nameof(GenerateToken),
                HttpMethods.Post,
                "auth/login",
                cancellationToken,
                requestPayload);
        }
        catch (ApiAuditException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Shiprocket audit persistence is unavailable in both databases." });
        }

        try
        {
            await _shiprocket.GetTokenAsync(cancellationToken);
            await CompleteAuditAsync(auditCallId, StatusCodes.Status200OK, timer);
            return Ok(new { authenticated = true });
        }
        catch (ShiprocketApiException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(ShiprocketApiException), timer);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "Shiprocket authentication request failed." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "Shiprocket authentication request timed out." });
        }
        catch (OperationCanceledException)
        {
            await TryFailAuditAsync(auditCallId, "ClientCancelled", timer);
            throw;
        }
    }

    /// <summary>Log out the cached Shiprocket bearer token</summary>
    [HttpPost("auth/logout")]
    public async Task<IActionResult> TokenLogout(CancellationToken cancellationToken)
    {
        if (!IsAdmin())
        {
            return Unauthorized(new { error = "An administrator session is required." });
        }

        var timer = Stopwatch.StartNew();
        long auditCallId;
        try
        {
            var requestPayload = await ApiAuditPayloadCapture.CaptureRequestAsync(
                Request,
                cancellationToken);
            auditCallId = await BeginAuditAsync(
                "authentication",
                nameof(TokenLogout),
                HttpMethods.Post,
                "auth/logout",
                cancellationToken,
                requestPayload);
        }
        catch (ApiAuditException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Shiprocket audit persistence is unavailable in both databases." });
        }

        try
        {
            using var response = await _shiprocket.SendAsync(
                HttpMethod.Post, "auth/logout", string.Empty, null, cancellationToken);
            var responsePayload = await ApiAuditPayloadCapture.CaptureResponseAsync(
                response.Content,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                await CompleteAuditAsync(
                    auditCallId,
                    (int)response.StatusCode,
                    timer,
                    responsePayload);
                return StatusCode((int)response.StatusCode,
                    new { error = "Shiprocket token logout failed." });
            }

            await _shiprocket.ClearTokenAsync(cancellationToken);
            await CompleteAuditAsync(
                auditCallId,
                (int)response.StatusCode,
                timer,
                responsePayload);
            return NoContent();
        }
        catch (ShiprocketApiException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(ShiprocketApiException), timer);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "Shiprocket logout request failed." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "Shiprocket logout request timed out." });
        }
        catch (OperationCanceledException)
        {
            await TryFailAuditAsync(auditCallId, "ClientCancelled", timer);
            throw;
        }
    }
}
