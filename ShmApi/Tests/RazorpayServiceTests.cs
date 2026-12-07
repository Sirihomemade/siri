using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using ShmApi.Integrations.Razorpay;
using Xunit;

namespace ShmApi.Tests;

public sealed class RazorpayServiceTests
{
    [Fact]
    public async Task CreateOrderSendsPaiseAndMapsResponse()
    {
        var gateway = new FakeRazorpayGateway("""
            {"id":"order_123","amount":12550,"currency":"INR","status":"created"}
            """);
        var service = CreateService(gateway);

        var order = await service.CreateOrderAsync(125.50m, "receipt-1", "buyer@example.com");

        Assert.Equal(HttpMethod.Post, gateway.Method);
        Assert.Equal("v1/orders", gateway.Route);
        Assert.Contains("\"amount\":12550", gateway.RequestBody);
        Assert.Contains("\"currency\":\"INR\"", gateway.RequestBody);
        Assert.Equal("order_123", order.Id);
        Assert.Equal(125.50m, order.Amount);
        Assert.Equal("INR", order.Currency);
    }

    [Fact]
    public async Task GetPaymentMapsCapturedAmountAndFailureDetails()
    {
        var gateway = new FakeRazorpayGateway("""
            {"id":"pay_123","order_id":"order_123","amount":12550,"currency":"INR","status":"failed","error_description":"Bank declined","error_reason":"declined_by_bank"}
            """);
        var service = CreateService(gateway);

        var payment = await service.GetPaymentAsync("pay_123");

        Assert.Equal(HttpMethod.Get, gateway.Method);
        Assert.Equal("v1/payments/pay_123", gateway.Route);
        Assert.Equal(125.50m, payment.Amount);
        Assert.Equal("order_123", payment.OrderId);
        Assert.Equal("failed", payment.Status);
        Assert.Equal("Bank declined", payment.ErrorDescription);
        Assert.Equal("declined_by_bank", payment.ErrorReason);
    }

    [Fact]
    public async Task VerifySignatureUsesConstantTimeCompatibleHmacValue()
    {
        const string secret = "test-secret";
        var service = CreateService(new FakeRazorpayGateway("{}"), secret);
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes("order_123|pay_123"))).ToLowerInvariant();

        Assert.True(await service.VerifySignatureAsync("order_123", "pay_123", signature));
        Assert.False(await service.VerifySignatureAsync("order_123", "pay_123", "invalid"));
    }

    [Fact]
    public async Task RefundSendsPaiseAndMapsResponse()
    {
        var gateway = new FakeRazorpayGateway("""
            {"id":"rfnd_123","payment_id":"pay_123","amount":10000,"status":"processed"}
            """);
        var service = CreateService(gateway);

        var refund = await service.RefundPaymentAsync("pay_123", 100m, "inventory unavailable");

        Assert.Equal(HttpMethod.Post, gateway.Method);
        Assert.Equal("v1/payments/pay_123/refund", gateway.Route);
        Assert.Contains("\"amount\":10000", gateway.RequestBody);
        Assert.Equal("rfnd_123", refund.Id);
        Assert.Equal("pay_123", refund.PaymentId);
        Assert.Equal(100m, refund.Amount);
        Assert.Equal("processed", refund.Status);
    }

    private static ShmApi.Services.RazorpayService CreateService(
        FakeRazorpayGateway gateway,
        string secret = "test-secret") =>
        new(gateway, Options.Create(new RazorpayOptions { KeySecret = secret }));

    private sealed class FakeRazorpayGateway(string responseBody)
        : ShmApi.Integrations.Razorpay.IRazorpayGatewayService
    {
        public HttpMethod? Method { get; private set; }
        public string? Route { get; private set; }
        public string? RequestBody { get; private set; }

        public async Task<HttpResponseMessage> SendAsync(
            HttpMethod method,
            string route,
            string query,
            HttpContent? content,
            string? deviceMode,
            CancellationToken cancellationToken)
        {
            Method = method;
            Route = route;
            RequestBody = content is null ? null : await content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
