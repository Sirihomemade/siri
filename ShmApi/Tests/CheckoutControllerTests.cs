using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Controllers.Checkout;
using ShmApi.Controllers.Payments;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using Xunit;

namespace ShmApi.Tests;

public sealed class CheckoutControllerTests
{
    private const string UnserviceableMessage =
        "Sorry! Delivery service is currently unavailable for this PIN code. Please enter another delivery address.";

    [Fact]
    public async Task Quote_ReturnsRequestedMessageWhenDeliveryPinIsNotServiceable()
    {
        var (storage, directory) = await CreateStorageAsync();
        try
        {
            var controller = new ShmCheckoutController(
                storage,
                new StaticShippingService(null),
                NullLogger<ShmCheckoutController>.Instance);

            var result = await controller.Quote(CreateRequest(), CancellationToken.None);

            var response = Assert.IsType<UnprocessableEntityObjectResult>(result.Result);
            using var body = JsonDocument.Parse(JsonSerializer.Serialize(response.Value));
            Assert.Equal(UnserviceableMessage, body.RootElement.GetProperty("error").GetString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CreateOrder_RejectsChangedCourierBeforeCreatingRazorpayOrder()
    {
        var (storage, directory) = await CreateStorageAsync();
        try
        {
            var razorpay = new UnusedRazorpayService();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RAZORPAY_KEY_ID"] = "test-key",
                    ["RAZORPAY_KEY_SECRET"] = "test-secret",
                })
                .Build();
            var controller = new ShmPaymentsController(
                storage,
                razorpay,
                new StaticShippingService(new CheckoutShippingRate("Economy", 18, 42.5m, "2")),
                configuration,
                NullLogger<ShmPaymentsController>.Instance,
                new UnusedShiprocketWorkflowService());
            var request = CreateRequest();
            request.ExpectedShippingCourierCompanyId = 17;
            request.ExpectedShippingAmount = 42.5m;
            request.ExpectedDeliveryFee = 42.5m;

            var result = await controller.CreateOrder(request, CancellationToken.None);

            Assert.IsType<ConflictObjectResult>(result);
            Assert.Equal(0, razorpay.CreateOrderCalls);
            Assert.Empty(await storage.GetPaymentsAsync());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static CheckoutRequest CreateRequest() => new()
    {
        Shipping = new ShippingDetailsDto
        {
            FirstName = "Test",
            LastName = "Customer",
            Email = "buyer@example.com",
            Phone = "+919876543210",
            Address1 = "1 Test Street",
            City = "Bengaluru",
            State = "Karnataka",
            Country = "India",
            Pincode = "560001",
        },
        Items = [new CheckoutItemDto { ProductId = "sweet-1", Size = "250g", Quantity = 1 }],
    };

    private static async Task<(JsonStorageService Storage, string Directory)> CreateStorageAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-checkout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DATA_FILE"] = Path.Combine(directory, "data.json") })
            .Build();
        var storage = new JsonStorageService(configuration);
        await storage.InitializeAsync();
        await storage.SaveProductsAsync(
        [
            new Product
            {
                Id = "sweet-1",
                Name = "Test sweet",
                Price = 600,
                Price500 = 1200,
                Stock = 10,
                Image = "/test.jpg",
            },
        ]);
        await storage.SaveCheckoutPricingAsync(new CheckoutPricing { Configured = true });
        return (storage, directory);
    }

    private sealed class StaticShippingService(CheckoutShippingRate? rate) : ICheckoutShippingService
    {
        public Task<CheckoutShippingRate?> GetCheapestRateAsync(
            string pickupPincode,
            string country,
            string deliveryPincode,
            decimal declaredValue,
            IReadOnlyCollection<CheckoutItemDto> items,
            StoreShippingSettings settings,
            CancellationToken cancellationToken) =>
            Task.FromResult(rate);
    }

    private sealed class UnusedRazorpayService : IRazorpayService
    {
        public int CreateOrderCalls { get; private set; }

        public Task<RazorpayOrderDto> CreateOrderAsync(decimal amount, string receipt, string customerEmail)
        {
            CreateOrderCalls++;
            throw new InvalidOperationException("Razorpay order creation must not run for a changed shipping quote.");
        }

        public Task<RazorpayPaymentDto> GetPaymentAsync(string paymentId) => throw new NotSupportedException();
        public Task<bool> VerifySignatureAsync(string orderId, string paymentId, string signature) => throw new NotSupportedException();
        public Task<RazorpayRefundDto> RefundPaymentAsync(string paymentId, decimal amount, string reason) => throw new NotSupportedException();
    }

    private sealed class UnusedShiprocketWorkflowService : IShiprocketOrderWorkflowService
    {
        public Task<PickupLocation> GetPickupLocationAsync(string pincode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CreateForwardOrderAsync(Order order, StoreShippingSettings settings, PickupLocation pickupLocation, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AssignForwardCourierAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RequestForwardPickupAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CreateReturnOrderAsync(Order order, StoreShippingSettings settings, PickupLocation pickupLocation, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AssignReturnCourierAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RequestReturnPickupAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<TrackingEvent>> GetTrackingAsync(string awb, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
