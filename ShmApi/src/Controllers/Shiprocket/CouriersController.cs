using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketCouriersController : ShmShiprocketController
{
    public ShmShiprocketCouriersController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Generate AWB for Shipment</summary>
    [HttpPost("courier/assign/awb")]
    public Task<IActionResult> GenerateAWBForShipment(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "courier/assign/awb", cancellationToken);

    /// <summary>List of Couriers</summary>
    [HttpGet("courier/courierListWithCounts")]
    public Task<IActionResult> ListOfCouriers(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "courier/courierListWithCounts", cancellationToken);

    /// <summary>Request for Shipment Pickup</summary>
    [HttpPost("courier/generate/pickup")]
    public Task<IActionResult> RequestForShipmentPickup(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "courier/generate/pickup", cancellationToken);

    /// <summary>Upload Blocked Pincodes</summary>
    [HttpPost("blocked-pincodes/upload")]
    public Task<IActionResult> UploadBlockedPincodes(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "blocked-pincodes/upload", cancellationToken);

    /// <summary>Get Blocked Pincodes</summary>
    [HttpGet("block-pincodes/get")]
    public Task<IActionResult> GetBlockedPincodes(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "block-pincodes/get", cancellationToken);

}
