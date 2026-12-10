using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ShmApi.Controllers.Orders;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using Xunit;

namespace ShmApi.Tests;

public sealed class OrderLifecycleControllerTests
{
    [Fact]
    public async Task DeliveredOrderCanRequestReturnOnlyWithMatchingEmailWithinConfiguredWindow()
    {
        var (storage, directory) = await CreateStorageAsync();
        try
        {
            await storage.SaveStoreShippingSettingsAsync(new StoreShippingSettings
            {
                CustomerReturnsEnabled = true,
                ReturnWindowDays = 7,
            });
            await storage.SaveOrdersAsync(
            [
                new Order
                {
                    Id = "SHM-RETURN1",
                    Email = "buyer@example.com",
                    Status = "Delivered",
                    CreatedAt = DateTime.UtcNow.AddDays(-2),
                    DeliveredAtUtc = DateTime.UtcNow.AddDays(-1),
                },
            ]);
            var controller = CreateController(storage);

            var wrongEmail = await controller.CreateReturnRequest(
                "SHM-RETURN1",
                "someone-else@example.com",
                new CreateReturnRequestDto { Reason = "Damaged" },
                CancellationToken.None);
            var accepted = await controller.CreateReturnRequest(
                "SHM-RETURN1",
                "buyer@example.com",
                new CreateReturnRequestDto { Reason = "Damaged" },
                CancellationToken.None);

            Assert.IsType<NotFoundObjectResult>(wrongEmail.Result);
            var created = Assert.IsType<CreatedAtActionResult>(accepted.Result);
            var response = Assert.IsType<CustomerReturnResponse>(created.Value);
            Assert.Equal("Requested", response.Status);
            Assert.Equal("Damaged", response.Reason);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("Processing", 0, "A return can only be requested")]
    [InlineData("Delivered", -8, "return window has ended")]
    public async Task ReturnRequestRejectsUndeliveredOrExpiredOrders(
        string status,
        int deliveredDaysAgo,
        string expectedError)
    {
        var (storage, directory) = await CreateStorageAsync();
        try
        {
            await storage.SaveStoreShippingSettingsAsync(new StoreShippingSettings
            {
                CustomerReturnsEnabled = true,
                ReturnWindowDays = 7,
            });
            await storage.SaveOrdersAsync(
            [
                new Order
                {
                    Id = "SHM-RETURN2",
                    Email = "buyer@example.com",
                    Status = status,
                    CreatedAt = DateTime.UtcNow.AddDays(-30),
                    DeliveredAtUtc = DateTime.UtcNow.AddDays(deliveredDaysAgo),
                },
            ]);
            var controller = CreateController(storage);

            var result = await controller.CreateReturnRequest(
                "SHM-RETURN2",
                "buyer@example.com",
                new CreateReturnRequestDto { Reason = "Not wanted" },
                CancellationToken.None);

            var conflict = Assert.IsType<ConflictObjectResult>(result.Result);
            Assert.Contains(expectedError, conflict.Value!.ToString());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task<(JsonStorageService Storage, string Directory)> CreateStorageAsync()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-order-lifecycle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DATA_FILE"] = Path.Combine(directory, "data.json") })
            .Build();
        var storage = new JsonStorageService(configuration);
        await storage.InitializeAsync();
        return (storage, directory);
    }

    private static OrderLifecycleController CreateController(IStorageService storage) =>
        new(
            storage,
            new UnusedWorkflow(),
            new UnusedShippingService(),
            new UnusedRazorpayService(),
            NullLogger<OrderLifecycleController>.Instance);

    private sealed class UnusedWorkflow : IShiprocketOrderWorkflowService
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

    private sealed class UnusedShippingService : ICheckoutShippingService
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

    private sealed class UnusedRazorpayService : IRazorpayService
    {
        public Task<RazorpayOrderDto> CreateOrderAsync(decimal amount, string receipt, string customerEmail) => throw new NotSupportedException();
        public Task<RazorpayPaymentDto> GetPaymentAsync(string paymentId) => throw new NotSupportedException();
        public Task<bool> VerifySignatureAsync(string orderId, string paymentId, string signature) => throw new NotSupportedException();
        public Task<RazorpayRefundDto> RefundPaymentAsync(string paymentId, decimal amount, string reason) => throw new NotSupportedException();
    }
}
