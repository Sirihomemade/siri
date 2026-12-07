using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketNdrController : ShmShiprocketController
{
    public ShmShiprocketNdrController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get All NDR Shipments</summary>
    [HttpGet("ndr/all")]
    public Task<IActionResult> GetAllNDRShipments(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "ndr/all", cancellationToken);

    /// <summary>Get Specific NDR Shipment Details</summary>
    [HttpGet("ndr/{awb}")]
    public Task<IActionResult> GetSpecificNDRShipmentDetails([FromRoute(Name = "awb")] string awb, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"ndr/{Uri.EscapeDataString(awb)}", cancellationToken);

    /// <summary>Action NDR</summary>
    [HttpPost("ndr/{awb}/action")]
    public Task<IActionResult> ActionNDR([FromRoute(Name = "awb")] string awb, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, $"ndr/{Uri.EscapeDataString(awb)}/action", cancellationToken);

    /// <summary>NDR reattempt</summary>
    [HttpPost("ndr/reattempt")]
    public Task<IActionResult> Reattempt(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "ndr/reattempt", cancellationToken);

    /// <summary>NDR return-to-origin action</summary>
    [HttpPost("ndr/rto")]
    public Task<IActionResult> Rto(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "ndr/rto", cancellationToken);

}
