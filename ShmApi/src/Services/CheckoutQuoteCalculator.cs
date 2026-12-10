using ShmApi.Dtos;
using ShmApi.Models;

namespace ShmApi.Services;

public static class CheckoutQuoteCalculator
{
    private const decimal MinimumOrder = 499m;
    private const decimal MaximumDiscount = 150m;
    private static readonly DateTime CampaignExpiresAtUtc = new(2027, 1, 5, 14, 53, 56, DateTimeKind.Utc);
    private static readonly (string Code, string Type, decimal Value)[] CouponRules =
    [
        ("SIRISLOVE", "Percentage", 10m),
        ("SIRISWELCOME", "Fixed", 50m),
        ("SIRISHAPPY", "Percentage", 15m),
        ("SIRISDEAL", "Fixed", 100m),
        ("SIRISBLISS", "Percentage", 20m),
    ];

    public static List<CouponOfferDto> GetOffers(DateTime? nowUtc = null)
    {
        if ((nowUtc ?? DateTime.UtcNow).ToUniversalTime() > CampaignExpiresAtUtc)
        {
            return [];
        }

        return CouponRules.Select(rule => new CouponOfferDto
        {
            Code = rule.Code,
            DiscountType = rule.Type,
            DiscountValue = rule.Value,
            MinimumOrder = MinimumOrder,
            MaximumDiscount = MaximumDiscount,
            ExpiresAtUtc = CampaignExpiresAtUtc,
        }).ToList();
    }

    public static bool TryCalculate(
        CheckoutRequest request,
        IReadOnlyCollection<Product> products,
        CheckoutPricing settings,
        IReadOnlyCollection<Payment> payments,
        bool includePendingReservations,
        out CheckoutQuoteResponse quote,
        out string error,
        DateTime? nowUtc = null,
        decimal? deliveryFeeOverride = null)
    {
        quote = new CheckoutQuoteResponse();
        error = string.Empty;
        var now = (nowUtc ?? DateTime.UtcNow).ToUniversalTime();

        if (request is null ||
            request.Shipping is null ||
            string.IsNullOrWhiteSpace(request.Shipping.FirstName) ||
            string.IsNullOrWhiteSpace(request.Shipping.LastName) ||
            string.IsNullOrWhiteSpace(request.Shipping.Email) ||
            string.IsNullOrWhiteSpace(request.Shipping.Phone) ||
            string.IsNullOrWhiteSpace(request.Shipping.Address1) ||
            string.IsNullOrWhiteSpace(request.Shipping.City) ||
            string.IsNullOrWhiteSpace(request.Shipping.State) ||
            string.IsNullOrWhiteSpace(request.Shipping.Country) ||
            string.IsNullOrWhiteSpace(request.Shipping.Pincode))
        {
            error = "Enter complete, valid shipping details.";
            return false;
        }

        if (request.Items is null || request.Items.Count == 0 || request.Items.Count > 50 ||
            request.Items.Any(item => item is null || string.IsNullOrWhiteSpace(item.ProductId) ||
                item.Quantity < 1 || item.Quantity > 99 ||
                (item.Size != "250g" && item.Size != "500g")))
        {
            error = "Add between 1 and 50 valid products to your order.";
            return false;
        }

        if (settings.GstRate < 0 || settings.GstRate > 100 ||
            settings.DeliveryFee < 0 || settings.FreeShippingThreshold < 0)
        {
            error = "Store checkout pricing settings are invalid. Please contact the store.";
            return false;
        }

        var productById = products.ToDictionary(product => product.Id, StringComparer.Ordinal);
        var quantitiesByProduct = request.Items
            .GroupBy(item => item.ProductId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Quantity), StringComparer.Ordinal);
        var quoteItems = new List<CheckoutQuoteItemDto>(request.Items.Count);
        decimal subtotal = 0;

