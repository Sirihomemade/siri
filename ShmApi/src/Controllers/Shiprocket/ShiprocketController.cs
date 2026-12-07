using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Utilities;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Authorize(Policy = "Administrators")]
[Route("v1/external")]
public sealed class ShiprocketController(
    IShiprocketGatewayService shiprocket,
    IApiAuditService audit) : ControllerBase
{
    [NonAction]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GenerateToken(CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        long auditCallId;
        try
        {
            auditCallId = await audit.BeginAsync(
                "Shiprocket",
                HttpMethods.Post,
                "auth/login",
                cancellationToken);
        }
        catch (ApiAuditException)
        {
            return Problem(
                title: "Shiprocket audit persistence is unavailable in both databases.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            await shiprocket.GetTokenAsync(cancellationToken);
            await CompleteAuditAsync(auditCallId, StatusCodes.Status200OK, timer);
            return Ok(new { authenticated = true });
        }
        catch (ShiprocketApiException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(ShiprocketApiException), timer);
            return Problem(title: exception.Message, statusCode: exception.StatusCode);
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return Problem(
                title: "Shiprocket authentication request failed.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return Problem(
                title: "Shiprocket authentication request timed out.",
                statusCode: StatusCodes.Status504GatewayTimeout);
        }
        catch (OperationCanceledException)
        {
            await TryFailAuditAsync(auditCallId, "ClientCancelled", timer);
            throw;
        }
    }

    [NonAction]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        return await ForwardAsync(
            HttpMethod.Post,
            "auth/logout",
            string.Empty,
            null,
            clearTokenOnSuccess: true,
            cancellationToken);
    }

    /// <summary>Forward a request to a Shiprocket endpoint that is not exposed as a named operation.</summary>
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE")]
    [Route("{**route}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Proxy(
        [FromRoute] string? route,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return NotFound();
        }

        var query = Request.QueryString.Value ?? string.Empty;
        if (route.Trim('/') == "blocked-pincodes" &&
            HttpMethods.IsGet(Request.Method) &&
            !TryBuildBlockedPincodeQuery(Request.Query, out query, out var queryError))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = queryError
            });
        }

        var hasRequestBody = Request.ContentLength is > 0 ||
            Request.Headers.ContainsKey("Transfer-Encoding");
        var requestPayload = await ApiAuditPayloadCapture.CaptureRequestAsync(
            Request,
            cancellationToken);
        HttpContent? content;
        if (hasRequestBody && IsBlockedPincodeRoute(route))
        {
            var body = await ReadLimitedBodyAsync(cancellationToken);
            if (body is null)
            {
                return StatusCode(
                    StatusCodes.Status413PayloadTooLarge,
                    new ProblemDetails
                    {
                        Status = StatusCodes.Status413PayloadTooLarge,
                        Title = "Blocked-pincode requests cannot exceed 1 MiB."
                    });
            }

            content = new ByteArrayContent(body);
            SetRequestContentType(content);
        }
        else
        {
            content = CreateRequestContent(hasRequestBody);
        }

        return await ForwardAsync(
            new HttpMethod(Request.Method),
            route,
            query,
            content,
            clearTokenOnSuccess: false,
            cancellationToken,
            requestPayload);
    }

    private async Task<IActionResult> ForwardAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        bool clearTokenOnSuccess,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null)
    {
        var timer = Stopwatch.StartNew();
        long? auditCallId = null;
        try
        {
            auditCallId = await audit.BeginAsync(
                "Shiprocket",
                method.Method,
                route,
                cancellationToken,
                requestPayload ?? new ApiAuditPayload(null, null, false));
            using var upstream = await shiprocket.SendAsync(
                method,
                route,
                query,
                content,
                cancellationToken);
            var responsePayload = await ApiAuditPayloadCapture.CaptureResponseAsync(
                upstream.Content,
                cancellationToken);
            if (clearTokenOnSuccess && upstream.IsSuccessStatusCode)
            {
                await shiprocket.ClearTokenAsync(cancellationToken);
            }

            await CompleteAuditAsync(
                auditCallId.Value,
                (int)upstream.StatusCode,
                timer,
                responsePayload);
            return await UpstreamResponseWriter.WriteAsync(
                upstream,
                Response,
                cancellationToken);
        }
        catch (ShiprocketApiException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(ShiprocketApiException), timer);
            return Problem(title: exception.Message, statusCode: exception.StatusCode);
        }
        catch (ApiAuditException) when (auditCallId is null)
        {
            return Problem(
                title: "Shiprocket audit persistence is unavailable in both databases.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return Problem(
                title: "The Shiprocket API request failed.",
                statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return Problem(
                title: "The Shiprocket API request timed out.",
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

    private async Task CompleteAuditAsync(
        long apiCallId,
        int statusCode,
        Stopwatch timer,
        ApiAuditPayload? responsePayload = null)
    {
        timer.Stop();
        try
        {
            await audit.CompleteAsync(
                "Shiprocket",
                apiCallId,
                statusCode,
                timer.ElapsedMilliseconds,
                CancellationToken.None,
                responsePayload);
        }
        catch (ApiAuditException)
        {
            Response.Headers["X-Shiprocket-Audit-Warning"] =
                "The upstream response was returned, but neither audit database could record its completion.";
        }
    }

    private async Task TryFailAuditAsync(long? apiCallId, string errorCode, Stopwatch timer)
    {
        if (apiCallId is null)
        {
            return;
        }

        timer.Stop();
        try
        {
            await audit.FailAsync(
                "Shiprocket",
                apiCallId.Value,
                errorCode,
                timer.ElapsedMilliseconds,
                CancellationToken.None);
        }
        catch (ApiAuditException)
        {
            Response.Headers["X-Shiprocket-Audit-Warning"] =
                "The upstream request failed and neither audit database could record the failure.";
        }
    }

    private HttpContent? CreateRequestContent(bool hasRequestBody)
    {
        if (!hasRequestBody)
        {
            return null;
        }

        var content = new StreamContent(Request.Body);
        SetRequestContentType(content);
        return content;
    }

    private void SetRequestContentType(HttpContent content)
    {
        if (!string.IsNullOrEmpty(Request.ContentType))
        {
            content.Headers.TryAddWithoutValidation("Content-Type", Request.ContentType);
        }
    }

    private async Task<byte[]?> ReadLimitedBodyAsync(CancellationToken cancellationToken)
    {
        const int bodyLimit = 1024 * 1024;
        await using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;
        while (true)
        {
            var read = await Request.Body.ReadAsync(chunk.AsMemory(), cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            total += read;
            if (total > bodyLimit)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }

    private static bool IsBlockedPincodeRoute(string route) =>
        route.Trim('/') is "blocked-pincodes" or "blocked-pincodes/upload" or "block-pincodes/get";

    private static bool TryBuildBlockedPincodeQuery(
        IQueryCollection query,
        out string result,
        out string error)
    {
        result = string.Empty;
        error = string.Empty;
        var download = query["is_download"].ToString();
        if (download.Length > 0 && download is not ("0" or "1"))
        {
            error = "is_download must be 0 or 1.";
            return false;
        }

        if (download == "1")
        {
            result = QueryString.Create("is_download", "1").Value!;
            return true;
        }

        var search = query["search"].ToString().Trim();
        if (search.Length > 0)
        {
            result = QueryString.Create("search", search).Value!;
            return true;
        }

        var pageSize = ParsePositiveInteger(query["per_page"].ToString(), 15);
        var currentPage = ParsePositiveInteger(query["current_page"].ToString(), 1);
        if (pageSize is null || currentPage is null)
        {
            error = "per_page and current_page must be positive integers.";
            return false;
        }

        result = QueryString.Create(new Dictionary<string, string?>
        {
            ["per_page"] = Math.Min(pageSize.Value, 15)
                .ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["current_page"] = currentPage.Value
                .ToString(System.Globalization.CultureInfo.InvariantCulture)
        }).Value!;
        return true;
    }

    private static int? ParsePositiveInteger(string value, int defaultValue)
    {
        if (value.Length == 0)
        {
            return defaultValue;
        }

        return int.TryParse(
            value,
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var parsed) && parsed > 0
            ? parsed
            : null;
    }
}
