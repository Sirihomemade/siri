using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketInventoryController : ShmShiprocketController
{
    public ShmShiprocketInventoryController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Inventory Details</summary>
    [HttpGet("inventory")]
    public Task<IActionResult> GetInventoryDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "inventory", cancellationToken);

    /// <summary>Update Product Inventory</summary>
    [HttpPut("inventory/{product_id}/update")]
    public Task<IActionResult> UpdateYourInventory([FromRoute(Name = "product_id")] string productId, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Put, $"inventory/{Uri.EscapeDataString(productId)}/update", cancellationToken);

    /// <summary>Update Inventory</summary>
    [HttpPost("inventory")]
    public Task<IActionResult> UpdateInventory(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "inventory", cancellationToken);

}
