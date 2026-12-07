using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Payments;

[ApiController]
[Route("api/payments/razorpay")]
public class ShmPaymentsController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly IRazorpayService _razorpay;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ShmPaymentsController> _logger;
    private static readonly ConcurrentDictionary<string, byte> _paymentVerifications = new();
    private static readonly SemaphoreSlim CouponOrderLock = new(1, 1);

    public ShmPaymentsController(IStorageService storage, IRazorpayService razorpay, IConfiguration configuration, ILogger<ShmPaymentsController> logger)
    {
        _storage = storage;
        _razorpay = razorpay;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("orders")]
    public async Task<ActionResult> CreateOrder([FromBody] CheckoutRequest request)
    {
        if (request is null || request.Shipping is null)
        {
            return BadRequest(new { error = "Enter complete, valid shipping details." });
        }

        var shipping = request.Shipping;
        var keyId = FirstConfigured(_configuration["RAZORPAY_KEY_ID"], _configuration["Razorpay:KeyId"]);
        var keySecret = FirstConfigured(
            _configuration["RAZORPAY_KEY_SECRET"],
            _configuration["Razorpay:KeySecret"]);
        if (string.IsNullOrEmpty(keyId) || string.IsNullOrEmpty(keySecret))
        {
            return StatusCode(503, new { error = "Razorpay is not configured. Add RAZORPAY_KEY_ID and RAZORPAY_KEY_SECRET to the API environment." });
        }

        var pricing = await _storage.GetCheckoutPricingAsync();
        if (!pricing.Configured)
        {
            return StatusCode(503, new { error = "Checkout pricing has not been configured by the store. Please try again later." });
        }

        SemaphoreSlim? couponLock = null;
        if (!string.IsNullOrWhiteSpace(request.CouponCode))
        {
            var email = shipping.Email.Trim();
            if (string.IsNullOrWhiteSpace(email))
            {
                return BadRequest(new { error = "Enter a valid email address to apply a coupon." });
            }

            couponLock = CouponOrderLock;
            await couponLock.WaitAsync();
        }

        try
        {
            var payments = await _storage.GetPaymentsAsync();
            if (!CheckoutQuoteCalculator.TryCalculate(
                    request,
                    await _storage.GetProductsAsync(),
                    pricing,
                    payments,
                    includePendingReservations: true,
                    out var quote,
                    out var error))
            {
                return BadRequest(new { error });
            }

            var amountInPaise = (long)(quote.Pricing.Total * 100);
            if (amountInPaise < 100)
            {
                return BadRequest(new { error = "The order total is invalid or below the payment minimum." });
            }

            var receipt = $"SHM-{Guid.NewGuid().ToString("N").Substring(0, 24).ToUpper()}";
            var razorpayOrder = await _razorpay.CreateOrderAsync(quote.Pricing.Total, receipt, shipping.Email);
            var payment = new Models.Payment
            {
                GatewayOrderId = razorpayOrder.Id,
                Receipt = receipt,
                Subtotal = quote.Pricing.Subtotal,
                DeliveryFee = quote.Pricing.DeliveryFee,
                DiscountAmount = quote.Pricing.DiscountAmount,
                CouponCode = quote.Pricing.CouponCode,
                GstRate = quote.Pricing.GstRate,
                GstAmount = quote.Pricing.GstAmount,
                Total = quote.Pricing.Total,
                Items = quote.Items.Select(item => new Models.OrderItem
                {
                    ProductId = item.ProductId,
                    Name = item.Name,
                    Size = item.Size,
                    Price = item.UnitPrice,
                    Image = item.Image,
                    Quantity = item.Quantity
                }).ToList(),
                Shipping = new Models.ShippingDetails
                {
                    FirstName = shipping.FirstName,
                    LastName = shipping.LastName,
                    Email = shipping.Email,
                    Phone = shipping.Phone,
                    Address1 = shipping.Address1,
                    Address2 = shipping.Address2,
                    Landmark = shipping.Landmark,
                    City = shipping.City,
                    State = shipping.State,
                    Country = shipping.Country,
                    Pincode = shipping.Pincode
                },
                Status = "pending",
                FailedAttempts = new(),
                CreatedAt = DateTime.UtcNow
            };

            var cutoffPending = DateTime.UtcNow.AddDays(-7);
            var cutoffOther = DateTime.UtcNow.AddDays(-30);
            payments = payments.Where(p =>
            {
                var cutoff = p.Status == "pending" ? cutoffPending : cutoffOther;
                return DateTime.Parse(p.CreatedAt.ToString("o")) > cutoff;
            }).ToList();
            payments.Add(payment);
            await _storage.SavePaymentsAsync(payments);

            return StatusCode(201, new
            {
                keyId,
                razorpayOrderId = razorpayOrder.Id,
                amount = amountInPaise,
                currency = "INR",
                name = "Siri's Home Foods",
                description = "Secure checkout",
                pricing = quote.Pricing
            });
        }
        finally
        {
            couponLock?.Release();
        }
    }

    [HttpPost("verify")]
    public async Task<ActionResult> VerifyPayment([FromBody] Dtos.PaymentVerifyRequest request)
    {
        if (string.IsNullOrEmpty(request.RazorpayOrderId) ||
            string.IsNullOrEmpty(request.RazorpayPaymentId) ||
            string.IsNullOrEmpty(request.RazorpaySignature))
        {
            return BadRequest(new { error = "Payment verification details are incomplete." });
        }

        var secret = FirstConfigured(
            _configuration["RAZORPAY_KEY_SECRET"],
            _configuration["Razorpay:KeySecret"]);
        if (string.IsNullOrEmpty(secret))
        {
            return StatusCode(503, new { error = "Razorpay is not configured on the API." });
        }

        var isValid = await _razorpay.VerifySignatureAsync(request.RazorpayOrderId, request.RazorpayPaymentId, request.RazorpaySignature);
        if (!isValid)
        {
            return BadRequest(new { error = "Payment signature is invalid." });
        }

        var payments = await _storage.GetPaymentsAsync();
        var payment = payments.FirstOrDefault(p => p.GatewayOrderId == request.RazorpayOrderId);
        if (payment == null)
        {
            return NotFound(new { error = "Payment session not found or expired. Please start checkout again." });
        }

        if (payment.Status == "paid")
        {
            var existingOrder = (await _storage.GetOrdersAsync()).FirstOrDefault(o => o.Id == payment.OrderId);
            if (existingOrder != null && payment.PaymentId == request.RazorpayPaymentId)
            {
                return Ok(existingOrder);
            }
        }

        if (payment.Status != "pending")
        {
            return Conflict(new { error = "This payment session is no longer available." });
        }

        if (!_paymentVerifications.TryAdd(payment.GatewayOrderId, 0))
        {
            return Conflict(new { error = "This payment is already being verified." });
        }
        SemaphoreSlim? couponLock = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(payment.CouponCode))
            {
                couponLock = CouponOrderLock;
                await couponLock.WaitAsync();
                payments = await _storage.GetPaymentsAsync();
                var latestPayment = payments.FirstOrDefault(p => p.GatewayOrderId == request.RazorpayOrderId);
                if (latestPayment == null)
                {
                    return NotFound(new { error = "Payment session not found or expired. Please start checkout again." });
                }

                payment = latestPayment;
                if (payment.Status == "paid")
                {
                    var completedOrder = (await _storage.GetOrdersAsync()).FirstOrDefault(o => o.Id == payment.OrderId);
                    if (completedOrder != null && payment.PaymentId == request.RazorpayPaymentId)
                    {
                        return Ok(completedOrder);
                    }
                }

                if (payment.Status != "pending")
                {
                    return Conflict(new { error = "This payment session is no longer available." });
                }
            }

            var capturedPayment = await _razorpay.GetPaymentAsync(request.RazorpayPaymentId);

            if (capturedPayment.OrderId != payment.GatewayOrderId ||
                capturedPayment.Amount != Math.Round(payment.Total * 100) / 100 ||
                capturedPayment.Currency != "INR" ||
                capturedPayment.Status != "captured")
            {
                return Conflict(new { error = "Razorpay has not confirmed this payment as captured." });
            }

            var couponAlreadyRedeemed = !string.IsNullOrWhiteSpace(payment.CouponCode) &&
                payments.Any(existing =>
                    existing.GatewayOrderId != payment.GatewayOrderId &&
                    string.Equals(existing.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(existing.CouponCode) &&
                    string.Equals(existing.Shipping?.Email?.Trim(), payment.Shipping.Email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (couponAlreadyRedeemed)
            {
                try
                {
                    await _razorpay.RefundPaymentAsync(request.RazorpayPaymentId, payment.Total, "Coupon already redeemed");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Could not refund a duplicate coupon redemption for order {OrderId}.", payment.GatewayOrderId);
                    return StatusCode(502, new { error = "This coupon was already redeemed, but the duplicate payment could not be refunded automatically. Contact store support." });
                }

                payment.Status = "refunded";
                payment.PaymentId = request.RazorpayPaymentId;
                await _storage.SavePaymentsAsync(payments);
                return Conflict(new { error = "This coupon was already used for this customer. The duplicate payment has been refunded." });
            }

            // Check stock
            var products = await _storage.GetProductsAsync();
            var stockAvailable = payment.Items.All(item =>
            {
                var product = products.FirstOrDefault(p => p.Id == item.ProductId);
                return product != null && product.Stock >= item.Quantity;
            });

            if (!stockAvailable)
            {
                // Refund
                try
                {
                    await _razorpay.RefundPaymentAsync(request.RazorpayPaymentId, payment.Total, "Inventory unavailable");
                }
                catch
                {
                    return StatusCode(502, new { error = "Inventory changed after payment; an automatic refund could not be confirmed. Contact store support." });
                }

                payment.Status = "refunded";
                payment.PaymentId = request.RazorpayPaymentId;
                await _storage.SavePaymentsAsync(payments);
                return Conflict(new { error = "The order could not be fulfilled because stock changed. A refund has been requested." });
            }

            // Create order
            var order = new Models.Order
            {
                Id = $"SHM-{Guid.NewGuid().ToString("N").Substring(0, 12).ToUpper()}",
                Customer = $"{payment.Shipping.FirstName} {payment.Shipping.LastName}".Trim(),
                Email = payment.Shipping.Email,
                Address = FormatShippingAddress(payment.Shipping),
                Shipping = payment.Shipping,
                Items = payment.Items,
                Subtotal = payment.Subtotal,
                DeliveryFee = payment.DeliveryFee,
                DiscountAmount = payment.DiscountAmount,
                CouponCode = payment.CouponCode,
                GstRate = payment.GstRate,
                GstAmount = payment.GstAmount,
                Total = payment.Total,
                Status = "Processing",
                PaymentId = request.RazorpayPaymentId,
                CreatedAt = DateTime.UtcNow,
                TrackingHistory = new List<Models.TrackingEvent>
                {
                    new()
                    {
                        Status = "Order confirmed",
                        Location = "",
                        Description = "Payment verified and order placed.",
                        OccurredAt = DateTime.UtcNow
                    }
                }
            };

            // Deduct stock
            foreach (var item in payment.Items)
            {
                var product = products.FirstOrDefault(p => p.Id == item.ProductId);
                if (product != null) product.Stock -= item.Quantity;
            }
            await _storage.SaveProductsAsync(products);

            var orders = await _storage.GetOrdersAsync();
            orders.Insert(0, order);
            await _storage.SaveOrdersAsync(orders);

            payment.Status = "paid";
            payment.PaymentId = request.RazorpayPaymentId;
            payment.OrderId = order.Id;
            await _storage.SavePaymentsAsync(payments);

            return StatusCode(201, new { order, notificationStatus = new { } });
        }
        finally
        {
            _paymentVerifications.TryRemove(payment.GatewayOrderId, out _);
            couponLock?.Release();
        }
    }

    [HttpPost("failure")]
    public async Task<ActionResult> RecordFailure([FromBody] Dtos.PaymentFailureRequest request)
    {
        if (string.IsNullOrEmpty(request.RazorpayOrderId) || string.IsNullOrEmpty(request.RazorpayPaymentId))
        {
            return BadRequest(new { error = "Payment failure details are incomplete." });
        }

        var payments = await _storage.GetPaymentsAsync();
        var payment = payments.FirstOrDefault(p => p.GatewayOrderId == request.RazorpayOrderId);
        if (payment == null)
        {
            return NotFound(new { error = "Payment session not found or expired." });
        }

        // Check if already recorded
        if (payment.FailedAttempts.Any(a => a.PaymentId == request.RazorpayPaymentId))
        {
            return Ok(new { recorded = false, failedAttempts = payment.FailedAttempts.Count });
        }

        try
        {
            var failedPayment = await _razorpay.GetPaymentAsync(request.RazorpayPaymentId);
            if (failedPayment.Id != request.RazorpayPaymentId ||
                failedPayment.OrderId != payment.GatewayOrderId ||
                failedPayment.Status != "failed")
            {
                return Conflict(new { error = "Razorpay has not confirmed this payment as a failed attempt for the checkout." });
            }

            var reason = string.IsNullOrEmpty(failedPayment.ErrorDescription) ? failedPayment.ErrorReason ?? "Payment attempt failed" : failedPayment.ErrorDescription;
            reason = reason.Length > 240 ? reason.Substring(0, 240) : reason;

            payment.FailedAttempts.Add(new Models.FailedAttempt
            {
                PaymentId = request.RazorpayPaymentId,
                CreatedAt = DateTime.UtcNow,
                Reason = reason
            });
            await _storage.SavePaymentsAsync(payments);

            return Ok(new { recorded = true, failedAttempts = payment.FailedAttempts.Count });
        }
        catch (Exception ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    private static string FormatShippingAddress(Models.ShippingDetails s)
    {
        return string.Join(", ", new[] { s.Address1, s.Address2, s.Landmark, s.City, s.State, s.Country, s.Pincode }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static string? FirstConfigured(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
