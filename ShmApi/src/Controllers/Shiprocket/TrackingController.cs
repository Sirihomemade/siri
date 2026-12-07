using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketTrackingController : ShmShiprocketController
{
    public ShmShiprocketTrackingController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Track Shipment by AWB</summary>
    [HttpGet("courier/track/awb/{awb_code}")]
    public Task<IActionResult> GetTrackingThroughAWB([FromRoute(Name = "awb_code")] string awbCode, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"courier/track/awb/{Uri.EscapeDataString(awbCode)}", cancellationToken);

    /// <summary>Track by AWB using query parameters</summary>
    [HttpGet("courier/track/awb")]
    public Task<IActionResult> GetTrackingByAWB(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "courier/track/awb", cancellationToken);

    /// <summary>Get Tracking Data for Multiple AWBS</summary>
    [HttpGet("courier/track/awbs")]
    public Task<IActionResult> GetTrackingDataForMultipleAWBS(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "courier/track/awbs", cancellationToken);

    /// <summary>Get Tracking through Shipment ID</summary>
    [HttpGet("courier/track/shipment/{shipment_id}")]
    public Task<IActionResult> GetTrackingThroughShipmentID([FromRoute(Name = "shipment_id")] string shipmentId, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"courier/track/shipment/{Uri.EscapeDataString(shipmentId)}", cancellationToken);

    /// <summary>Get Tracking Data through Order ID</summary>
    [HttpGet("courier/track")]
    public Task<IActionResult> GetTrackingDataThroughOrderID(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "courier/track", cancellationToken);

}
