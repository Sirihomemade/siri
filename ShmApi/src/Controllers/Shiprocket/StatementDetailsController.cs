using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketStatementDetailsController : ShmShiprocketController
{
    public ShmShiprocketStatementDetailsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Statement Details</summary>
    [HttpGet("account/statement")]
    public Task<IActionResult> GetStatementDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "account/statement", cancellationToken);

}
