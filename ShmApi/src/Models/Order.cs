namespace ShmApi.Models;

public class OrderItem
{
    public string ProductId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Size { get; set; } = "250g";
    public decimal Price { get; set; }
    public string Image { get; set; } = string.Empty;
    public int Quantity { get; set; }
}

public class TrackingEvent
{
    public string? EventId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Location { get; set; }
    public string? Description { get; set; }
    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;
}

public class Order
{
    public string Id { get; set; } = string.Empty;
    public string Customer { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public List<OrderItem> Items { get; set; } = new();
    public decimal Subtotal { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CouponCode { get; set; }
    public decimal GstRate { get; set; }
    public decimal GstAmount { get; set; }
    public decimal Total { get; set; }
    public string Status { get; set; } = "Processing";
    public string? PaymentId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ShippingDetails? Shipping { get; set; }
    public string? ShiprocketOrderId { get; set; }
    public string? ShiprocketShipmentId { get; set; }
    public string? ShiprocketChannelOrderId { get; set; }
    public string? ShiprocketStatus { get; set; }
    public int? ShiprocketCourierCompanyId { get; set; }
    public bool PickupRequested { get; set; }
    public string? ManifestUrl { get; set; }
    public string? AwbCode { get; set; }
    public string? TrackingUrl { get; set; }
    public string? CourierName { get; set; }
    public string? EstimatedDeliveryDays { get; set; }
    public DateTimeOffset? EstimatedDeliveryDate { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public List<TrackingEvent> TrackingHistory { get; set; } = new();
    public OrderReturnRequest? ReturnRequest { get; set; }
    public NotificationStatus? NotificationStatus { get; set; }
}

public class OrderReturnRequest
{
    public string Status { get; set; } = "Requested";
    public string Reason { get; set; } = string.Empty;
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public string? Resolution { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ShiprocketOrderId { get; set; }
    public string? ShiprocketShipmentId { get; set; }
    public string? ShiprocketStatus { get; set; }
    public int? CourierCompanyId { get; set; }
    public string? AwbCode { get; set; }
    public string? CourierName { get; set; }
    public string? TrackingUrl { get; set; }
    public bool PickupRequested { get; set; }
    public List<TrackingEvent> TrackingHistory { get; set; } = new();
    public string? RefundId { get; set; }
    public string? RefundStatus { get; set; }
    public ExchangeShipment? ReplacementShipment { get; set; }
}

public class ExchangeShipment
{
    public string? ShiprocketOrderId { get; set; }
    public string? ShiprocketShipmentId { get; set; }
    public string? ShiprocketStatus { get; set; }
    public int? CourierCompanyId { get; set; }
    public string? AwbCode { get; set; }
    public string? CourierName { get; set; }
    public string? TrackingUrl { get; set; }
    public bool PickupRequested { get; set; }
    public DateTime? DeliveredAtUtc { get; set; }
    public List<TrackingEvent> TrackingHistory { get; set; } = new();
}

public class ShippingDetails
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Address1 { get; set; } = string.Empty;
    public string Address2 { get; set; } = string.Empty;
    public string Landmark { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Country { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
}

public class NotificationStatus
{
    public string Shipment { get; set; } = "not_configured";
    public string? ShipmentError { get; set; }
    public NotificationEmails Emails { get; set; } = new();
    public NotificationWhatsapp Whatsapp { get; set; } = new();
}

public class NotificationEmails
{
    public string Customer { get; set; } = "not_configured";
    public string Admin { get; set; } = "not_configured";
}

public class NotificationWhatsapp
{
    public string Customer { get; set; } = "not_configured";
    public string Admin { get; set; } = "not_configured";
}