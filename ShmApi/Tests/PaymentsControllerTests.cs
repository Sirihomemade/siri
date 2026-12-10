using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Controllers.Payments;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using Xunit;

namespace ShmApi.Tests;

public sealed class PaymentsControllerTests
{
    private const string PaymentStatusPendingMessage =
        "Your payment is being verified. Please wait while we confirm your transaction.";

    [Fact]
    public async Task VerifyPayment_CapturedPaymentCreatesOrderAndDeductsStockOnce()
    {
        var (storage, directory, payment) = await CreateStorageAsync();
        try
        {
            var razorpay = new StaticRazorpayService("captured", payment);
            var controller = CreateController(storage, razorpay);
            var request = CreateVerifyRequest(payment);

            var firstResult = await controller.VerifyPayment(request, CancellationToken.None);
            var firstResponse = Assert.IsType<OkObjectResult>(firstResult);
            using var firstBody = Serialize(firstResponse.Value!);
            var orderId = firstBody.RootElement.GetProperty("order").GetProperty("id").GetString();
            Assert.Equal(payment.OrderId, orderId);
            Assert.Equal("Paid", firstBody.RootElement.GetProperty("paymentStatus").GetString());
            Assert.Equal("Payment Successfully Received!", firstBody.RootElement.GetProperty("message").GetString());

            var retryResult = await controller.VerifyPayment(request, CancellationToken.None);
            var retryResponse = Assert.IsType<OkObjectResult>(retryResult);
            using var retryBody = Serialize(retryResponse.Value!);
            Assert.Equal(orderId, retryBody.RootElement.GetProperty("order").GetProperty("id").GetString());

            var orders = await storage.GetOrdersAsync();
            var payments = await storage.GetPaymentsAsync();
            var products = await storage.GetProductsAsync();
            Assert.Single(orders);
            Assert.Equal("paid", payments.Single().Status);
            Assert.Equal("created", payments.Single().OrderCreationStatus);
            Assert.Equal(8, products.Single(product => product.Id == "sweet-1").Stock);
            Assert.Equal("created", orders.Single().NotificationStatus?.Shipment);
            Assert.True(orders.Single().PickupRequested);
            Assert.Equal(2, razorpay.GetPaymentCalls);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task VerifyPayment_AuthorizedPaymentReturnsPendingWithoutCreatingOrder()
    {
        var (storage, directory, payment) = await CreateStorageAsync();
        try
        {
            var controller = CreateController(storage, new StaticRazorpayService("authorized", payment));

            var result = await controller.VerifyPayment(CreateVerifyRequest(payment), CancellationToken.None);

            var response = Assert.IsType<AcceptedResult>(result);
            using var body = Serialize(response.Value!);
            Assert.Equal("Pending", body.RootElement.GetProperty("paymentStatus").GetString());
            Assert.Equal(PaymentStatusPendingMessage, body.RootElement.GetProperty("message").GetString());
            Assert.Empty(await storage.GetOrdersAsync());
            Assert.Equal(10, (await storage.GetProductsAsync()).Single().Stock);
            Assert.Equal("pending", (await storage.GetPaymentsAsync()).Single().Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task VerifyPayment_FailedPaymentIsRecordedWithoutCreatingOrder()
    {
        var (storage, directory, payment) = await CreateStorageAsync();
        try
        {
            var controller = CreateController(storage, new StaticRazorpayService("failed", payment));

            var result = await controller.VerifyPayment(CreateVerifyRequest(payment), CancellationToken.None);

            var response = Assert.IsType<OkObjectResult>(result);
            using var body = Serialize(response.Value!);
            Assert.Equal("Failed", body.RootElement.GetProperty("paymentStatus").GetString());
            Assert.Equal("Payment failed. Please try again.", body.RootElement.GetProperty("message").GetString());
            Assert.Empty(await storage.GetOrdersAsync());
            Assert.Equal("failed", (await storage.GetPaymentsAsync()).Single().Status);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task VerifyPayment_CapturedAmountMismatchIsRetainedForSupportWithoutCreatingOrder()
    {
        var (storage, directory, payment) = await CreateStorageAsync();
        try
        {
            var controller = CreateController(storage, new StaticRazorpayService("captured", payment, 10m));

            var result = await controller.VerifyPayment(CreateVerifyRequest(payment), CancellationToken.None);

            var response = Assert.IsType<AcceptedResult>(result);
            using var body = Serialize(response.Value!);
            Assert.Equal("Paid", body.RootElement.GetProperty("paymentStatus").GetString());
            Assert.Equal("support_required", body.RootElement.GetProperty("orderCreationStatus").GetString());
            Assert.Empty(await storage.GetOrdersAsync());
            Assert.Equal("paid", (await storage.GetPaymentsAsync()).Single().Status);
            Assert.Equal(10, (await storage.GetProductsAsync()).Single().Stock);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static ShmPaymentsController CreateController(JsonStorageService storage, IRazorpayService razorpay)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["RAZORPAY_KEY_SECRET"] = "test-secret" })
            .Build();
        return new ShmPaymentsController(
            storage,
            razorpay,
            new StaticShippingService(),
            configuration,
            NullLogger<ShmPaymentsController>.Instance,
            new SuccessfulShiprocketWorkflowService());
    }

    private static Dtos.PaymentVerifyRequest CreateVerifyRequest(Payment payment) => new()
    {
        RazorpayOrderId = payment.GatewayOrderId,
        RazorpayPaymentId = $"pay-{Guid.NewGuid():N}",
        RazorpaySignature = "valid-signature"
    };

    private static async Task<(JsonStorageService Storage, string Directory, Payment Payment)> CreateStorageAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-payment-{Guid.NewGuid():N}");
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
        var payment = new Payment
        {
            GatewayOrderId = $"order-{Guid.NewGuid():N}",
            OrderId = $"SHM-{Guid.NewGuid():N}",
            Total = 42.50m,
            Subtotal = 600,
            DeliveryFee = 42.50m,
            ShippingCourierCompanyId = 34,
            ShippingCourierName = "Economy Courier",
            EstimatedDeliveryDays = "2",
            Shipping = new ShippingDetails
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
            Items =
            [
                new OrderItem { ProductId = "sweet-1", Name = "Test sweet", Price = 600, Quantity = 2 }
            ],
        };
        await storage.SavePaymentsAsync([payment]);
        return (storage, directory, payment);
    }

    private static JsonDocument Serialize(object value) =>
        JsonDocument.Parse(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));

    private sealed class StaticShippingService : ICheckoutShippingService
    {
        public Task<CheckoutShippingRate?> GetCheapestRateAsync(
            string pickupPincode,
            string country,
            string deliveryPincode,
            decimal declaredValue,
            IReadOnlyCollection<CheckoutItemDto> items,
            StoreShippingSettings settings,
            CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class StaticRazorpayService(string status, Payment payment, decimal? amountOverride = null) : IRazorpayService
    {
        public int GetPaymentCalls { get; private set; }

        public Task<RazorpayOrderDto> CreateOrderAsync(decimal amount, string receipt, string customerEmail) =>
            throw new NotSupportedException();

        public Task<RazorpayPaymentDto> GetPaymentAsync(string paymentId)
        {
            GetPaymentCalls++;
            return Task.FromResult(new RazorpayPaymentDto
            {
                Id = paymentId,
                OrderId = payment.GatewayOrderId,
                Amount = amountOverride ?? payment.Total,
                Currency = "INR",
                Status = status
            });
        }

        public Task<bool> VerifySignatureAsync(string orderId, string paymentId, string signature) =>
            Task.FromResult(signature == "valid-signature");

        public Task<RazorpayRefundDto> RefundPaymentAsync(string paymentId, decimal amount, string reason) =>
            throw new NotSupportedException();
    }

    private sealed class SuccessfulShiprocketWorkflowService : IShiprocketOrderWorkflowService
    {
        public Task<PickupLocation> GetPickupLocationAsync(string pincode, CancellationToken cancellationToken) =>
            Task.FromResult(new PickupLocation(
                "Store",
                pincode,
                "pickup-1",
                "Store contact",
                "store@example.com",
                "+919876543210",
                "7th Cross Road",
                "",
                "Bengaluru",
                "Karnataka",
                "India"));

        public Task CreateForwardOrderAsync(Order order, StoreShippingSettings settings, PickupLocation pickupLocation, CancellationToken cancellationToken)
        {
            order.ShiprocketOrderId = "shiprocket-order";
            order.ShiprocketShipmentId = "shiprocket-shipment";
            return Task.CompletedTask;
        }

        public Task AssignForwardCourierAsync(Order order, CancellationToken cancellationToken)
        {
            order.AwbCode = "awb-1";
            return Task.CompletedTask;
        }

        public Task RequestForwardPickupAsync(Order order, CancellationToken cancellationToken)
        {
            order.PickupRequested = true;
            return Task.CompletedTask;
        }

        public Task CreateReturnOrderAsync(Order order, StoreShippingSettings settings, PickupLocation pickupLocation, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AssignReturnCourierAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task RequestReturnPickupAsync(Order order, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<TrackingEvent>> GetTrackingAsync(string awb, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
