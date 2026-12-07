namespace ShmApi.Data;

public interface IApiAuditStore
{
    string Name { get; }

    Task<long> BeginAsync(
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null);

    Task CompleteAsync(
        string provider,
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload = null);

    Task FailAsync(
        string provider,
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken);
}

public interface IApiAuditService
{
    Task<long> BeginAsync(
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null);

    Task CompleteAsync(
        string provider,
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload = null);

    Task FailAsync(
        string provider,
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken);
}

public sealed class ApiAuditException(string message, Exception? innerException = null)
    : Exception(message, innerException);
