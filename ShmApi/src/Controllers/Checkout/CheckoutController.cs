using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Checkout;

[ApiController]
[Route("api/checkout")]
public class ShmCheckoutController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly ILogger<ShmCheckoutController> _logger;

    public ShmCheckoutController(IStorageService storage, ILogger<ShmCheckoutController> logger)
    {
        _storage = storage;
        _logger = logger;
    }

    [HttpGet("pricing")]
    public async Task<ActionResult<CheckoutPricing>> GetPricing()
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        return Ok(pricing);
    }

    [HttpPost("quote")]
    public async Task<ActionResult<CheckoutQuoteResponse>> Quote([FromBody] CheckoutRequest request)
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        if (!pricing.Configured)
        {
            return StatusCode(503, new { error = "Checkout pricing has not been configured by the store. Please try again later." });
        }

        var payments = await _storage.GetPaymentsAsync();
        if (!CheckoutQuoteCalculator.TryCalculate(
                request,
                await _storage.GetProductsAsync(),
                pricing,
                payments,
                includePendingReservations: true,
                out var quote,
                out var error))
        {
            return BadRequest(new { error });
        }

        return Ok(quote);
    }

    [HttpPatch("pricing")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<CheckoutPricing>> UpdatePricing([FromBody] CheckoutPricingUpdateDto request)
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        pricing.DeliveryFee = request.DeliveryFee;
        pricing.FreeShippingThreshold = request.FreeShippingThreshold;
        pricing.GstRate = request.GstRate;
        pricing.PricesIncludeGst = request.PricesIncludeGst;
        pricing.TaxShipping = request.TaxShipping;
        pricing.Configured = true;

        await _storage.SaveCheckoutPricingAsync(pricing);
        return Ok(pricing);
    }
}
