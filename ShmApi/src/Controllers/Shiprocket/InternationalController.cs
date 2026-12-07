using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketInternationalController : ShmShiprocketController
{
    public ShmShiprocketInternationalController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Track International Orders</summary>
    [HttpGet("international/orders/track")]
    public Task<IActionResult> Tracking(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "international/orders/track", cancellationToken);

    /// <summary>Submit International KYC</summary>
    [HttpPost("international/settings/international_kyc")]
    public Task<IActionResult> InternationalKYC(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/settings/international_kyc", cancellationToken);

    /// <summary>Add Bank Details</summary>
    [HttpPost("international/settings/add-bank-details")]
    public Task<IActionResult> AddBankDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/settings/add-bank-details", cancellationToken);

    /// <summary>Update International Order</summary>
    [HttpPost("international/orders/update/adhoc")]
    public Task<IActionResult> UpdateOrder(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/orders/update/adhoc", cancellationToken);

    /// <summary>Create International Forward Shipment</summary>
    [HttpPost("international/shipments/create/forward-shipment")]
    public Task<IActionResult> InternationalWrapperAPI(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/shipments/create/forward-shipment", cancellationToken);

    /// <summary>Assign Courier to International Shipment</summary>
    [HttpPost("international/courier/assign/awb")]
    public Task<IActionResult> AWBAssignment(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/courier/assign/awb", cancellationToken);

    /// <summary>Generate International Manifest</summary>
    [HttpPost("international/manifests/generate")]
    public Task<IActionResult> ManifestGeneration(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "international/manifests/generate", cancellationToken);

}
