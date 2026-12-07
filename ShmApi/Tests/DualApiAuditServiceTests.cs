using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Data;
using Xunit;

namespace ShmApi.Tests;

public sealed class DualApiAuditServiceTests
{
    [Fact]
    public async Task BeginAndCompleteProceedWhenOnlyOneAuditStoreIsAvailable()
    {
        var context = new DefaultHttpContext();
        var httpContextAccessor = new HttpContextAccessor { HttpContext = context };
        var oracle = new FakeAuditStore("Oracle");
        var azureSql = new FakeAuditStore("Azure SQL", failBegin: true);
        var service = CreateService(httpContextAccessor, oracle, azureSql);

        var callHandle = await service.BeginAsync(
            "Shiprocket",
            HttpMethods.Get,
            "orders",
            CancellationToken.None);
        await service.CompleteAsync(
            "Shiprocket",
            callHandle,
            StatusCodes.Status200OK,
            25,
            CancellationToken.None);

        Assert.Equal(1, oracle.BeginCount);
        Assert.Equal(1, oracle.CompleteCount);
        Assert.Equal(1, azureSql.BeginCount);
        Assert.Equal(
            "The API audit was written to only one database; the other audit database is unavailable.",
            context.Response.Headers["X-Integration-Audit-Warning"]);
    }

    [Fact]
    public async Task BeginAndCompletePassPayloadsToEachAuditStore()
    {
        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext()
        };
        var oracle = new FakeAuditStore("Oracle");
        var azureSql = new FakeAuditStore("Azure SQL");
        var service = CreateService(httpContextAccessor, oracle, azureSql);
        var requestPayload = new ApiAuditPayload(
            "application/json",
            "{\"order_id\":\"example\"}",
            false);
        var responsePayload = new ApiAuditPayload(
            "application/json",
            "{\"shipment_id\":123}",
            false);

        var callHandle = await service.BeginAsync(
            "Shiprocket",
            HttpMethods.Post,
            "orders/create",
            CancellationToken.None,
            requestPayload);
        await service.CompleteAsync(
            "Shiprocket",
            callHandle,
            StatusCodes.Status200OK,
            25,
            CancellationToken.None,
            responsePayload);

        Assert.Equal(requestPayload, oracle.RequestPayload);
        Assert.Equal(requestPayload, azureSql.RequestPayload);
        Assert.Equal(responsePayload, oracle.ResponsePayload);
        Assert.Equal(responsePayload, azureSql.ResponsePayload);
    }

    [Fact]
    public async Task CompleteProceedsWhenOneOfTwoAuditStoresFails()
    {
        var context = new DefaultHttpContext();
        var httpContextAccessor = new HttpContextAccessor { HttpContext = context };
        var oracle = new FakeAuditStore("Oracle");
        var azureSql = new FakeAuditStore("Azure SQL", failUpdate: true);
        var service = CreateService(httpContextAccessor, oracle, azureSql);

        var callHandle = await service.BeginAsync(
            "Razorpay",
            HttpMethods.Get,
            "v1/orders",
            CancellationToken.None);
        await service.CompleteAsync(
            "Razorpay",
            callHandle,
            StatusCodes.Status200OK,
            25,
            CancellationToken.None);

        Assert.Equal(1, oracle.CompleteCount);
        Assert.Equal(1, azureSql.CompleteCount);
        Assert.True(context.Response.Headers.ContainsKey("X-Integration-Audit-Warning"));
    }

    [Fact]
    public async Task BeginFailsWhenBothAuditStoresAreUnavailable()
    {
        var httpContextAccessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext()
        };
        var service = CreateService(
            httpContextAccessor,
            new FakeAuditStore("Oracle", failBegin: true),
            new FakeAuditStore("Azure SQL", failBegin: true));

        await Assert.ThrowsAsync<ApiAuditException>(() =>
            service.BeginAsync(
                "Shiprocket",
                HttpMethods.Get,
                "orders",
                CancellationToken.None));
    }

    private static DualApiAuditService CreateService(
        IHttpContextAccessor httpContextAccessor,
        params IApiAuditStore[] stores) =>
        new(stores, NullLogger<DualApiAuditService>.Instance, httpContextAccessor);

    private sealed class FakeAuditStore(
        string name,
        bool failBegin = false,
        bool failUpdate = false) : IApiAuditStore
    {
        public string Name { get; } = name;

        public int BeginCount { get; private set; }

        public int CompleteCount { get; private set; }

        public ApiAuditPayload? RequestPayload { get; private set; }

        public ApiAuditPayload? ResponsePayload { get; private set; }

        public Task<long> BeginAsync(
            string provider,
            string method,
            string route,
            CancellationToken cancellationToken,
            ApiAuditPayload? requestPayload = null)
        {
            BeginCount++;
            RequestPayload = requestPayload;
            return failBegin
                ? Task.FromException<long>(new ApiAuditException("Simulated store failure."))
                : Task.FromResult((long)BeginCount);
        }

        public Task CompleteAsync(
            string provider,
            long apiCallId,
            int statusCode,
            long durationMilliseconds,
            CancellationToken cancellationToken,
            ApiAuditPayload? responsePayload = null)
        {
            CompleteCount++;
            ResponsePayload = responsePayload;
            return failUpdate
                ? Task.FromException(new ApiAuditException("Simulated store failure."))
                : Task.CompletedTask;
        }

        public Task FailAsync(
            string provider,
            long apiCallId,
            string errorCode,
            long durationMilliseconds,
            CancellationToken cancellationToken) =>
            CompleteAsync(
                provider,
                apiCallId,
                StatusCodes.Status500InternalServerError,
                durationMilliseconds,
                cancellationToken);
    }
}
