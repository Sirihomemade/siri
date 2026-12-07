using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketDiscrepancyDetailsController : ShmShiprocketController
{
    public ShmShiprocketDiscrepancyDetailsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Billing Discrepancies</summary>
    [HttpGet("billing/discrepancy")]
    public Task<IActionResult> GetDicrepancyData(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "billing/discrepancy", cancellationToken);

}
