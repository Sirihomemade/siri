using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Services;
using ShmApi.Data;

namespace ShmApi.Controllers.Shiprocket;

[Authorize(Policy = "Administrators")]
public abstract class ShmShiprocketController : ControllerBase
{
    private const int BlockedPincodesBodyLimit = 1024 * 1024;
    private static readonly HashSet<string> SupportedMethods =
        new(StringComparer.OrdinalIgnoreCase) { "GET", "POST", "PUT", "PATCH", "DELETE" };
    private readonly IShiprocketService _shiprocket;
    private readonly IApiAuditService _audit;

    protected ShmShiprocketController(IShiprocketService shiprocket, IApiAuditService audit)
    {
        _shiprocket = shiprocket;
        _audit = audit;
    }

    protected async Task<IActionResult> ForwardAsync(
        HttpMethod method,
        string route,
        CancellationToken cancellationToken)
    {
        if (!IsAdmin())
        {
            return Unauthorized(new { error = "An administrator session is required." });
        }

        if (!SupportedMethods.Contains(method.Method))
        {
            return StatusCode(StatusCodes.Status405MethodNotAllowed);
        }

        var normalizedRoute = route.Trim('/');
        if (normalizedRoute.StartsWith("auth/", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Shiprocket authentication routes are managed by this API." });
        }

        var query = Request.QueryString.Value ?? string.Empty;
        if (normalizedRoute == "blocked-pincodes" && method == HttpMethod.Get)
        {
            if (!TryBuildBlockedPincodeQuery(Request.Query, out query, out var queryError))
            {
                return BadRequest(new { error = queryError });
            }
        }

        HttpContent? content = null;
        long? auditCallId = null;
        var auditTimer = Stopwatch.StartNew();
        try
        {
            var requestPayload = await ApiAuditPayloadCapture.CaptureRequestAsync(
                Request,
                cancellationToken);
            if (Request.ContentLength > 0 || Request.Headers.ContainsKey("Transfer-Encoding"))
            {
                if (IsBlockedPincodeRoute(normalizedRoute))
                {
                    var body = await ReadLimitedBodyAsync(BlockedPincodesBodyLimit, cancellationToken);
                    if (body is null)
                    {
                        return StatusCode(StatusCodes.Status413PayloadTooLarge,
                            new { error = "Blocked-pincode requests cannot exceed 1 MiB." });
                    }

                    content = new ByteArrayContent(body);
                }
                else
                {
                    content = new StreamContent(Request.Body);
                }

                if (!string.IsNullOrEmpty(Request.ContentType))
                {
                    content.Headers.TryAddWithoutValidation("Content-Type", Request.ContentType);
                }
            }

            auditCallId = await BeginAuditAsync(
                "shiprocket",
                "forward",
                method.Method,
                normalizedRoute,
                cancellationToken,
                requestPayload);

            using var response = await _shiprocket.SendAsync(
                method,
                normalizedRoute,
                query,
                content,
                cancellationToken);

            Response.StatusCode = (int)response.StatusCode;
            var responsePayload = await ApiAuditPayloadCapture.CaptureResponseAsync(
                response.Content,
                cancellationToken);
            await CompleteAuditAsync(
                auditCallId.Value,
                (int)response.StatusCode,
                auditTimer,
                responsePayload);
            foreach (var headerName in new[] { "Location", "Retry-After", "ETag" })
            {
                if (response.Headers.TryGetValues(headerName, out var values))
                {
                    Response.Headers[headerName] = values.ToArray();
                }
            }

            foreach (var headerName in new[]
                     {
                         "Content-Type", "Content-Disposition", "Content-Length", "Content-Encoding",
                         "Content-Range", "Last-Modified"
                     })
            {
                if (response.Content.Headers.TryGetValues(headerName, out var values))
                {
                    Response.Headers[headerName] = values.ToArray();
                }
            }

            await response.Content.CopyToAsync(Response.Body, cancellationToken);
            return new EmptyResult();
        }
        catch (ApiAuditException)
        {
            if (auditCallId is null)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "Shiprocket audit persistence is unavailable in both databases." });
            }

            await FailAuditAsync(auditCallId.Value, "DatabaseError", auditTimer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Shiprocket response could not be recorded in the audit databases." });
        }
        catch (ShiprocketApiException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(ShiprocketApiException), auditTimer);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), auditTimer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Shiprocket API request failed." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", auditTimer);
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The Shiprocket API request timed out." });
        }
        catch (OperationCanceledException)
        {
            await TryFailAuditAsync(auditCallId, "ClientCancelled", auditTimer);
            throw;
        }
        finally
        {
            content?.Dispose();
        }
    }

    protected Task<long> BeginAuditAsync(
        string categoryKey,
        string operationName,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null) =>
        _audit.BeginAsync(
            "Shiprocket",
            method,
            route,
            cancellationToken,
            requestPayload);

    protected async Task CompleteAuditAsync(
        long apiCallId,
        int statusCode,
        Stopwatch timer,
        ApiAuditPayload? responsePayload = null)
    {
        timer.Stop();
        try
        {
            await _audit.CompleteAsync(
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
                "The upstream response was returned, but SQL Server could not record its completion.";
        }
    }

    protected async Task FailAuditAsync(long apiCallId, string errorCode, Stopwatch timer)
    {
        timer.Stop();
        await _audit.FailAsync(
            "Shiprocket",
            apiCallId,
            errorCode,
            timer.ElapsedMilliseconds,
            CancellationToken.None);
    }

    protected bool IsAdmin()
    {
        return User.Identity?.IsAuthenticated == true && User.IsInRole("Admin");
    }

    private static bool IsBlockedPincodeRoute(string route) =>
        route is "blocked-pincodes" or "blocked-pincodes/upload" or "block-pincodes/get";

    protected async Task TryFailAuditAsync(long? apiCallId, string errorCode, Stopwatch timer)
    {
        if (apiCallId is null)
        {
            return;
        }

        try
        {
            await FailAuditAsync(apiCallId.Value, errorCode, timer);
        }
        catch (ApiAuditException)
        {
            Response.Headers["X-Shiprocket-Audit-Warning"] =
                "The upstream request failed and SQL Server could not record the failure.";
        }
    }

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
            ["per_page"] = Math.Min(pageSize.Value, 15).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["current_page"] = currentPage.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
        }).Value!;
        return true;
    }

    private static int? ParsePositiveInteger(string value, int defaultValue)
    {
        if (value.Length == 0)
        {
            return defaultValue;
        }

        return int.TryParse(value, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : null;
    }

    private async Task<byte[]?> ReadLimitedBodyAsync(int limit, CancellationToken cancellationToken)
    {
        await using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;
        while (true)
        {
            var read = await Request.Body.ReadAsync(chunk.AsMemory(), cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
            if (total > limit)
            {
                return null;
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }
}
