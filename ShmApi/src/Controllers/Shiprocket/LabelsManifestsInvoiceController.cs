using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketLabelsManifestsInvoiceController : ShmShiprocketController
{
    public ShmShiprocketLabelsManifestsInvoiceController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Generate Manifest</summary>
    [HttpPost("manifests/generate")]
    public Task<IActionResult> GenerateManifest(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "manifests/generate", cancellationToken);

    /// <summary>Get Manifests</summary>
    [HttpGet("manifests")]
    public Task<IActionResult> GetManifest(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "manifests", cancellationToken);

    /// <summary>Print Manifest</summary>
    [HttpPost("manifests/print")]
    public Task<IActionResult> PrintManifest(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "manifests/print", cancellationToken);

    /// <summary>Generate Label</summary>
    [HttpPost("courier/generate/label")]
    public Task<IActionResult> GenerateLabel(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "courier/generate/label", cancellationToken);

    /// <summary>Generate Invoice</summary>
    [HttpPost("orders/print/invoice")]
    public Task<IActionResult> GenerateInvoice(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "orders/print/invoice", cancellationToken);

    /// <summary>Get Invoice</summary>
    [HttpGet("orders/print/invoice")]
    public Task<IActionResult> GetInvoice(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "orders/print/invoice", cancellationToken);

    /// <summary>Generate Label + Invoice (Combined)</summary>
    [HttpPost("courier/generate/label-invoice")]
    public Task<IActionResult> GenerateLabelInvoiceCombined(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "courier/generate/label-invoice", cancellationToken);

}
