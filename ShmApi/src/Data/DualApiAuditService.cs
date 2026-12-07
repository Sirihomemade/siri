namespace ShmApi.Data;

public sealed class DualApiAuditService : IApiAuditService
{
    private const string WarningHeader = "X-Integration-Audit-Warning";
    private readonly IReadOnlyList<IApiAuditStore> stores;
    private readonly Dictionary<long, IReadOnlyList<AuditStoreCall>> activeCalls = [];
    private readonly ILogger<DualApiAuditService> logger;
    private readonly IHttpContextAccessor httpContextAccessor;
    private long nextCallHandle;

    public DualApiAuditService(
        IEnumerable<IApiAuditStore> stores,
        ILogger<DualApiAuditService> logger,
        IHttpContextAccessor httpContextAccessor)
    {
        this.stores = stores.ToArray();
        this.logger = logger;
        this.httpContextAccessor = httpContextAccessor;
    }

    public async Task<long> BeginAsync(
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null)
    {
        SqlApiAuditService.Validate(provider, method, route);
        if (stores.Count == 0)
        {
            throw new ApiAuditException("No API audit stores are configured.");
        }

        var results = await Task.WhenAll(stores.Select(store =>
            TryBeginAsync(store, provider, method, route, cancellationToken, requestPayload)));
        var successfulWrites = results
            .Where(result => result.ApiCallId.HasValue)
            .Select(result => new AuditStoreCall(result.Store, result.ApiCallId!.Value))
            .ToArray();

        if (successfulWrites.Length == 0)
        {
            throw new ApiAuditException(
                "Could not record the API audit in either Oracle or Azure SQL.",
                new AggregateException(results.Select(result => result.Error!)));
        }

        var callHandle = Interlocked.Increment(ref nextCallHandle);
        activeCalls.Add(callHandle, successfulWrites);
        if (successfulWrites.Length != stores.Count)
        {
            SetPartialWriteWarning();
        }

        return callHandle;
    }

    public Task CompleteAsync(
        string provider,
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload = null) =>
        UpdateAsync(
            provider,
            apiCallId,
            statusCode,
            null,
            durationMilliseconds,
            cancellationToken,
            responsePayload);

    public Task FailAsync(
        string provider,
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            provider,
            apiCallId,
            null,
            errorCode,
            durationMilliseconds,
            cancellationToken,
            null);

    private async Task<BeginResult> TryBeginAsync(
        IApiAuditStore store,
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload)
    {
        try
        {
            var apiCallId = await store.BeginAsync(
                provider,
                method,
                route,
                cancellationToken,
                requestPayload);
            return new BeginResult(store, apiCallId, null);
        }
        catch (ApiAuditException exception)
        {
            logger.LogWarning(exception, "Could not begin the API audit in {AuditStore}.", store.Name);
            return new BeginResult(store, null, exception);
        }
    }

    private async Task UpdateAsync(
        string provider,
        long callHandle,
        int? statusCode,
        string? errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload)
    {
        if (!activeCalls.TryGetValue(callHandle, out var calls))
        {
            throw new ApiAuditException("The API audit call handle was not found.");
        }

        var results = await Task.WhenAll(calls.Select(async call =>
        {
            try
            {
                if (errorCode is null)
                {
                    await call.Store.CompleteAsync(
                        provider,
                        call.ApiCallId,
                        statusCode!.Value,
                        durationMilliseconds,
                        cancellationToken,
                        responsePayload);
                }
                else
                {
                    await call.Store.FailAsync(
                        provider,
                        call.ApiCallId,
                        errorCode,
                        durationMilliseconds,
                        cancellationToken);
                }

                return new UpdateResult(call.Store, null);
            }
            catch (ApiAuditException exception)
            {
                logger.LogWarning(
                    exception,
                    "Could not update the API audit in {AuditStore}.",
                    call.Store.Name);
                return new UpdateResult(call.Store, exception);
            }
        }));

        activeCalls.Remove(callHandle);
        var successfulWrites = results.Count(result => result.Error is null);
        if (successfulWrites == 0)
        {
            throw new ApiAuditException(
                "Could not update the API audit in any available database.",
                new AggregateException(results.Select(result => result.Error!)));
        }

        if (successfulWrites != calls.Count)
        {
            SetPartialWriteWarning();
        }
    }

    private void SetPartialWriteWarning()
    {
        const string message =
            "The API audit was written to only one database; the other audit database is unavailable.";
        logger.LogWarning("{AuditWarning}", message);
        var response = httpContextAccessor.HttpContext?.Response;
        if (response is not null)
        {
            response.Headers[WarningHeader] = message;
        }
    }

    private sealed record AuditStoreCall(IApiAuditStore Store, long ApiCallId);

    private sealed record BeginResult(
        IApiAuditStore Store,
        long? ApiCallId,
        ApiAuditException? Error);

    private sealed record UpdateResult(IApiAuditStore Store, ApiAuditException? Error);
}
