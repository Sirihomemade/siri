using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketReturnExchangeOrdersController : ShmShiprocketController
{
    public ShmShiprocketReturnExchangeOrdersController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Create a Return Order</summary>
    [HttpPost("orders/create/return")]
    public Task<IActionResult> CreateAReturnOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/create/return", cancellationToken);

    /// <summary>Create Exchange Order</summary>
    [HttpPost("orders/create/exchange")]
    public Task<IActionResult> CreateExchangeOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/create/exchange", cancellationToken);

    /// <summary>Update Return Order</summary>
    [HttpPost("orders/edit")]
    public Task<IActionResult> UpdateReturnOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/edit", cancellationToken);

    /// <summary>Get All Return Orders</summary>
    [HttpGet("orders/processing/return")]
    public Task<IActionResult> GetAllReturnOrders(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "orders/processing/return", cancellationToken);

}
