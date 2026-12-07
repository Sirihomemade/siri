using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Crm;

[ApiController]
[Authorize(Policy = "Administrators")]
[Route("api/crm")]
public class ShmCrmController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly ILogger<ShmCrmController> _logger;

    public ShmCrmController(IStorageService storage, ILogger<ShmCrmController> logger)
    {
        _storage = storage;
        _logger = logger;
    }

    [HttpGet("checkout-pricing")]
    public async Task<ActionResult<CheckoutPricing>> GetCheckoutPricing()
    {
        var pricing = await _storage.GetCheckoutPricingAsync();
        return Ok(pricing);
    }

    [HttpPatch("checkout-pricing")]
    public async Task<ActionResult<CheckoutPricing>> UpdateCheckoutPricing([FromBody] CheckoutPricingUpdateDto request)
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

    [HttpGet("payment-overview")]
    public async Task<ActionResult<PaymentOverviewDto>> GetPaymentOverview()
    {
        var payments = await _storage.GetPaymentsAsync();
        var orders = await _storage.GetOrdersAsync();

        var overview = new PaymentOverviewDto
        {
            Counts = new PaymentOverviewCounts
            {
                Paid = payments.Count(p => p.Status == "paid"),
                Failed = payments.Count(p => p.Status == "failed" || p.FailedAttempts.Any()),
                Pending = payments.Count(p => p.Status == "pending"),
                Refunded = payments.Count(p => p.Status == "refunded")
            },
            Recent = payments.OrderByDescending(p => p.CreatedAt)
                .Take(8)
                .Select(p => new PaymentOverviewRecent
                {
                    Receipt = p.Receipt,
                    OrderId = p.OrderId,
                    Status = p.Status,
                    Total = p.Total,
                    Subtotal = p.Subtotal,
                    DeliveryFee = p.DeliveryFee,
                    GstAmount = p.GstAmount,
                    CreatedAt = p.CreatedAt,
                    FailureAttempts = p.FailedAttempts.Count
                }).ToList()
        };

        return Ok(overview);
    }

    [HttpGet("search-analytics")]
    public async Task<ActionResult<ProductSearchAnalyticsDto>> GetSearchAnalytics()
    {
        var searches = await _storage.GetProductSearchesAsync();
        var analytics = new ProductSearchAnalyticsDto
        {
            PeriodDays = 30,
            TotalSearches = searches.Count,
            UniqueBrowsers = searches.Select(s => s.VisitorHash).Distinct().Count(),
            Products = searches.GroupBy(s => s.SearchTerm)
                .Select(g => new ProductSearchAnalyticsItem
                {
                    ProductId = g.Key,
                    ProductName = g.Key,
                    Searches = g.Count(),
                    UniqueBrowsers = g.Select(s => s.VisitorHash).Distinct().Count()
                }).ToList()
        };

        return Ok(analytics);
    }
}
