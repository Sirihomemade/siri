using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketCreateUpdateOrderController : ShmShiprocketController
{
    public ShmShiprocketCreateUpdateOrderController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Create Channel Specific Order</summary>
    [HttpPost("orders/create")]
    public Task<IActionResult> CreateChannelSpecificOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/create", cancellationToken);

    /// <summary>Change/Update Pickup Location of Created Orders</summary>
    [HttpPatch("orders/address/pickup")]
    public Task<IActionResult> ChangeUpdatePickupLocationOfCreatedOrders(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Patch, "orders/address/pickup", cancellationToken);

    /// <summary>Update Customer Delivery Address</summary>
    [HttpPost("orders/address/update")]
    public Task<IActionResult> UpdateCustomerDeliveryAddress(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/address/update", cancellationToken);

    /// <summary>Update Order</summary>
    [HttpPost("orders/update/adhoc")]
    public Task<IActionResult> UpdateOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/update/adhoc", cancellationToken);

    /// <summary>Cancel an Order</summary>
    [HttpPost("orders/cancel")]
    public Task<IActionResult> CancelAnOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/cancel", cancellationToken);

    /// <summary>Add Inventory for Ordered Product</summary>
    [HttpPatch("orders/fulfill")]
    public Task<IActionResult> AddInventoryForOrderedProduct(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Patch, "orders/fulfill", cancellationToken);

    /// <summary>Map Unmapped Products</summary>
    [HttpPatch("orders/mapping")]
    public Task<IActionResult> MapUnmappedProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Patch, "orders/mapping", cancellationToken);

    /// <summary>Import Orders in Bulk</summary>
    [HttpPost("orders/import")]
    public Task<IActionResult> ImportOrdersInBulk(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/import", cancellationToken);

}
