using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketProductsController : ShmShiprocketController
{
    public ShmShiprocketProductsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get All Products</summary>
    [HttpGet("products")]
    public Task<IActionResult> GetAllProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "products", cancellationToken);

    /// <summary>Get Specific Product Details</summary>
    [HttpGet("products/{product_id}")]
    public Task<IActionResult> GetSpecificProductDetails([FromRoute(Name = "product_id")] string productId, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, $"products/{Uri.EscapeDataString(productId)}", cancellationToken);

    /// <summary>Add New Products</summary>
    [HttpPost("products")]
    public Task<IActionResult> AddNewProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "products", cancellationToken);

    /// <summary>Update Product</summary>
    [HttpPut("products/{product_id}")]
    public Task<IActionResult> UpdateProduct(
        [FromRoute(Name = "product_id")] string productId,
        CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Put, $"products/{Uri.EscapeDataString(productId)}", cancellationToken);

    /// <summary>Convert to QC Product</summary>
    [HttpPost("products/qc-product-update/{productid}")]
    public Task<IActionResult> ConvertToQCProduct([FromRoute(Name = "productid")] string productid, CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, $"products/qc-product-update/{Uri.EscapeDataString(productid)}", cancellationToken);

    /// <summary>Bulk Import Products</summary>
    [HttpPost("products/import")]
    public Task<IActionResult> BulkImportProducts(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "products/import", cancellationToken);

    /// <summary>Download Product Import CSV Template</summary>
    [HttpGet("products/sample")]
    public Task<IActionResult> GetSampleCsvFormat(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "products/sample", cancellationToken);

}
