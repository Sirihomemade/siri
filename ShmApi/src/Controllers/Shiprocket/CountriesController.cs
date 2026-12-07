using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketCountriesController : ShmShiprocketController
{
    public ShmShiprocketCountriesController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Country Codes</summary>
    [HttpGet("countries")]
    public Task<IActionResult> GetCountryCodes(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "countries", cancellationToken);

    /// <summary>Get All Zones</summary>
    [HttpGet("countries/zone")]
    public Task<IActionResult> GetAllZones(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "countries/zone", cancellationToken);

    /// <summary>Get Locality Details</summary>
    [HttpGet("countries/localities")]
    public Task<IActionResult> GetLocalityDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "countries/localities", cancellationToken);

}
