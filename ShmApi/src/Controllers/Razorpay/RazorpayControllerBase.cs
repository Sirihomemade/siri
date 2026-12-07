using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Controllers.Auth;
using ShmApi.Services;

namespace ShmApi.Controllers.Razorpay;

public abstract class ShmRazorpayControllerBase : ControllerBase
{
    private static readonly HashSet<string> SupportedMethods =
        new(StringComparer.OrdinalIgnoreCase) { "GET", "POST", "PUT", "PATCH", "DELETE" };
    private readonly IRazorpayGatewayService _gateway;
    private readonly IRazorpayAuditService _audit;
    private readonly string _categoryKey;

    protected ShmRazorpayControllerBase(
        IRazorpayGatewayService gateway,
        IRazorpayAuditService audit,
        string categoryKey)
    {
        _gateway = gateway;
        _audit = audit;
        _categoryKey = categoryKey;
    }

    protected async Task<IActionResult> ForwardAsync(
        HttpMethod method,
        string route,
        bool useOAuthHost,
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

        if (string.IsNullOrWhiteSpace(route) || route.Trim('/').Length > 512)
        {
            return BadRequest(new { error = "Provide a valid Razorpay API route no longer than 512 characters." });
        }

        HttpContent? content = null;
        long? auditCallId = null;
        var timer = Stopwatch.StartNew();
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

            auditCallId = await _audit.BeginCallAsync(
                _categoryKey,
                method.Method,
                route.Trim('/'),
                cancellationToken);

            var deviceMode = Request.Headers["X-Razorpay-Device-Mode"].ToString();
            using var response = await _gateway.SendAsync(
                method,
                route,
                Request.QueryString.Value ?? string.Empty,
                content,
                useOAuthHost,
                deviceMode,
                cancellationToken);

            Response.StatusCode = (int)response.StatusCode;
            await CompleteAuditAsync(auditCallId.Value, (int)response.StatusCode, timer);
            CopyHeaders(response);
            await response.Content.CopyToAsync(Response.Body, cancellationToken);
            return new EmptyResult();
        }
        catch (RazorpayDatabaseException)
        {
            if (auditCallId is null)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { error = "Razorpay SQL Server persistence is unavailable." });
            }

            await TryFailAuditAsync(auditCallId.Value, "DatabaseError", timer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Razorpay response could not be recorded in SQL Server." });
        }
        catch (RazorpayGatewayException exception)
        {
            await TryFailAuditAsync(auditCallId, nameof(RazorpayGatewayException), timer);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (HttpRequestException)
        {
            await TryFailAuditAsync(auditCallId, nameof(HttpRequestException), timer);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "The Razorpay API request failed." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await TryFailAuditAsync(auditCallId, "Timeout", timer);
            return StatusCode(StatusCodes.Status504GatewayTimeout,
                new { error = "The Razorpay API request timed out." });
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

    protected bool IsAdmin()
    {
        var authorization = Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = authorization["Bearer ".Length..].Trim();
        var session = SessionStore.GetSession(token);
        return session is { Role: "admin" } && session.ExpiresAt > DateTime.UtcNow;
    }

    private void CopyHeaders(HttpResponseMessage response)
    {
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
    }

    private async Task CompleteAuditAsync(long apiCallId, int statusCode, Stopwatch timer)
    {
        timer.Stop();
        try
        {
            await _audit.CompleteCallAsync(
                apiCallId, statusCode, timer.ElapsedMilliseconds, CancellationToken.None);
        }
        catch (RazorpayDatabaseException)
        {
            Response.Headers["X-Razorpay-Audit-Warning"] =
                "The upstream response was returned, but SQL Server could not record its completion.";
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
            await _audit.FailCallAsync(
                apiCallId.Value, errorCode, timer.ElapsedMilliseconds, CancellationToken.None);
        }
        catch (RazorpayDatabaseException)
        {
            Response.Headers["X-Razorpay-Audit-Warning"] =
                "The upstream request failed and SQL Server could not record the failure.";
        }
    }
}
