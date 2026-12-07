using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketOrdersController : ShmShiprocketController
{
    public ShmShiprocketOrdersController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Specific Order Details by Shiprocket order ID</summary>
    [HttpGet("orders/show/{order_id}")]
    public Task<IActionResult> GetSpecificOrderDetailsById(
        [FromRoute(Name = "order_id")] string orderId,
        CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"orders/show/{Uri.EscapeDataString(orderId)}", cancellationToken);

    /// <summary>Export your orders</summary>
    [HttpPost("orders/export")]
    public Task<IActionResult> ExportYourOrders(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/export", cancellationToken);

}
