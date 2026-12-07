namespace ShmApi.Services;

public interface IRazorpayService
{
    Task<RazorpayOrderDto> CreateOrderAsync(decimal amount, string receipt, string customerEmail);
    Task<RazorpayPaymentDto> GetPaymentAsync(string paymentId);
    Task<bool> VerifySignatureAsync(string orderId, string paymentId, string signature);
    Task<RazorpayRefundDto> RefundPaymentAsync(string paymentId, decimal amount, string reason);
}

public class RazorpayOrderDto
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Status { get; set; } = string.Empty;
}

public class RazorpayPaymentDto
{
    public string Id { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "INR";
    public string Status { get; set; } = string.Empty;
    public string? ErrorDescription { get; set; }
    public string? ErrorReason { get; set; }
}

public class RazorpayRefundDto
{
    public string Id { get; set; } = string.Empty;
    public string PaymentId { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}