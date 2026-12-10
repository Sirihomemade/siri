using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using Xunit;

namespace ShmApi.Tests;

public sealed class ShiprocketOrderWorkflowServiceTests
{
    [Fact]
    public async Task ForwardShipmentPersistsProviderIdsAndRequestsPickupWithAssignedCourier()
    {
        var shiprocket = new FakeShiprocketService(
            (HttpMethod.Post, "orders/create", """{"order_id":123,"shipment_id":456,"status":"NEW"}"""),
            (HttpMethod.Post, "courier/assign/awb", """{"response":{"data":{"awb_code":"AWB123","courier_name":"Economy","tracking_url":"https://track.example/AWB123"}}}"""),
            (HttpMethod.Post, "courier/generate/pickup", """{"pickup_status":1}"""));
        var service = CreateService(shiprocket);
        var order = CreateOrder();
        order.ShiprocketCourierCompanyId = 11;
        var settings = ConfiguredSettings();
        var pickup = CreatePickupLocation();

        await service.CreateForwardOrderAsync(order, settings, pickup, CancellationToken.None);
        await service.AssignForwardCourierAsync(order, CancellationToken.None);
        await service.RequestForwardPickupAsync(order, CancellationToken.None);

        Assert.Equal("123", order.ShiprocketOrderId);
        Assert.Equal("456", order.ShiprocketShipmentId);
        Assert.Equal("AWB123", order.AwbCode);
        Assert.Equal("Economy", order.CourierName);
        Assert.Equal("https://track.example/AWB123", order.TrackingUrl);
        Assert.True(order.PickupRequested);
        using var forwardPayload = System.Text.Json.JsonDocument.Parse(shiprocket.Payloads[0]);
        Assert.Equal("Siri's Home Mades", forwardPayload.RootElement.GetProperty("pickup_location").GetString());
        Assert.Contains("\"length\":\"20\"", shiprocket.Payloads[0]);
        Assert.Contains("\"breadth\":\"15\"", shiprocket.Payloads[0]);
        Assert.Contains("\"height\":\"10\"", shiprocket.Payloads[0]);
        Assert.Contains("\"courier_id\":11", shiprocket.Payloads[1]);
        Assert.Contains("\"shipment_id\":[456]", shiprocket.Payloads[2]);
    }

    [Fact]
    public async Task ReturnShipmentUsesCustomerPickupAndStoreDeliveryWithLowestCourier()
    {
        var shiprocket = new FakeShiprocketService(
            (HttpMethod.Post, "orders/create/return", """{"order_id":321,"shipment_id":654,"status":"NEW"}"""));
        var shipping = new FakeCheckoutShippingService();
        var service = CreateService(shiprocket, shipping);
        var order = CreateOrder();
        order.ReturnRequest = new OrderReturnRequest { Reason = "Item arrived damaged" };

        await service.CreateReturnOrderAsync(order, ConfiguredSettings(), CreatePickupLocation(), CancellationToken.None);

        Assert.Equal("321", order.ReturnRequest.ShiprocketOrderId);
        Assert.Equal("654", order.ReturnRequest.ShiprocketShipmentId);
        Assert.Equal(17, order.ReturnRequest.CourierCompanyId);
        Assert.Equal("560001", shipping.PickupPincode);
        Assert.Equal("560015", shipping.DeliveryPincode);
        using var returnPayload = System.Text.Json.JsonDocument.Parse(shiprocket.Payloads[0]);
        Assert.Equal("Buyer", returnPayload.RootElement.GetProperty("pickup_customer_name").GetString());
        Assert.Equal("Siri's Home Mades", returnPayload.RootElement.GetProperty("shipping_customer_name").GetString());
        Assert.Equal("560015", returnPayload.RootElement.GetProperty("shipping_pincode").GetString());
    }

