using System.ComponentModel.DataAnnotations;

namespace ShmApi.Dtos;

public class CheckoutRequest
{
    [Required]
    public ShippingDetailsDto Shipping { get; set; } = new();

    [Required, MinLength(1), MaxLength(50)]
    public List<CheckoutItemDto> Items { get; set; } = new();

    [MaxLength(32)]
    public string? CouponCode { get; set; }

    [Range(1, int.MaxValue)]
    public int? ExpectedShippingCourierCompanyId { get; set; }

    [Range(typeof(decimal), "0", "99999999")]
    public decimal? ExpectedShippingAmount { get; set; }

    [Range(typeof(decimal), "0", "99999999")]
    public decimal? ExpectedDeliveryFee { get; set; }
}

public class CheckoutItemDto
{
    [Required, StringLength(100)]
    public string ProductId { get; set; } = string.Empty;

    [Required, StringLength(10)]
    public string Size { get; set; } = "250g";

    [Range(1, 99)]
    public int Quantity { get; set; }
}

public class ShippingDetailsDto
{
    [Required, StringLength(80)]
    public string FirstName { get; set; } = string.Empty;

    [Required, StringLength(80)]
    public string LastName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = string.Empty;

    [Required, Phone, StringLength(24)]
    public string Phone { get; set; } = string.Empty;

    [Required, StringLength(200)]
    public string Address1 { get; set; } = string.Empty;

    [StringLength(200)]
    public string Address2 { get; set; } = string.Empty;

    [StringLength(120)]
    public string Landmark { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string City { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string State { get; set; } = string.Empty;

    [Required, StringLength(80)]
    public string Country { get; set; } = string.Empty;

    [Required, StringLength(12, MinimumLength = 3)]
    public string Pincode { get; set; } = string.Empty;
}

public class RazorpayOrderResponse
{
    public string KeyId { get; set; } = string.Empty;
    public string RazorpayOrderId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Name { get; set; } = "Siri's Home Foods";
    public string Description { get; set; } = "Secure checkout";
    public CheckoutPricingDto Pricing { get; set; } = new();
}

public class CheckoutPricingDto
{
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CouponCode { get; set; }
    public decimal GstRate { get; set; }
    public decimal GstAmount { get; set; }
    public bool PricesIncludeGst { get; set; }
    public decimal Total { get; set; }
}

public class CheckoutQuoteItemDto
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
    public string Size { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal { get; set; }
}

public class CouponOfferDto
{
    public string Code { get; set; } = string.Empty;
    public string DiscountType { get; set; } = string.Empty;
    public decimal DiscountValue { get; set; }
    public decimal MinimumOrder { get; set; }
    public decimal MaximumDiscount { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public class CheckoutQuoteResponse
{
    public List<CheckoutQuoteItemDto> Items { get; set; } = new();
    public List<CouponOfferDto> Coupons { get; set; } = new();
    public CheckoutPricingDto Pricing { get; set; } = new();
    public CheckoutShippingOptionDto? ShippingOption { get; set; }
}

/// <summary>Backend-selected courier option available for a checkout destination.</summary>
public sealed record CheckoutShippingOptionDto(
    string CourierName,
    int CourierCompanyId,
    decimal Amount,
    string? EstimatedDeliveryDays,
    DateTimeOffset? EstimatedDeliveryDate = null);

public class PaymentVerifyRequest
{
    public string RazorpayOrderId { get; set; } = string.Empty;
    public string RazorpayPaymentId { get; set; } = string.Empty;
    public string RazorpaySignature { get; set; } = string.Empty;
}

public class PaymentFailureRequest
{
    public string RazorpayOrderId { get; set; } = string.Empty;
    public string RazorpayPaymentId { get; set; } = string.Empty;
}

public class RegisterRequest
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
    public string? AdminSetupKey { get; set; }
}

public class LoginRequest
{
    public string? Username { get; set; }
    public string? Email { get; set; }
    public string Password { get; set; } = string.Empty;
    public string? AdminSetupKey { get; set; }
}

public class ForgotPasswordRequest
{
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    public string Token { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class AuthResponse
{
    public CustomerDto Customer { get; set; } = new();
    public string Token { get; set; } = string.Empty;
}

public class CustomerDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Username { get; set; }
    public string Email { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string Role { get; set; } = "customer";
    public DateTime CreatedAt { get; set; }
}

public class ProductDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal Price500 { get; set; }
    public decimal? CompareAt { get; set; }
    public string Image { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Stock { get; set; }
    public int Rating { get; set; } = 5;
    public string Badge { get; set; } = string.Empty;
}

public class OrderDto
{
    public string Id { get; set; } = string.Empty;
    public string Customer { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public List<OrderItemDto> Items { get; set; } = new();
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CouponCode { get; set; }
    public decimal GstRate { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "Processing";
    public string? PaymentId { get; set; }
    public DateTime CreatedAt { get; set; }
    public ShippingDetailsDto? Shipping { get; set; }
    public string? ShiprocketOrderId { get; set; }
    public string? ShiprocketShipmentId { get; set; }
    public string? ShiprocketChannelOrderId { get; set; }
    public string? ShiprocketStatus { get; set; }
    public bool PickupRequested { get; set; }
    public string? ManifestUrl { get; set; }
    public string? AwbCode { get; set; }
    public string? TrackingUrl { get; set; }
    public string? CourierName { get; set; }
    public List<TrackingEventDto> TrackingHistory { get; set; } = new();
}

public class OrderItemDto
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Size { get; set; } = "250g";
    public decimal Price { get; set; }
    public string Image { get; set; } = string.Empty;
    public int Quantity { get; set; }
}

public class TrackingEventDto
{
    public string? EventId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Description { get; set; }
    public DateTime OccurredAt { get; set; }
}

public class CheckoutPricingUpdateDto
{
    public decimal DeliveryFee { get; set; }
    public decimal FreeShippingThreshold { get; set; }
    public decimal GstRate { get; set; }
    public bool PricesIncludeGst { get; set; }
    public bool TaxShipping { get; set; }
}

public class PaymentOverviewDto
{
    public PaymentOverviewCounts Counts { get; set; } = new();
    public List<PaymentOverviewRecent> Recent { get; set; } = new();
}

public class PaymentOverviewCounts
{
    public int Paid { get; set; }
    public int Failed { get; set; }
    public int Pending { get; set; }
    public int Refunded { get; set; }
}

public class PaymentOverviewRecent
{
    public string Receipt { get; set; } = string.Empty;
    public string? OrderId { get; set; }
    public string Status { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public decimal? Subtotal { get; set; }
    public decimal? DeliveryFee { get; set; }
    public decimal? GstAmount { get; set; }
    public DateTime CreatedAt { get; set; }
    public int FailureAttempts { get; set; }
}

public class UpdateOrderStatusDto
{
    public string Status { get; set; } = string.Empty;
    public string? Address { get; set; }
}

public class ProductSearchAnalyticsDto
{
    public int PeriodDays { get; set; }
    public int TotalSearches { get; set; }
    public int UniqueBrowsers { get; set; }
    public List<ProductSearchAnalyticsItem> Products { get; set; } = new();
}

public class ProductSearchAnalyticsItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int Searches { get; set; }
    public int UniqueBrowsers { get; set; }
}

public class BootstrapAdminRequest
{
    public string? BootstrapKey { get; set; }
    public string? Email { get; set; }
    public string? Username { get; set; }
    public string? Name { get; set; }
    public string Password { get; set; } = string.Empty;
    public string ConfirmPassword { get; set; } = string.Empty;
}

public class UpdateAdminUsernameRequest
{
    public string Username { get; set; } = string.Empty;
}