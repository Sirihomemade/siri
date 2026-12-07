using Microsoft.AspNetCore.Mvc;

namespace ShmApi.Utilities;

public static class UpstreamResponseWriter
{
    public static async Task<IActionResult> WriteAsync(
        HttpResponseMessage upstream,
        HttpResponse response,
        CancellationToken cancellationToken)
    {
        response.StatusCode = (int)upstream.StatusCode;
        CopyHeaders(upstream.Headers, response.Headers, "Location", "Retry-After", "ETag");
        CopyHeaders(
            upstream.Content.Headers,
            response.Headers,
            "Content-Type",
            "Content-Disposition",
            "Content-Length",
            "Content-Encoding",
            "Content-Range",
            "Last-Modified");
        await upstream.Content.CopyToAsync(response.Body, cancellationToken);
        return new EmptyResult();
    }

    private static void CopyHeaders(
        System.Net.Http.Headers.HttpHeaders source,
        IHeaderDictionary destination,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (source.TryGetValues(name, out var values))
            {
                destination[name] = values.ToArray();
            }
        }
    }
}
