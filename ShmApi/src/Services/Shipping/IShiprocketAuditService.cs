namespace ShmApi.Services;

public interface IShiprocketAuditService
{
    Task<long> BeginCallAsync(
        string categoryKey,
        string operationName,
        string method,
        string route,
        CancellationToken cancellationToken);

    Task CompleteCallAsync(
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken);

    Task FailCallAsync(
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken);
}

public sealed class ShiprocketDatabaseException : Exception
{
    public ShiprocketDatabaseException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