        foreach (var item in request.Items)
        {
            if (!productById.TryGetValue(item.ProductId, out var product) ||
                !quantitiesByProduct.TryGetValue(product.Id, out var requestedQuantity) ||
                requestedQuantity > product.Stock)
            {
                error = "One or more products are unavailable or have insufficient stock.";
                return false;
            }

            var unitPrice = item.Size == "500g" ? product.Price500 : product.Price;
            if (unitPrice < 0)
            {
                error = "One or more products have invalid pricing.";
                return false;
            }
            var lineTotal = unitPrice * item.Quantity;
            subtotal += lineTotal;
            quoteItems.Add(new CheckoutQuoteItemDto
            {
                ProductId = product.Id,
                Name = product.Name,
                Image = product.Image,
                Size = item.Size,
                Quantity = item.Quantity,
                UnitPrice = unitPrice,
                LineTotal = lineTotal,
            });
        }

        var couponCode = request.CouponCode?.Trim().ToUpperInvariant();
        var discount = 0m;
        if (!string.IsNullOrEmpty(couponCode))
        {
            var rule = CouponRules.FirstOrDefault(item => item.Code == couponCode);
            if (rule == default)
            {
                error = "That coupon code is not valid.";
                return false;
            }

            if (now > CampaignExpiresAtUtc)
            {
                error = "This coupon offer has expired.";
                return false;
            }

            if (subtotal < MinimumOrder)
            {
                error = $"Coupons apply to product totals of {MinimumOrder:C0} or more.";
                return false;
            }

            var email = request.Shipping.Email.Trim();
            var hasUsedCoupon = payments.Any(payment =>
                string.Equals(payment.Shipping?.Email, email, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(payment.CouponCode) &&
                (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase) ||
                 includePendingReservations &&
                 string.Equals(payment.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                 payment.CreatedAt >= now.AddMinutes(-30) &&
                 payment.CreatedAt <= now));
            if (hasUsedCoupon)
            {
                error = "A coupon has already been used or is reserved for this customer.";
                return false;
            }

            var rawDiscount = rule.Type == "Percentage"
                ? subtotal * rule.Value / 100m
                : rule.Value;
            discount = Math.Round(Math.Min(rawDiscount, MaximumDiscount), 2, MidpointRounding.AwayFromZero);
        }

        var baseDeliveryFee = deliveryFeeOverride ?? settings.DeliveryFee;
        if (baseDeliveryFee < 0)
        {
            error = "Shipping rates are invalid. Please try again.";
            return false;
        }

        var deliveryFee = settings.FreeShippingThreshold > 0 && subtotal >= settings.FreeShippingThreshold
            ? 0
            : baseDeliveryFee;
        var discountedSubtotal = subtotal - discount;
        var itemGst = settings.PricesIncludeGst
            ? Math.Round(discountedSubtotal * settings.GstRate / (100 + settings.GstRate), 2, MidpointRounding.AwayFromZero)
            : Math.Round(discountedSubtotal * settings.GstRate / 100, 2, MidpointRounding.AwayFromZero);
        var deliveryGst = settings.TaxShipping
            ? Math.Round(deliveryFee * settings.GstRate / 100, 2, MidpointRounding.AwayFromZero)
            : 0;
        var gstAmount = Math.Round(itemGst + deliveryGst, 2, MidpointRounding.AwayFromZero);
        var total = Math.Round(
            discountedSubtotal + deliveryFee + (settings.PricesIncludeGst ? deliveryGst : gstAmount),
            2,
            MidpointRounding.AwayFromZero);

        quote = new CheckoutQuoteResponse
        {
            Items = quoteItems,
            Coupons = GetOffers(now),
            Pricing = new CheckoutPricingDto
            {
                Subtotal = subtotal,
                DeliveryFee = deliveryFee,
                DiscountAmount = discount,
                CouponCode = string.IsNullOrEmpty(couponCode) ? null : couponCode,
                GstRate = settings.GstRate,
                GstAmount = gstAmount,
                PricesIncludeGst = settings.PricesIncludeGst,
                Total = total,
            },
        };
        return true;
    }
}
