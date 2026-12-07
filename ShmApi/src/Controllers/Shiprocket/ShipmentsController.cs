using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketShipmentsController : ShmShiprocketController
{
    public ShmShiprocketShipmentsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get All Shipment Details</summary>
    [HttpGet("shipments")]
    public Task<IActionResult> GetAllShipmentDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "shipments", cancellationToken);

    /// <summary>Get Details of Specific Shipment by shipment ID</summary>
    [HttpGet("shipments/{shipment_id}")]
    public Task<IActionResult> GetDetailsOfSpecificShipmentById(
        [FromRoute(Name = "shipment_id")] string shipmentId,
        CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"shipments/{Uri.EscapeDataString(shipmentId)}", cancellationToken);

    /// <summary>Cancel a Shipment</summary>
    [HttpPost("orders/cancel/shipment/awbs")]
    public Task<IActionResult> CancelAShipment(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/cancel/shipment/awbs", cancellationToken);

}