    [Fact]
    public async Task TrackingResponseIsMappedToCarrierEvents()
    {
        var shiprocket = new FakeShiprocketService(
            (HttpMethod.Get, "courier/track/awb/AWB123", """{"tracking_data":{"shipment_track":[{"status":"Delivered","activity":"Delivered to customer","location":"Bengaluru","date":"2026-03-10 10:30:00"}]}}"""));
        var service = CreateService(shiprocket);

        var events = await service.GetTrackingAsync("AWB123", CancellationToken.None);

        var trackingEvent = Assert.Single(events);
        Assert.Equal("Delivered", trackingEvent.Status);
        Assert.Equal("Delivered to customer", trackingEvent.Description);
        Assert.Equal("Bengaluru", trackingEvent.Location);
        Assert.Equal(new DateTime(2026, 3, 10, 10, 30, 0, DateTimeKind.Utc), trackingEvent.OccurredAt);
    }

    private static ShiprocketOrderWorkflowService CreateService(
        FakeShiprocketService shiprocket,
        FakeCheckoutShippingService? shipping = null) =>
        new(
            shiprocket,
            new FakeShiprocketAuditService(),
            shipping ?? new FakeCheckoutShippingService(),
            NullLogger<ShiprocketOrderWorkflowService>.Instance);

    private static Order CreateOrder() => new()
    {
        Id = "SHM-TEST123",
        Customer = "Buyer",
        Email = "buyer@example.com",
        Subtotal = 650,
        Total = 700,
        Shipping = new ShippingDetails
        {
            FirstName = "Buyer",
            LastName = "Example",
            Email = "buyer@example.com",
            Phone = "9876543210",
            Address1 = "10 Example Street",
            City = "Bengaluru",
            State = "Karnataka",
            Country = "India",
            Pincode = "560001",
        },
        Items = [new OrderItem { ProductId = "sweet-1", Name = "Sweet box", Size = "500g", Price = 650, Quantity = 1 }],
    };

    private static StoreShippingSettings ConfiguredSettings() => new()
    {
        PackageLengthCm = 20,
        PackageBreadthCm = 15,
        PackageHeightCm = 10,
    };

    private static PickupLocation CreatePickupLocation() => new(
        "Siri's Home Mades",
        "560015",
        "789",
        "Siri's Home Mades",
        "store@example.com",
        "9876543210",
        "7th Cross Road",
        "Kammagondahalli, Jalahalli West",
        "Bengaluru",
        "Karnataka",
        "India");

    private sealed class FakeShiprocketService(params (HttpMethod Method, string Route, string Body)[] responses)
        : IShiprocketService
    {
        private readonly Queue<(HttpMethod Method, string Route, string Body)> _responses = new(responses);
        public List<string> Payloads { get; } = [];

        public Task<string> GetTokenAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task ClearTokenAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task<HttpResponseMessage> SendAsync(
            HttpMethod method,
            string route,
            string query,
            HttpContent? content,
            CancellationToken cancellationToken)
        {
            var (expectedMethod, expectedRoute, body) = _responses.Dequeue();
            Assert.Equal(expectedMethod, method);
            Assert.Equal(expectedRoute, route);
            Payloads.Add(content is null ? string.Empty : await content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class FakeShiprocketAuditService : IShiprocketAuditService
    {
        public Task<long> BeginCallAsync(string categoryKey, string operationName, string method, string route, CancellationToken cancellationToken) =>
            Task.FromResult(1L);
        public Task CompleteCallAsync(long apiCallId, int statusCode, long durationMilliseconds, CancellationToken cancellationToken) =>
            Task.CompletedTask;
        public Task FailCallAsync(long apiCallId, string errorCode, long durationMilliseconds, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FakeCheckoutShippingService : ICheckoutShippingService
    {
        public string? PickupPincode { get; private set; }
        public string? DeliveryPincode { get; private set; }

        public Task<CheckoutShippingRate?> GetCheapestRateAsync(
            string pickupPincode,
            string country,
            string deliveryPincode,
            decimal declaredValue,
            IReadOnlyCollection<CheckoutItemDto> items,
            StoreShippingSettings settings,
            CancellationToken cancellationToken)
        {
            PickupPincode = pickupPincode;
            DeliveryPincode = deliveryPincode;
            return Task.FromResult<CheckoutShippingRate?>(new CheckoutShippingRate("Economy", 17, 42.5m, "3"));
        }
    }
}
