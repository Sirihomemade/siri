using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using Xunit;

namespace ShmApi.Tests;

public class CheckoutQuoteCalculatorTests
{
    [Fact]
    public void PercentageCoupon_IsCappedAtOneHundredFifty()
    {
        var (request, products, pricing) = CreateCheckout(1200, "SIRISHAPPY");

        var valid = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out var quote, out _);

        Assert.True(valid);
        Assert.Equal(150m, quote.Pricing.DiscountAmount);
        Assert.Equal(1050m, quote.Pricing.Total);
    }

    [Fact]
    public void FixedCoupon_AppliesDiscountAndCalculatesTaxAndDelivery()
    {
        var (request, products, pricing) = CreateCheckout(600, "SIRISWELCOME");
        pricing.DeliveryFee = 50;
        pricing.GstRate = 18;
        pricing.TaxShipping = true;

        var valid = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out var quote, out _);

        Assert.True(valid);
        Assert.Equal(50m, quote.Pricing.DiscountAmount);
        Assert.Equal(108m, quote.Pricing.GstAmount);
        Assert.Equal(708m, quote.Pricing.Total);
    }

    [Fact]
    public void ShippingRateOverride_IsUsedUnlessFreeShippingThresholdApplies()
    {
        var (request, products, pricing) = CreateCheckout(600, "");
        pricing.DeliveryFee = 20;

        var priced = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out var quote, out _,
            deliveryFeeOverride: 42.5m);

        Assert.True(priced);
        Assert.Equal(42.5m, quote.Pricing.DeliveryFee);

        pricing.FreeShippingThreshold = 500;
        var free = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out var freeQuote, out _,
            deliveryFeeOverride: 42.5m);

        Assert.True(free);
        Assert.Equal(0m, freeQuote.Pricing.DeliveryFee);
    }

    [Fact]
    public void Coupon_IsRejectedBelowMinimumOrderValue()
    {
        var (request, products, pricing) = CreateCheckout(498, "SIRISLOVE");
        var (eligibleRequest, eligibleProducts, eligiblePricing) = CreateCheckout(499, "SIRISLOVE");

        var valid = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out _, out var error);
        var eligible = CheckoutQuoteCalculator.TryCalculate(
            eligibleRequest, eligibleProducts, eligiblePricing, Array.Empty<Payment>(), true, out var eligibleQuote, out _);

        Assert.False(valid);
        Assert.Contains("499", error);
        Assert.True(eligible);
        Assert.Equal(49.9m, eligibleQuote.Pricing.DiscountAmount);
    }

    [Fact]
    public void Coupon_IsUnavailableAfterExpiryOrPreviousPaidRedemption()
    {
        var (request, products, pricing) = CreateCheckout(600, "SIRISLOVE");
        var afterExpiry = new DateTime(2027, 1, 5, 14, 53, 57, DateTimeKind.Utc);

        var expired = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, Array.Empty<Payment>(), true, out _, out _, afterExpiry);
        var paidPayment = new Payment
        {
            CouponCode = "SIRISWELCOME",
            Status = "paid",
            Shipping = new ShippingDetails { Email = "buyer@example.com" },
        };
        var alreadyUsed = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, new[] { paidPayment }, true, out _, out _);

        var (noCouponRequest, noCouponProducts, noCouponPricing) = CreateCheckout(600, "");
        var hasQuote = CheckoutQuoteCalculator.TryCalculate(
            noCouponRequest, noCouponProducts, noCouponPricing, Array.Empty<Payment>(), true, out var expiredOffersQuote, out _, afterExpiry);

        Assert.False(expired);
        Assert.False(alreadyUsed);
        Assert.True(hasQuote);
        Assert.Empty(expiredOffersQuote.Coupons);
    }

    [Fact]
    public void AbandonedPendingCouponReservationExpiresAfterThirtyMinutes()
    {
        var (request, products, pricing) = CreateCheckout(600, "SIRISLOVE");
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        var abandonedPayment = new Payment
        {
            CouponCode = "SIRISLOVE",
            Status = "pending",
            CreatedAt = now.AddMinutes(-31),
            Shipping = new ShippingDetails { Email = "buyer@example.com" },
        };

        var valid = CheckoutQuoteCalculator.TryCalculate(
            request, products, pricing, new[] { abandonedPayment }, true, out _, out _, now);

        Assert.True(valid);
    }

    private static (CheckoutRequest Request, List<Product> Products, CheckoutPricing Pricing) CreateCheckout(
        decimal subtotal,
        string couponCode)
    {
        return (
            new CheckoutRequest
            {
                Shipping = new ShippingDetailsDto
                {
                    FirstName = "Test",
                    LastName = "Customer",
                    Email = "buyer@example.com",
                    Phone = "9876543210",
                    Address1 = "1 Test Street",
                    City = "Hyderabad",
                    State = "Telangana",
                    Country = "India",
                    Pincode = "500001",
                },
                Items = [new CheckoutItemDto { ProductId = "sweet-1", Quantity = 1 }],
                CouponCode = couponCode,
            },
            [
                new Product
                {
                    Id = "sweet-1",
                    Name = "Test sweet",
                    Price = subtotal,
                    Price500 = subtotal * 2,
                    Stock = 10,
                    Image = "/test.jpg",
                },
            ],
            new CheckoutPricing { Configured = true });
    }
}
