using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketPickupAddressesController : ShmShiprocketController
{
    public ShmShiprocketPickupAddressesController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>List Pickup Locations</summary>
    [HttpGet("settings/company/pickup")]
    public Task<IActionResult> GetAllPickupLocations(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "settings/company/pickup", cancellationToken);

    /// <summary>Add a New Pickup Location</summary>
    [HttpPost("settings/company/addpickup")]
    public Task<IActionResult> AddANewPickupLocation(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "settings/company/addpickup", cancellationToken);

}
