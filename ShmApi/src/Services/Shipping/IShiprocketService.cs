namespace ShmApi.Services;

public interface IShiprocketService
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
