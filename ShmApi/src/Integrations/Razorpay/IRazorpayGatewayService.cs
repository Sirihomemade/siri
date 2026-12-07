namespace ShmApi.Integrations.Razorpay;

public interface IRazorpayGatewayService
{
    Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        string? deviceMode,
        CancellationToken cancellationToken);
}
