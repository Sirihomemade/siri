using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using ShmApi.Controllers;
using ShmApi.Models;
using ShmApi.Services;
using Xunit;

namespace ShmApi.Tests;

public sealed class StoreOrderLookupTests
{
    [Fact]
    public async Task FindOrders_MatchesShiprocketOrderIdAndStillRequiresCustomerEmail()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"shm-order-lookup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["DATA_FILE"] = Path.Combine(directory, "data.json"),
            })
            .Build();

        try
        {
            var storage = new JsonStorageService(configuration);
            await storage.InitializeAsync();
            await storage.SaveOrdersAsync(
            [
                new Order
                {
                    Id = "SHM-TEST-ORDER",
                    Email = "buyer@example.com",
                    ShiprocketOrderId = "SR-TEST-ORDER-1",
                },
            ]);
            var controller = new ShmStoreController(storage);

            var matching = await controller.FindOrders("buyer@example.com", "SR-TEST-ORDER-1");
            var matchingOrders = Assert.IsType<List<Order>>(Assert.IsType<OkObjectResult>(matching.Result).Value);
            var wrongCustomer = await controller.FindOrders("other@example.com", "SR-TEST-ORDER-1");
            var wrongCustomerOrders = Assert.IsType<List<Order>>(Assert.IsType<OkObjectResult>(wrongCustomer.Result).Value);

            Assert.Single(matchingOrders);
            Assert.Equal("SHM-TEST-ORDER", matchingOrders[0].Id);
            Assert.Empty(wrongCustomerOrders);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
