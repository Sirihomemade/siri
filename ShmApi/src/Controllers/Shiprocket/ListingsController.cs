using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketListingsController : ShmShiprocketController
{
    public ShmShiprocketListingsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>List Listings</summary>
    [HttpGet("listings")]
    public Task<IActionResult> GetAllListings(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "listings", cancellationToken);

    /// <summary>Map Channel Product</summary>
    [HttpPost("listings/link")]
    public Task<IActionResult> MapChannelProduct(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "listings/link", cancellationToken);

    /// <summary>Import Catalog Mappings</summary>
    [HttpPost("listings/import")]
    public Task<IActionResult> ImportCatalogMappings(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "listings/import", cancellationToken);

    /// <summary>Export Mapped Products</summary>
    [HttpGet("listings/export/mapped")]
    public Task<IActionResult> ExportMappedProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "listings/export/mapped", cancellationToken);

    /// <summary>Export Unmapped Products</summary>
    [HttpGet("listings/export/unmapped")]
    public Task<IActionResult> ExportUnmappedProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "listings/export/unmapped", cancellationToken);

    /// <summary>Export Catalog Sample</summary>
    [HttpGet("listings/sample")]
    public Task<IActionResult> ExportCatalogSample(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "listings/sample", cancellationToken);

}
