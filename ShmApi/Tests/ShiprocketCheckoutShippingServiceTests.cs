using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Dtos;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Models;
using ShmApi.Services.Shipping;
using Xunit;

namespace ShmApi.Tests;

public class ShiprocketCheckoutShippingServiceTests
{
    [Fact]
    public async Task GetCheapestRateAsync_UsesPickupDestinationWeightAndDeclaredValue()
    {
        var gateway = new FakeShiprocketGateway(
            """{"data":{"available_courier_companies":[{"courier_name":"Priority","courier_company_id":22,"rate":70,"freight_charge":60},{"courier_name":"Economy","courier_company_id":11,"rate":55,"freight_charge":42.5}]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        var rate = await service.GetCheapestRateAsync(
            "560015",
            "India",
            "560001",
            650,
            [
                new CheckoutItemDto { ProductId = "sweet-1", Size = "500g", Quantity = 1 },
                new CheckoutItemDto { ProductId = "sweet-2", Size = "250g", Quantity = 1 },
            ],
            ConfiguredShippingSettings(),
            CancellationToken.None);

        Assert.NotNull(rate);
        Assert.Equal("Economy", rate.CourierName);
        Assert.Equal(11, rate.CourierCompanyId);
        Assert.Equal(42.5m, rate.Amount);
        Assert.Contains("pickup_postcode=560015", gateway.Query);
        Assert.Contains("delivery_postcode=560001", gateway.Query);
        Assert.Contains("weight=0.75", gateway.Query);
        Assert.Contains("declared_value=650", gateway.Query);
        Assert.Contains("length=20", gateway.Query);
        Assert.Contains("breadth=15", gateway.Query);
        Assert.Contains("height=10", gateway.Query);
    }

    [Fact]
    public async Task GetCheapestRateAsync_RanksByPriceEtaAndCourierPerformance()
    {
        var gateway = new FakeShiprocketGateway(
            """{"data":{"available_courier_companies":[{"courier_name":"Fast premium","courier_company_id":20,"freight_charge":50,"estimated_delivery_days":1,"rating":5},{"courier_name":"Slow economy","courier_company_id":10,"freight_charge":40,"estimated_delivery_days":5,"rating":5},{"courier_name":"Fast economy lower rating","courier_company_id":11,"freight_charge":40,"estimated_delivery_days":2,"rating":3,"delivery_performance":95},{"courier_name":"Fast economy lower performance","courier_company_id":12,"freight_charge":40,"estimated_delivery_days":2,"rating":4,"delivery_performance":80},{"courier_name":"Fast economy best performance","courier_company_id":13,"freight_charge":40,"estimated_delivery_days":2,"rating":4,"delivery_performance":90},{"courier_name":"Unavailable","courier_company_id":1,"freight_charge":1,"estimated_delivery_days":1,"rating":5,"is_serviceable":false}]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        var rate = await service.GetCheapestRateAsync(
            "560015",
            "India",
            "560001",
            650,
            [new CheckoutItemDto { ProductId = "sweet-1", Size = "500g", Quantity = 1 }],
            ConfiguredShippingSettings(),
            CancellationToken.None);

        Assert.NotNull(rate);
        Assert.Equal("Fast economy best performance", rate.CourierName);
        Assert.Equal(13, rate.CourierCompanyId);
        Assert.Equal(40m, rate.Amount);
        Assert.Equal("2", rate.EstimatedDeliveryDays);
        Assert.NotNull(rate.EstimatedDeliveryDate);
    }

    [Fact]
    public async Task GetCheapestRateAsync_ReturnsNullWhenNoCourierServesDestination()
    {
        var gateway = new FakeShiprocketGateway(
            """{"data":{"available_courier_companies":[]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        var rate = await service.GetCheapestRateAsync(
            "560015",
            "India",
            "560001",
            300,
            [new CheckoutItemDto { ProductId = "sweet-1", Size = "250g", Quantity = 1 }],
            ConfiguredShippingSettings(),
            CancellationToken.None);

        Assert.Null(rate);
    }

    [Fact]
    public async Task GetCheapestRateAsync_RejectsInvalidIndianPincodeWithoutCallingShiprocket()
    {
        var gateway = new FakeShiprocketGateway("""{"data":{"available_courier_companies":[]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        await Assert.ThrowsAsync<ArgumentException>(() => service.GetCheapestRateAsync(
            "560015",
            "India",
            "56A001",
            300,
            [new CheckoutItemDto { ProductId = "sweet-1", Size = "250g", Quantity = 1 }],
            ConfiguredShippingSettings(),
            CancellationToken.None));

        Assert.Equal(0, gateway.SendCount);
    }

    [Fact]
    public async Task GetCheapestRateAsync_ReturnsUnavailableForNonIndianDestinations()
    {
        var gateway = new FakeShiprocketGateway("""{"data":{"available_courier_companies":[]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        var rate = await service.GetCheapestRateAsync(
            "560015",
            "United States",
            "10001",
            300,
            [new CheckoutItemDto { ProductId = "sweet-1", Size = "250g", Quantity = 1 }],
            ConfiguredShippingSettings(),
            CancellationToken.None);

        Assert.Null(rate);
        Assert.Equal(0, gateway.SendCount);
    }

    [Fact]
    public async Task GetCheapestRateAsync_RequiresConfiguredDimensions()
    {
        var gateway = new FakeShiprocketGateway("""{"data":{"available_courier_companies":[]}}""");
        var service = new ShiprocketCheckoutShippingService(gateway, NullLogger<ShiprocketCheckoutShippingService>.Instance);

        var exception = await Assert.ThrowsAsync<ShiprocketApiException>(() => service.GetCheapestRateAsync(
            "560015",
            "India",
            "560001",
            300,
            [new CheckoutItemDto { ProductId = "sweet-1", Size = "250g", Quantity = 1 }],
            new StoreShippingSettings(),
            CancellationToken.None));

        Assert.Equal(503, exception.StatusCode);
        Assert.Equal(0, gateway.SendCount);
    }

    private static StoreShippingSettings ConfiguredShippingSettings() => new()
    {
        PackageLengthCm = 20,
        PackageBreadthCm = 15,
        PackageHeightCm = 10,
    };

    private sealed class FakeShiprocketGateway(string responseBody) : IShiprocketGatewayService
    {
        public int SendCount { get; private set; }
        public string Query { get; private set; } = string.Empty;

        public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ClearTokenAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<HttpResponseMessage> SendAsync(
            HttpMethod method,
            string route,
            string query,
            HttpContent? content,
            CancellationToken cancellationToken)
        {
            SendCount++;
            Assert.Equal(HttpMethod.Get, method);
            Assert.Equal("courier/serviceability/", route);
            Query = query;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json"),
            });
        }
    }
}
