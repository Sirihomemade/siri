namespace ShmApi.Services;

public interface IRazorpayAuditService
{
    Task<long> BeginCallAsync(
        string categoryKey,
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

public sealed class RazorpayDatabaseException : Exception
{
    public RazorpayDatabaseException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
