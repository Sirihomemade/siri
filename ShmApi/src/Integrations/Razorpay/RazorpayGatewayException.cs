namespace ShmApi.Integrations.Razorpay;

public sealed class RazorpayGatewayException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
