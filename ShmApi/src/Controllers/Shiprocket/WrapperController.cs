using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketWrapperController : ShmShiprocketController
{
    public ShmShiprocketWrapperController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Create Forward Shipment</summary>
    [HttpPost("shipments/create/forward-shipment")]
    public Task<IActionResult> Forward(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "shipments/create/forward-shipment", cancellationToken);

    /// <summary>Create Return Shipment</summary>
    [HttpPost("shipments/create/return-shipment")]
    public Task<IActionResult> Return(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "shipments/create/return-shipment", cancellationToken);

}
