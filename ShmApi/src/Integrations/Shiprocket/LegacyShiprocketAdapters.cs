using ShmApi.Data;

namespace ShmApi.Integrations.Shiprocket;

public sealed class LegacyShiprocketServiceAdapter(IShiprocketGatewayService shiprocket)
    : ShmApi.Services.IShiprocketService
{
    public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
        ExecuteAsync(() => shiprocket.GetTokenAsync(cancellationToken));

    public Task ClearTokenAsync(CancellationToken cancellationToken) =>
        shiprocket.ClearTokenAsync(cancellationToken);

    public Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        string query,
        HttpContent? content,
        CancellationToken cancellationToken) =>
        ExecuteAsync(() => shiprocket.SendAsync(method, route, query, content, cancellationToken));

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (ShiprocketApiException exception)
        {
            throw new ShmApi.Services.ShiprocketApiException(exception.StatusCode, exception.Message);
        }
    }
}

public sealed class LegacyShiprocketAuditServiceAdapter(IApiAuditService audit)
    : ShmApi.Services.IShiprocketAuditService
{
    public Task<long> BeginCallAsync(
        string categoryKey,
        string operationName,
        string method,
        string route,
        CancellationToken cancellationToken) =>
        ExecuteAsync(() => audit.BeginAsync("Shiprocket", method, route, cancellationToken));

    public Task CompleteCallAsync(
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        ExecuteAsync(() => audit.CompleteAsync(
            "Shiprocket", apiCallId, statusCode, durationMilliseconds, cancellationToken));

    public Task FailCallAsync(
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        ExecuteAsync(() => audit.FailAsync(
            "Shiprocket", apiCallId, errorCode, durationMilliseconds, cancellationToken));

    private static async Task<T> ExecuteAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (ApiAuditException exception)
        {
            throw new ShmApi.Services.ShiprocketDatabaseException(exception.Message, exception);
        }
    }

    private static async Task ExecuteAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (ApiAuditException exception)
        {
            throw new ShmApi.Services.ShiprocketDatabaseException(exception.Message, exception);
        }
    }
}
