namespace ShmApi.Services;

public interface IRazorpayGatewayService
{
    Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        bool useOAuthHost,
        string? deviceMode,
        CancellationToken cancellationToken);
}

public sealed class RazorpayGatewayException : Exception
{
    public RazorpayGatewayException(int statusCode, string message) : base(message)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }
}
