using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using ShiprocketException = ShmApi.Integrations.Shiprocket.ShiprocketApiException;

namespace ShmApi.Controllers.Checkout;

[ApiController]
[Route("api/checkout")]
public class ShmCheckoutController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly ICheckoutShippingService _shipping;
    private readonly ILogger<ShmCheckoutController> _logger;

    public ShmCheckoutController(
        IStorageService storage,
        ICheckoutShippingService shipping,
        ILogger<ShmCheckoutController> logger)
    {
        _storage = storage;
        _shipping = shipping;
        _logger = logger;
    }

    [HttpGet("pricing")]
    public async Task<ActionResult<CheckoutPricing>> GetPricing()
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        return Ok(pricing);
    }

    /// <summary>Checks destination serviceability and selects the best available checkout courier.</summary>
    [HttpPost("quote")]
    [ProducesResponseType<CheckoutQuoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(StatusCodes.Status502BadGateway)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    public async Task<ActionResult<CheckoutQuoteResponse>> Quote(
        [FromBody] CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        if (!pricing.Configured)
        {
            return StatusCode(503, new { error = "Checkout pricing has not been configured by the store. Please try again later." });
        }

        var payments = await _storage.GetPaymentsAsync();
        var products = await _storage.GetProductsAsync();
        if (!CheckoutQuoteCalculator.TryCalculate(
                request,
                products,
                pricing,
                payments,
                includePendingReservations: true,
                out var quote,
                out var error))
        {
            return BadRequest(new { error });
        }

        if (string.Equals(request.Shipping.Country, "India", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Shipping.Country, "IN", StringComparison.OrdinalIgnoreCase))
        {
            if (!ShiprocketCheckoutShippingService.IsValidIndianPincode(request.Shipping.Pincode))
            {
                return BadRequest(new { error = "Enter a valid 6-digit Indian PIN code." });
            }
        }

        try
        {
            var shippingSettings = await _storage.GetStoreShippingSettingsAsync();
            var rate = await _shipping.GetCheapestRateAsync(
                shippingSettings.PickupPincode,
                request.Shipping.Country,
                request.Shipping.Pincode,
                quote.Pricing.Subtotal,
                request.Items,
                shippingSettings,
                cancellationToken);
            if (rate is null)
            {
                return UnprocessableEntity(new
                {
                    error = "Sorry! Delivery service is currently unavailable for this PIN code. Please enter another delivery address."
                });
            }

            if (!CheckoutQuoteCalculator.TryCalculate(
                    request,
                    products,
                    pricing,
                    payments,
                    includePendingReservations: true,
                    out var ratedQuote,
                    out error,
                    deliveryFeeOverride: rate.Amount))
            {
                return BadRequest(new { error });
            }

            ratedQuote.ShippingOption = new CheckoutShippingOptionDto(
                rate.CourierName,
                rate.CourierCompanyId,
                rate.Amount,
                rate.EstimatedDeliveryDays,
                rate.EstimatedDeliveryDate);
            return Ok(ratedQuote);
        }
        catch (ShiprocketException exception)
        {
            _logger.LogWarning(exception, "Could not calculate checkout shipping for pincode {Pincode}.", request.Shipping.Pincode);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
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
