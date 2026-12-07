using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ShmApi.Integrations.Razorpay;

namespace ShmApi.Services;

public sealed class RazorpayService(
    ShmApi.Integrations.Razorpay.IRazorpayGatewayService gateway,
    IOptions<RazorpayOptions> options) : IRazorpayService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<RazorpayOrderDto> CreateOrderAsync(
        decimal amount,
        string receipt,
        string customerEmail)
    {
        var amountPaise = ToPaise(amount);
        var payload = JsonSerializer.Serialize(new
        {
            amount = amountPaise,
            currency = "INR",
            receipt,
            notes = new { email = customerEmail }
        }, JsonOptions);

        using var response = await SendAsync(
            HttpMethod.Post,
            "v1/orders",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        using var document = await ReadSuccessAsync(response);
        var root = document.RootElement;
        return new RazorpayOrderDto
        {
            Id = RequiredString(root, "id"),
            Amount = ReadDecimal(root, "amount") / 100m,
            Currency = OptionalString(root, "currency") ?? "INR",
            Status = OptionalString(root, "status") ?? string.Empty
        };
    }

    public async Task<RazorpayPaymentDto> GetPaymentAsync(string paymentId)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            $"v1/payments/{Uri.EscapeDataString(paymentId)}");
        using var document = await ReadSuccessAsync(response);
        var root = document.RootElement;
        var error = root.TryGetProperty("error", out var errorElement)
            ? errorElement
            : default;
        return new RazorpayPaymentDto
        {
            Id = RequiredString(root, "id"),
            OrderId = OptionalString(root, "order_id") ?? string.Empty,
            Amount = ReadDecimal(root, "amount") / 100m,
            Currency = OptionalString(root, "currency") ?? "INR",
            Status = OptionalString(root, "status") ?? string.Empty,
            ErrorDescription = OptionalString(root, "error_description") ??
                OptionalString(error, "description"),
            ErrorReason = OptionalString(root, "error_reason") ??
                OptionalString(error, "reason")
        };
    }

    public Task<bool> VerifySignatureAsync(string orderId, string paymentId, string signature)
    {
        var secret = options.Value.KeySecret;
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signature))
        {
            return Task.FromResult(false);
        }

        byte[] supplied;
        try
        {
            supplied = Convert.FromHexString(signature);
        }
        catch (FormatException)
        {
            return Task.FromResult(false);
        }

        var message = Encoding.UTF8.GetBytes($"{orderId}|{paymentId}");
        var key = Encoding.UTF8.GetBytes(secret);
        var expected = HMACSHA256.HashData(key, message);
        return Task.FromResult(supplied.Length == expected.Length &&
            CryptographicOperations.FixedTimeEquals(supplied, expected));
    }

    public async Task<RazorpayRefundDto> RefundPaymentAsync(
        string paymentId,
        decimal amount,
        string reason)
    {
        var payload = JsonSerializer.Serialize(new
        {
            amount = ToPaise(amount),
            notes = new { reason }
        }, JsonOptions);
        using var response = await SendAsync(
            HttpMethod.Post,
            $"v1/payments/{Uri.EscapeDataString(paymentId)}/refund",
            new StringContent(payload, Encoding.UTF8, "application/json"));
        using var document = await ReadSuccessAsync(response);
        var root = document.RootElement;
        return new RazorpayRefundDto
        {
            Id = RequiredString(root, "id"),
            PaymentId = OptionalString(root, "payment_id") ?? paymentId,
            Amount = ReadDecimal(root, "amount") / 100m,
            Status = OptionalString(root, "status") ?? string.Empty
        };
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string route,
        HttpContent? content = null) =>
        await gateway.SendAsync(method, route, string.Empty, content, null, CancellationToken.None);

    private static async Task<JsonDocument> ReadSuccessAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            throw new RazorpayGatewayException(
                (int)response.StatusCode,
                $"Razorpay returned HTTP {(int)response.StatusCode}.");
        }

        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new RazorpayGatewayException(
                StatusCodes.Status502BadGateway,
                "Razorpay returned an invalid JSON response.");
        }
    }

    private static long ToPaise(decimal amount)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Amount must be positive and have at most two decimal places.");
        }

        return checked((long)(amount * 100m));
    }

    private static string RequiredString(JsonElement element, string property) =>
        OptionalString(element, property) is { Length: > 0 } value
            ? value
            : throw new RazorpayGatewayException(
                StatusCodes.Status502BadGateway,
                $"Razorpay response did not contain '{property}'.");

    private static string? OptionalString(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static decimal ReadDecimal(JsonElement element, string property)
    {
        if (element.ValueKind == JsonValueKind.Object &&
            element.TryGetProperty(property, out var value) &&
            value.TryGetDecimal(out var number))
        {
            return number;
        }

        throw new RazorpayGatewayException(
            StatusCodes.Status502BadGateway,
            $"Razorpay response did not contain a valid '{property}'.");
    }
}
