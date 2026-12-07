namespace ShmApi.Models;

public class Payment
{
    public string GatewayOrderId { get; set; } = string.Empty;
    public string Receipt { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CouponCode { get; set; }
    public decimal GstRate { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    public List<OrderItem> Items { get; set; } = new();
    public ShippingDetails Shipping { get; set; } = new();
    public string Status { get; set; } = "pending";
    public string? OrderId { get; set; }
    public string? PaymentId { get; set; }
    public List<FailedAttempt> FailedAttempts { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class FailedAttempt
{
    public string PaymentId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Reason { get; set; } = string.Empty;
}