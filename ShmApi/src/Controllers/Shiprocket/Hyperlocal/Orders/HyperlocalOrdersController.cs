using Microsoft.AspNetCore.Mvc;
using ShmApi.Controllers.Shiprocket;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket.Hyperlocal.Orders;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketHyperlocalOrdersController : ShmShiprocketController
{
    public ShmShiprocketHyperlocalOrdersController(
        IShiprocketService shiprocket,
        IApiAuditService audit)
        : base(shiprocket, audit)
    {
    }

    /// <summary>Create a Shiprocket custom order, including Hyperlocal coordinates when needed</summary>
    [HttpPost("orders/create/adhoc")]
    public Task<IActionResult> CreateCustomOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/create/adhoc", cancellationToken);

    /// <summary>Get orders and apply Shiprocket's filter_by/filter query parameters</summary>
    [HttpGet("orders")]
    public Task<IActionResult> GetAllOrders(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "orders", cancellationToken);
}
