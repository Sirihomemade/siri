namespace ShmApi.Integrations.Shiprocket;

public interface IShiprocketGatewayService
{
    Task<string> GetTokenAsync(CancellationToken cancellationToken);
    Task ClearTokenAsync(CancellationToken cancellationToken);
    Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        CancellationToken cancellationToken);
}
