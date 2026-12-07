using Microsoft.AspNetCore.Mvc;
using ShmApi.Controllers.Shiprocket;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket.Hyperlocal.Couriers;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketHyperlocalCouriersController : ShmShiprocketController
{
    public ShmShiprocketHyperlocalCouriersController(
        IShiprocketService shiprocket,
        IApiAuditService audit)
        : base(shiprocket, audit)
    {
    }

    /// <summary>Check courier availability and shipping rates for a Hyperlocal delivery</summary>
    [HttpGet("courier/serviceability/")]
    public Task<IActionResult> CheckCourierServiceability(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "courier/serviceability/", cancellationToken);
}
