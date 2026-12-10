using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using ShiprocketException = ShmApi.Integrations.Shiprocket.ShiprocketApiException;
using RazorpayGatewayException = ShmApi.Integrations.Razorpay.RazorpayGatewayException;
using ShiprocketServiceException = ShmApi.Services.ShiprocketApiException;

namespace ShmApi.Controllers.Payments;

[ApiController]
[Route("api/payments/razorpay")]
public class ShmPaymentsController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly IRazorpayService _razorpay;
    private readonly ICheckoutShippingService _shipping;
    private readonly IConfiguration _configuration;
    private readonly ILogger<ShmPaymentsController> _logger;
    private readonly IShiprocketOrderWorkflowService _shiprocket;
    private static readonly ConcurrentDictionary<string, byte> _paymentVerifications = new();
    private static readonly SemaphoreSlim CouponOrderLock = new(1, 1);

    public ShmPaymentsController(
        IStorageService storage,
        IRazorpayService razorpay,
        ICheckoutShippingService shipping,
        IConfiguration configuration,
        ILogger<ShmPaymentsController> logger,
        IShiprocketOrderWorkflowService shiprocket)
    {
        _storage = storage;
        _razorpay = razorpay;
        _shipping = shipping;
        _configuration = configuration;
        _logger = logger;
        _shiprocket = shiprocket;
    }

    [HttpPost("orders")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult> CreateOrder(
        [FromBody] CheckoutRequest request,
        CancellationToken cancellationToken)
    {
        if (request is null || request.Shipping is null)
        {
            return BadRequest(new { error = "Enter complete, valid shipping details." });
        }
        if (request.ExpectedShippingCourierCompanyId is null or <= 0 ||
            request.ExpectedShippingAmount is null or < 0 ||
            request.ExpectedDeliveryFee is null or < 0)
        {
            return BadRequest(new { error = "Review the shipping quote before starting payment." });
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
            var products = await _storage.GetProductsAsync();
            if (!CheckoutQuoteCalculator.TryCalculate(
                    request,
                    products,
                    pricing,
                    payments,
                    includePendingReservations: true,
                    out var quote,
                    out var error))
            {
                return BadRequest(new { error });
            }

            CheckoutShippingRate? shippingRate;
            try
            {
                var shippingSettings = await _storage.GetStoreShippingSettingsAsync();
                shippingRate = await _shipping.GetCheapestRateAsync(
                    shippingSettings.PickupPincode,
                    shipping.Country,
                    shipping.Pincode,
                    quote.Pricing.Subtotal,
                    request.Items,
                    shippingSettings,
                    cancellationToken);
            }
            catch (ShiprocketException exception)
            {
                _logger.LogWarning(exception, "Could not calculate payment shipping for pincode {Pincode}.", shipping.Pincode);
                return StatusCode(exception.StatusCode, new { error = exception.Message });
            }
            catch (ArgumentException exception)
            {
                return BadRequest(new { error = exception.Message });
            }

            if (shippingRate is null)
            {
                return UnprocessableEntity(new
                {
                    error = "Sorry! Delivery service is currently unavailable for this PIN code. Please enter another delivery address."
                });
            }

            if (!CheckoutQuoteCalculator.TryCalculate(
                    request,
                    products,
                    pricing,
                    payments,
                    includePendingReservations: true,
                    out quote,
                    out error,
                    deliveryFeeOverride: shippingRate.Amount))
            {
                return BadRequest(new { error });
            }

            if (request.ExpectedShippingCourierCompanyId != shippingRate.CourierCompanyId ||
                request.ExpectedShippingAmount != shippingRate.Amount ||
                request.ExpectedDeliveryFee != quote.Pricing.DeliveryFee)
            {
                return Conflict(new
                {
                    error = "Shipping rates changed since your review. Please go back, refresh the delivery quote, and review the updated total before paying."
                });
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
                ShippingCourierCompanyId = shippingRate.CourierCompanyId,
                ShippingCourierName = shippingRate.CourierName,
                EstimatedDeliveryDays = shippingRate.EstimatedDeliveryDays,
                EstimatedDeliveryDate = shippingRate.EstimatedDeliveryDate,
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
                OrderId = $"SHM-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}",
                OrderCreationStatus = "awaiting_payment",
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
                pricing = quote.Pricing,
                shippingOption = new CheckoutShippingOptionDto(
                    shippingRate.CourierName,
                    shippingRate.CourierCompanyId,
                    shippingRate.Amount,
                    shippingRate.EstimatedDeliveryDays,
                    shippingRate.EstimatedDeliveryDate)
            });
        }
        finally
        {
            couponLock?.Release();
        }
    }

    [HttpPost("verify")]
    public async Task<ActionResult> VerifyPayment(
        [FromBody] Dtos.PaymentVerifyRequest request,
        CancellationToken cancellationToken)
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

        bool isValid;
        try
        {
            isValid = await _razorpay.VerifySignatureAsync(
                request.RazorpayOrderId,
                request.RazorpayPaymentId,
                request.RazorpaySignature);
        }
        catch (RazorpayGatewayException exception)
        {
            _logger.LogError(exception, "Razorpay signature verification failed for order {OrderId}.", request.RazorpayOrderId);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }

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

        if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(payment.OrderCreationStatus, "support_required", StringComparison.OrdinalIgnoreCase))
        {
            return Accepted(VerificationResponse(
                "Paid",
                "Payment Successfully Received, but order placement needs store support. Please do not pay again.",
                payment.OrderCreationStatus,
                payment.OrderId,
                null));
        }

        if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
            payment.PaymentId is not null &&
            !string.Equals(payment.PaymentId, request.RazorpayPaymentId, StringComparison.Ordinal))
        {
            return Conflict(new { error = "This checkout has already been paid with a different payment." });
        }

        if (!string.Equals(payment.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(VerificationResponse(
                "Failed",
                "This payment session is no longer available. Please start checkout again.",
                payment.OrderCreationStatus,
                payment.OrderId,
                null));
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
                if (string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
                    payment.PaymentId is not null &&
                    !string.Equals(payment.PaymentId, request.RazorpayPaymentId, StringComparison.Ordinal))
                {
                    return Conflict(new { error = "This checkout has already been paid with a different payment." });
                }

                if (!string.Equals(payment.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase))
                {
                    return Ok(VerificationResponse(
                        "Failed",
                        "This payment session is no longer available. Please start checkout again.",
                        payment.OrderCreationStatus,
                        payment.OrderId,
                        null));
                }
            }

            RazorpayPaymentDto capturedPayment;
            try
            {
                capturedPayment = await _razorpay.GetPaymentAsync(request.RazorpayPaymentId);
            }
            catch (RazorpayGatewayException exception)
            {
                _logger.LogError(exception, "Could not verify Razorpay payment {PaymentId}.", request.RazorpayPaymentId);
                return StatusCode(exception.StatusCode, new { error = "Razorpay could not verify the payment right now. Please check again shortly." });
            }

            if (!string.Equals(capturedPayment.Id, request.RazorpayPaymentId, StringComparison.Ordinal) ||
                !string.Equals(capturedPayment.OrderId, payment.GatewayOrderId, StringComparison.Ordinal))
            {
                return Conflict(new { error = "Razorpay payment details do not match this checkout." });
            }

            if (string.Equals(capturedPayment.Status, "captured", StringComparison.OrdinalIgnoreCase) &&
                (capturedPayment.Amount != payment.Total ||
                 !string.Equals(capturedPayment.Currency, "INR", StringComparison.OrdinalIgnoreCase)))
            {
                payment.Status = "paid";
                payment.PaymentId = request.RazorpayPaymentId;
                payment.OrderId ??= $"SHM-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";
                payment.OrderCreationStatus = "support_required";
                payment.OrderCreationError = "Razorpay confirmed a captured payment with a different amount or currency.";
                try
                {
                    await _storage.SavePaymentsAsync(payments);
                }
                catch (IOException exception)
                {
                    _logger.LogError(exception, "Captured payment {PaymentId} with mismatched details could not be persisted.", request.RazorpayPaymentId);
                }
                catch (UnauthorizedAccessException exception)
                {
                    _logger.LogError(exception, "Captured payment {PaymentId} with mismatched details could not be saved.", request.RazorpayPaymentId);
                }

                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment was received, but its amount or currency needs store review. Please do not pay again.",
                    "support_required",
                    payment.OrderId,
                    null));
            }

            if (capturedPayment.Amount != payment.Total ||
                !string.Equals(capturedPayment.Currency, "INR", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { error = "Razorpay payment details do not match this checkout." });
            }

            if (string.Equals(capturedPayment.Status, "failed", StringComparison.OrdinalIgnoreCase))
            {
                payment.Status = "failed";
                payment.PaymentId = request.RazorpayPaymentId;
                payment.OrderCreationStatus = "not_started";
                await _storage.SavePaymentsAsync(payments);
                return Ok(VerificationResponse(
                    "Failed",
                    "Payment failed. Please try again.",
                    payment.OrderCreationStatus,
                    payment.OrderId,
                    null));
            }

            if (!string.Equals(capturedPayment.Status, "captured", StringComparison.OrdinalIgnoreCase))
            {
                return Accepted(VerificationResponse(
                    "Pending",
                    "Your payment is being verified. Please wait while we confirm your transaction.",
                    payment.OrderCreationStatus,
                    payment.OrderId,
                    null));
            }

            var orderWasAlreadyCreated =
                string.Equals(payment.Status, "paid", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(payment.PaymentId, request.RazorpayPaymentId, StringComparison.Ordinal) &&
                string.Equals(payment.OrderCreationStatus, "created", StringComparison.OrdinalIgnoreCase);
            payment.Status = "paid";
            payment.PaymentId = request.RazorpayPaymentId;
            payment.OrderId ??= $"SHM-{Guid.NewGuid().ToString("N")[..12].ToUpperInvariant()}";
            payment.OrderCreationStatus = orderWasAlreadyCreated ? "created" : "pending";
            payment.OrderCreationError = null;
            try
            {
                await _storage.SavePaymentsAsync(payments);
            }
            catch (IOException exception)
            {
                _logger.LogError(exception, "Razorpay payment {PaymentId} was verified, but could not be persisted.", request.RazorpayPaymentId);
                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment Successfully Received! Order placement is being retried. Please do not pay again.",
                    "pending",
                    payment.OrderId,
                    null));
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.LogError(exception, "Razorpay payment {PaymentId} was verified, but the payment record could not be saved.", request.RazorpayPaymentId);
                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment Successfully Received! Order placement is being retried. Please do not pay again.",
                    "pending",
                    payment.OrderId,
                    null));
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
                catch (RazorpayGatewayException exception)
                {
                    _logger.LogError(exception, "Could not refund a duplicate coupon redemption for order {OrderId}.", payment.GatewayOrderId);
                    payment.OrderCreationStatus = "support_required";
                    payment.OrderCreationError = "The coupon was already redeemed; the captured payment needs refund review.";
                    await _storage.SavePaymentsAsync(payments);
                    return Accepted(VerificationResponse(
                        "Paid",
                        "Payment Successfully Received, but the order needs store support. Please do not pay again.",
                        payment.OrderCreationStatus,
                        payment.OrderId,
                        null));
                }

                payment.Status = "refunded";
                payment.OrderCreationStatus = "refunded";
                payment.OrderCreationError = "The coupon was already redeemed; a refund was requested.";
                await _storage.SavePaymentsAsync(payments);
                return Ok(VerificationResponse(
                    "Failed",
                    "This coupon was already used for this customer. A refund has been requested.",
                    payment.OrderCreationStatus,
                    payment.OrderId,
                    null));
            }

            var order = new Models.Order
            {
                Id = payment.OrderId,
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
                ShiprocketCourierCompanyId = payment.ShippingCourierCompanyId,
                CourierName = payment.ShippingCourierName,
                EstimatedDeliveryDays = payment.EstimatedDeliveryDays,
                EstimatedDeliveryDate = payment.EstimatedDeliveryDate,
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

            PaymentOrderCommitResult commit;
            try
            {
                commit = await _storage.CommitPaidOrderAsync(
                    payment.GatewayOrderId,
                    request.RazorpayPaymentId,
                    order);
            }
            catch (IOException exception)
            {
                _logger.LogError(exception, "Paid order {OrderId} could not be persisted.", order.Id);
                await MarkOrderCreationFailedAsync(payment.GatewayOrderId, "Order placement could not be saved. Please retry without paying again.", "pending");
                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment Successfully Received! Order placement is being retried. Please do not pay again.",
                    "pending",
                    payment.OrderId,
                    null));
            }
            catch (UnauthorizedAccessException exception)
            {
                _logger.LogError(exception, "Paid order {OrderId} could not be saved.", order.Id);
                await MarkOrderCreationFailedAsync(payment.GatewayOrderId, "Order placement could not be saved. Please retry without paying again.", "pending");
                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment Successfully Received! Order placement is being retried. Please do not pay again.",
                    "pending",
                    payment.OrderId,
                    null));
            }

            if (commit.Status == PaymentOrderCommitStatus.InventoryUnavailable)
            {
                try
                {
                    await _razorpay.RefundPaymentAsync(request.RazorpayPaymentId, payment.Total, "Inventory unavailable");
                }
                catch (RazorpayGatewayException exception)
                {
                    _logger.LogError(exception, "Could not refund payment {PaymentId} after inventory changed.", request.RazorpayPaymentId);
                    await MarkOrderCreationFailedAsync(payment.GatewayOrderId, "Inventory changed; the captured payment needs refund review.", "support_required");
                    return Accepted(VerificationResponse(
                        "Paid",
                        "Payment Successfully Received, but stock changed before the order could be placed. Please do not pay again; contact store support.",
                        "support_required",
                        payment.OrderId,
                        null));
                }

                payment.Status = "refunded";
                payment.OrderCreationStatus = "refunded";
                payment.OrderCreationError = "Inventory changed after payment; a refund was requested.";
                await _storage.SavePaymentsAsync(payments);
                return Ok(VerificationResponse(
                    "Failed",
                    "The order could not be placed because stock changed. A refund has been requested.",
                    payment.OrderCreationStatus,
                    payment.OrderId,
                    null));
            }

            if (commit.Status is PaymentOrderCommitStatus.PaymentNotFound or
                PaymentOrderCommitStatus.PaymentStateConflict or
                PaymentOrderCommitStatus.OrderIdConflict)
            {
                _logger.LogError(
                    "Could not finalize paid order {OrderId}: payment commit returned {CommitStatus}.",
                    order.Id,
                    commit.Status);
                await MarkOrderCreationFailedAsync(payment.GatewayOrderId, "The paid checkout could not be matched to its order. Please contact store support.", "support_required");
                return Accepted(VerificationResponse(
                    "Paid",
                    "Payment Successfully Received, but order placement needs store support. Please do not pay again.",
                    "support_required",
                    payment.OrderId,
                    null));
            }

            var completedOrder = commit.Order ?? order;
            completedOrder = await StartShiprocketWorkflowAsync(completedOrder, cancellationToken);
            return Ok(VerificationResponse(
                "Paid",
                "Payment Successfully Received!",
                "created",
                completedOrder.Id,
                completedOrder));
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

    private async Task<Order> StartShiprocketWorkflowAsync(Order order, CancellationToken cancellationToken)
    {
        var orders = await _storage.GetOrdersAsync();
        var persistedOrder = orders.FirstOrDefault(candidate => candidate.Id == order.Id);
        if (persistedOrder is null)
        {
            _logger.LogError("Paid order {OrderId} was not present when starting its Shiprocket workflow.", order.Id);
            return order;
        }

        var notificationStatus = persistedOrder.NotificationStatus ?? new NotificationStatus();
        persistedOrder.NotificationStatus = notificationStatus;
        try
        {
            var settings = await _storage.GetStoreShippingSettingsAsync();
            var pickupLocation = await _shiprocket.GetPickupLocationAsync(settings.PickupPincode, cancellationToken);
            if (string.IsNullOrWhiteSpace(persistedOrder.ShiprocketShipmentId))
            {
                await _shiprocket.CreateForwardOrderAsync(persistedOrder, settings, pickupLocation, cancellationToken);
                await _storage.SaveOrdersAsync(orders);
            }
            if (string.IsNullOrWhiteSpace(persistedOrder.AwbCode))
            {
                await _shiprocket.AssignForwardCourierAsync(persistedOrder, cancellationToken);
                await _storage.SaveOrdersAsync(orders);
            }
            if (!persistedOrder.PickupRequested)
            {
                await _shiprocket.RequestForwardPickupAsync(persistedOrder, cancellationToken);
                await _storage.SaveOrdersAsync(orders);
            }

            notificationStatus.Shipment = "created";
            notificationStatus.ShipmentError = null;
        }
        catch (ShiprocketServiceException exception)
        {
            _logger.LogWarning(exception, "Shiprocket shipment setup failed for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment setup needs a store retry. Your payment and order are confirmed.";
        }
        catch (ShiprocketException exception)
        {
            _logger.LogWarning(exception, "Shiprocket shipment setup failed for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment setup needs a store retry. Your payment and order are confirmed.";
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "Could not persist Shiprocket progress for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment setup needs a store retry. Your payment and order are confirmed.";
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogError(exception, "Could not save Shiprocket progress for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment setup needs a store retry. Your payment and order are confirmed.";
        }

        try
        {
            await _storage.SaveOrdersAsync(orders);
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "Could not persist final Shiprocket status for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment status could not be saved. The store can retry without another payment.";
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogError(exception, "Could not save final Shiprocket status for paid order {OrderId}.", order.Id);
            notificationStatus.Shipment = "failed";
            notificationStatus.ShipmentError = "Shipment status could not be saved. The store can retry without another payment.";
        }

        return persistedOrder;
    }

    private async Task MarkOrderCreationFailedAsync(
        string gatewayOrderId,
        string error,
        string status = "failed")
    {
        var payments = await _storage.GetPaymentsAsync();
        var payment = payments.FirstOrDefault(candidate => candidate.GatewayOrderId == gatewayOrderId);
        if (payment is null)
        {
            _logger.LogError("Payment record {GatewayOrderId} disappeared while marking order creation failure.", gatewayOrderId);
            return;
        }

        payment.OrderCreationStatus = status;
        payment.OrderCreationError = error;
        try
        {
            await _storage.SavePaymentsAsync(payments);
        }
        catch (IOException exception)
        {
            _logger.LogError(exception, "Could not persist the order-creation failure for payment {GatewayOrderId}.", gatewayOrderId);
        }
        catch (UnauthorizedAccessException exception)
        {
            _logger.LogError(exception, "Could not save the order-creation failure for payment {GatewayOrderId}.", gatewayOrderId);
        }
    }

    private static object VerificationResponse(
        string paymentStatus,
        string message,
        string orderCreationStatus,
        string? orderId,
        Order? order) =>
        new
        {
            paymentStatus,
            message,
            orderCreationStatus,
            orderId,
            order
        };

    private static string FormatShippingAddress(Models.ShippingDetails s)
    {
        return string.Join(", ", new[] { s.Address1, s.Address2, s.Landmark, s.City, s.State, s.Country, s.Pincode }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    private static string? FirstConfigured(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}
