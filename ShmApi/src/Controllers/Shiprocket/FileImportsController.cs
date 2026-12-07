using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketFileImportsController : ShmShiprocketController
{
    public ShmShiprocketFileImportsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get File Import Results</summary>
    [HttpGet("errors/{import_id}/check")]
    public Task<IActionResult> GetFileImportResults([FromRoute(Name = "import_id")] string importId, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"errors/{Uri.EscapeDataString(importId)}/check", cancellationToken);

}
