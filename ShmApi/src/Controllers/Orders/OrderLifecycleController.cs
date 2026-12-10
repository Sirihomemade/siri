using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Models;
using ShmApi.Services;
using ShmApi.Services.Shipping;
using GatewayShiprocketException = ShmApi.Integrations.Shiprocket.ShiprocketApiException;
using RazorpayGatewayException = ShmApi.Integrations.Razorpay.RazorpayGatewayException;

namespace ShmApi.Controllers.Orders;

[ApiController]
public sealed class OrderLifecycleController(
    IStorageService storage,
    IShiprocketOrderWorkflowService shiprocket,
    ICheckoutShippingService checkoutShipping,
    IRazorpayService razorpay,
    ILogger<OrderLifecycleController> logger) : ControllerBase
{
    [HttpPost("api/orders/{id}/shiprocket")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> RequestShipment(string id, CancellationToken cancellationToken)
    {
        var orders = await storage.GetOrdersAsync();
        var order = FindOrder(orders, id);
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }
        if (order.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { error = "Cancelled orders cannot be shipped." });
        }
        if (order.Shipping is null)
        {
            return Conflict(new { error = "This order has no complete shipping address." });
        }

        try
        {
            var settings = await storage.GetStoreShippingSettingsAsync();
            if (order.ShiprocketCourierCompanyId is null)
            {
                var rate = await checkoutShipping.GetCheapestRateAsync(
                    settings.PickupPincode,
                    order.Shipping.Country,
                    order.Shipping.Pincode,
                    order.Subtotal,
                    order.Items.Select(item => new ShmApi.Dtos.CheckoutItemDto
                    {
                        ProductId = item.ProductId,
                        Size = item.Size,
                        Quantity = item.Quantity,
                    }).ToArray(),
                    settings,
                    cancellationToken);
                if (rate is null)
                {
                    return UnprocessableEntity(new { error = "No courier is available for this order's delivery PIN code." });
                }
                order.ShiprocketCourierCompanyId = rate.CourierCompanyId;
                order.CourierName = rate.CourierName;
                await storage.SaveOrdersAsync(orders);
            }

            var pickupLocation = await shiprocket.GetPickupLocationAsync(settings.PickupPincode, cancellationToken);
            if (string.IsNullOrWhiteSpace(order.ShiprocketShipmentId))
            {
                await shiprocket.CreateForwardOrderAsync(order, settings, pickupLocation, cancellationToken);
                AddHistory(order, "Shipment created", "Shiprocket order and shipment were created.");
                await storage.SaveOrdersAsync(orders);
            }
            if (string.IsNullOrWhiteSpace(order.AwbCode))
            {
                await shiprocket.AssignForwardCourierAsync(order, cancellationToken);
                AddHistory(order, "Courier assigned", order.CourierName ?? "A courier was assigned.");
                await storage.SaveOrdersAsync(orders);
            }
            if (!order.PickupRequested)
            {
                await shiprocket.RequestForwardPickupAsync(order, cancellationToken);
                AddHistory(order, "Pickup requested", "Courier pickup was requested from the store.");
                await storage.SaveOrdersAsync(orders);
            }

            return Ok(order);
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Shiprocket could not create or progress the shipment for order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (GatewayShiprocketException exception)
        {
            logger.LogWarning(exception, "Shiprocket rate lookup failed for order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpPost("api/orders/{id}/tracking/refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<Order>> RefreshTracking(
        string id,
        [FromQuery] string? email,
        CancellationToken cancellationToken)
    {
        var order = await FindCustomerOrderAsync(id, email);
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }
        if (string.IsNullOrWhiteSpace(order.AwbCode))
        {
            return Conflict(new { error = "Carrier tracking is not available until an AWB is assigned." });
        }

        try
        {
            var events = await shiprocket.GetTrackingAsync(order.AwbCode, cancellationToken);
            order.TrackingHistory ??= [];
            foreach (var trackingEvent in events)
            {
                AddTrackingEvent(order.TrackingHistory, trackingEvent);
                UpdateOrderFromTracking(order, trackingEvent);
            }
            await SaveOrderAsync(order);
            return Ok(order);
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Could not refresh Shiprocket tracking for order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpGet("api/orders/{id}/return-request")]
    [AllowAnonymous]
    public async Task<ActionResult<CustomerReturnResponse>> GetReturnRequest(
        string id,
        [FromQuery] string? email,
        CancellationToken cancellationToken)
    {
        var order = await FindCustomerOrderAsync(id, email);
        return order?.ReturnRequest is null
            ? NotFound(new { error = "Return request not found." })
            : Ok(ToCustomerReturnResponse(order.ReturnRequest));
    }

    [HttpPost("api/orders/{id}/return-request")]
    [AllowAnonymous]
    public async Task<ActionResult<CustomerReturnResponse>> CreateReturnRequest(
        string id,
        [FromQuery] string? email,
        [FromBody] CreateReturnRequestDto request,
        CancellationToken cancellationToken)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            return BadRequest(new { error = "Explain why you would like to return the order." });
        }
        var orders = await storage.GetOrdersAsync();
        var order = FindCustomerOrder(orders, id, email);
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }
        var policy = await storage.GetStoreShippingSettingsAsync();
        if (!policy.CustomerReturnsEnabled)
        {
            return Conflict(new { error = "Returns are currently unavailable." });
        }
        if (!order.Status.Equals("Delivered", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { error = "A return can only be requested for a delivered order." });
        }
        var deliveredAt = order.DeliveredAtUtc ?? order.CreatedAt;
        if (DateTime.UtcNow > deliveredAt.AddDays(policy.ReturnWindowDays))
        {
            return Conflict(new { error = $"The {policy.ReturnWindowDays}-day return window has ended." });
        }
        if (order.ReturnRequest is not null &&
            !order.ReturnRequest.Status.Equals("Rejected", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { error = "A return request already exists for this order." });
        }

        order.ReturnRequest = new OrderReturnRequest
        {
            Reason = reason,
            RequestedAtUtc = DateTime.UtcNow,
            Status = "Requested",
        };
        await storage.SaveOrdersAsync(orders);
        var response = ToCustomerReturnResponse(order.ReturnRequest);
        return CreatedAtAction(
            nameof(GetReturnRequest),
            new { id = order.Id, email = order.Email },
            response);
    }

    [HttpPatch("api/orders/{id}/return-request")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> ReviewReturnRequest(
        string id,
        [FromBody] ReviewReturnRequestDto request,
        CancellationToken cancellationToken)
    {
        var orders = await storage.GetOrdersAsync();
        var order = FindOrder(orders, id);
        if (order?.ReturnRequest is null)
        {
            return NotFound(new { error = "Return request not found." });
        }

        var returnRequest = order.ReturnRequest;
        if (string.Equals(request.Decision, "reject", StringComparison.OrdinalIgnoreCase))
        {
            var rejectionReason = request.RejectionReason?.Trim();
            if (string.IsNullOrWhiteSpace(rejectionReason))
            {
                return BadRequest(new { error = "Provide a reason when rejecting a return." });
            }
            if (!returnRequest.Status.Equals("Requested", StringComparison.OrdinalIgnoreCase))
            {
                return Conflict(new { error = "Only requested returns can be rejected." });
            }

            returnRequest.Status = "Rejected";
            returnRequest.RejectionReason = rejectionReason;
            returnRequest.ReviewedAtUtc = DateTime.UtcNow;
            await storage.SaveOrdersAsync(orders);
            return Ok(order);
        }

        if (!string.Equals(request.Decision, "approve", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Choose approve or reject." });
        }
        var resolution = request.Resolution?.Trim();
        if (!string.Equals(resolution, "Refund", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(resolution, "Exchange", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "Choose refund or exchange as the return resolution." });
        }
        if (!returnRequest.Status.Equals("Requested", StringComparison.OrdinalIgnoreCase) &&
            !returnRequest.Status.Equals("Approved", StringComparison.OrdinalIgnoreCase) &&
            !returnRequest.Status.Equals("Pickup requested", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { error = "This return request can no longer be approved." });
        }
        if (returnRequest.Resolution is not null &&
            !returnRequest.Resolution.Equals(resolution, StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new { error = "The resolution cannot be changed after approval." });
        }

        returnRequest.Resolution = string.Equals(resolution, "Refund", StringComparison.OrdinalIgnoreCase)
            ? "Refund"
            : "Exchange";
        returnRequest.Status = "Approved";
        returnRequest.ReviewedAtUtc ??= DateTime.UtcNow;
        await storage.SaveOrdersAsync(orders);
        try
        {
            var settings = await storage.GetStoreShippingSettingsAsync();
            var pickupLocation = await shiprocket.GetPickupLocationAsync(settings.PickupPincode, cancellationToken);
            if (string.IsNullOrWhiteSpace(returnRequest.ShiprocketShipmentId))
            {
                await shiprocket.CreateReturnOrderAsync(order, settings, pickupLocation, cancellationToken);
                await storage.SaveOrdersAsync(orders);
            }
            if (string.IsNullOrWhiteSpace(returnRequest.AwbCode))
            {
                await shiprocket.AssignReturnCourierAsync(order, cancellationToken);
                await storage.SaveOrdersAsync(orders);
            }
            if (!returnRequest.PickupRequested)
            {
                await shiprocket.RequestReturnPickupAsync(order, cancellationToken);
                returnRequest.Status = "Pickup requested";
                await storage.SaveOrdersAsync(orders);
            }
            return Ok(order);
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Shiprocket could not create the return shipment for order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (GatewayShiprocketException exception)
        {
            logger.LogWarning(exception, "Shiprocket rate lookup failed for return order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpPost("api/orders/{id}/return-tracking/refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<CustomerReturnResponse>> RefreshReturnTracking(
        string id,
        [FromQuery] string? email,
        CancellationToken cancellationToken)
    {
        var order = await FindCustomerOrderAsync(id, email);
        var returnRequest = order?.ReturnRequest;
        if (returnRequest is null)
        {
            return NotFound(new { error = "Return request not found." });
        }
        if (string.IsNullOrWhiteSpace(returnRequest.AwbCode))
        {
            return Conflict(new { error = "Return carrier tracking is not available yet." });
        }

        try
        {
            var events = await shiprocket.GetTrackingAsync(returnRequest.AwbCode, cancellationToken);
            returnRequest.TrackingHistory ??= [];
            foreach (var trackingEvent in events)
            {
                AddTrackingEvent(returnRequest.TrackingHistory, trackingEvent);
            }
            var lastEvent = events.OrderBy(item => item.OccurredAt).LastOrDefault();
            if (lastEvent is not null)
            {
                if (IsDelivered(lastEvent.Status) &&
                    !returnRequest.Status.StartsWith("Refund", StringComparison.OrdinalIgnoreCase) &&
                    !returnRequest.Status.StartsWith("Exchange replacement", StringComparison.OrdinalIgnoreCase))
                {
                    returnRequest.Status = returnRequest.Resolution == "Refund"
                        ? "Returned - refund due"
                        : "Returned - exchange due";
                }
                else if (IsInTransit(lastEvent.Status))
                {
                    returnRequest.Status = "Return in transit";
                }
            }

            await SaveOrderAsync(order!);
            return Ok(ToCustomerReturnResponse(returnRequest));
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Could not refresh return tracking for order {OrderId}.", order!.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpPost("api/orders/{id}/return-request/exchange-shipment")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> CreateExchangeShipment(
        string id,
        CancellationToken cancellationToken)
    {
        var orders = await storage.GetOrdersAsync();
        var order = FindOrder(orders, id);
        var returnRequest = order?.ReturnRequest;
        if (order is null || returnRequest is null)
        {
            return NotFound(new { error = "Return request not found." });
        }
        if (returnRequest.Resolution != "Exchange" ||
            (returnRequest.Status != "Returned - exchange due" &&
             returnRequest.Status != "Exchange replacement pending"))
        {
            return Conflict(new { error = "A replacement shipment can be created only after an approved exchange return is received." });
        }
        if (order.Shipping is null)
        {
            return Conflict(new { error = "This order has no complete delivery address for the replacement shipment." });
        }

        returnRequest.ReplacementShipment ??= new ExchangeShipment();
        returnRequest.Status = "Exchange replacement pending";
        await storage.SaveOrdersAsync(orders);
        try
        {
            var settings = await storage.GetStoreShippingSettingsAsync();
            var replacementOrder = CreateReplacementOrder(order, returnRequest.ReplacementShipment);
            if (replacementOrder.ShiprocketCourierCompanyId is null)
            {
                var rate = await checkoutShipping.GetCheapestRateAsync(
                    settings.PickupPincode,
                    replacementOrder.Shipping!.Country,
                    replacementOrder.Shipping.Pincode,
                    replacementOrder.Subtotal,
                    replacementOrder.Items.Select(item => new ShmApi.Dtos.CheckoutItemDto
                    {
                        ProductId = item.ProductId,
                        Size = item.Size,
                        Quantity = item.Quantity,
                    }).ToArray(),
                    settings,
                    cancellationToken);
                if (rate is null)
                {
                    return UnprocessableEntity(new { error = "No courier is available for the replacement delivery PIN code." });
                }
                replacementOrder.ShiprocketCourierCompanyId = rate.CourierCompanyId;
                replacementOrder.CourierName = rate.CourierName;
                CopyReplacementShipment(replacementOrder, returnRequest.ReplacementShipment);
                await storage.SaveOrdersAsync(orders);
            }

            var pickupLocation = await shiprocket.GetPickupLocationAsync(settings.PickupPincode, cancellationToken);
            if (string.IsNullOrWhiteSpace(replacementOrder.ShiprocketShipmentId))
            {
                await shiprocket.CreateForwardOrderAsync(replacementOrder, settings, pickupLocation, cancellationToken);
                CopyReplacementShipment(replacementOrder, returnRequest.ReplacementShipment);
                await storage.SaveOrdersAsync(orders);
            }
            if (string.IsNullOrWhiteSpace(replacementOrder.AwbCode))
            {
                await shiprocket.AssignForwardCourierAsync(replacementOrder, cancellationToken);
                CopyReplacementShipment(replacementOrder, returnRequest.ReplacementShipment);
                await storage.SaveOrdersAsync(orders);
            }
            if (!replacementOrder.PickupRequested)
            {
                await shiprocket.RequestForwardPickupAsync(replacementOrder, cancellationToken);
                CopyReplacementShipment(replacementOrder, returnRequest.ReplacementShipment);
                await storage.SaveOrdersAsync(orders);
            }

            returnRequest.Status = "Exchange replacement shipped";
            await storage.SaveOrdersAsync(orders);
            return Ok(order);
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Shiprocket could not create the exchange shipment for order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
        catch (GatewayShiprocketException exception)
        {
            logger.LogWarning(exception, "Shiprocket rate lookup failed for exchange order {OrderId}.", order.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpPost("api/orders/{id}/exchange-tracking/refresh")]
    [AllowAnonymous]
    public async Task<ActionResult<CustomerReturnResponse>> RefreshExchangeTracking(
        string id,
        [FromQuery] string? email,
        CancellationToken cancellationToken)
    {
        var order = await FindCustomerOrderAsync(id, email);
        var returnRequest = order?.ReturnRequest;
        var replacement = returnRequest?.ReplacementShipment;
        if (returnRequest is null || replacement is null)
        {
            return NotFound(new { error = "Replacement shipment not found." });
        }
        if (string.IsNullOrWhiteSpace(replacement.AwbCode))
        {
            return Conflict(new { error = "Replacement carrier tracking is not available yet." });
        }

        try
        {
            var events = await shiprocket.GetTrackingAsync(replacement.AwbCode, cancellationToken);
            replacement.TrackingHistory ??= [];
            foreach (var trackingEvent in events)
            {
                AddTrackingEvent(replacement.TrackingHistory, trackingEvent);
            }
            var lastEvent = events.OrderBy(item => item.OccurredAt).LastOrDefault();
            if (lastEvent is not null && IsDelivered(lastEvent.Status))
            {
                replacement.DeliveredAtUtc ??= lastEvent.OccurredAt;
                returnRequest.Status = "Exchange replacement delivered";
            }
            await SaveOrderAsync(order!);
            return Ok(ToCustomerReturnResponse(returnRequest));
        }
        catch (ShmApi.Services.ShiprocketApiException exception)
        {
            logger.LogWarning(exception, "Could not refresh exchange tracking for order {OrderId}.", order!.Id);
            return StatusCode(exception.StatusCode, new { error = exception.Message });
        }
    }

    [HttpPost("api/orders/{id}/return-request/refund")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> IssueReturnRefund(string id, CancellationToken cancellationToken)
    {
        var orders = await storage.GetOrdersAsync();
        var order = FindOrder(orders, id);
        var returnRequest = order?.ReturnRequest;
        if (order is null || returnRequest is null)
        {
            return NotFound(new { error = "Return request not found." });
        }
        if (returnRequest.Resolution != "Refund" ||
            returnRequest.Status != "Returned - refund due")
        {
            return Conflict(new { error = "A refund can be issued only after an approved refund return is delivered." });
        }
        if (string.IsNullOrWhiteSpace(order.PaymentId))
        {
            return Conflict(new { error = "This order does not have a payment that can be refunded automatically." });
        }

        returnRequest.Status = "Refund processing";
        returnRequest.RefundStatus = "processing";
        await storage.SaveOrdersAsync(orders);
        try
        {
            var refund = await razorpay.RefundPaymentAsync(
                order.PaymentId,
                order.Total,
                $"Return for order {order.Id}");
            returnRequest.RefundId = refund.Id;
            returnRequest.RefundStatus = refund.Status;
            returnRequest.Status = refund.Status.Equals("processed", StringComparison.OrdinalIgnoreCase)
                ? "Refunded"
                : "Refund processing";
            var payments = await storage.GetPaymentsAsync();
            var payment = payments.FirstOrDefault(item =>
                item.PaymentId == order.PaymentId || item.OrderId == order.Id);
            if (payment is not null && returnRequest.Status == "Refunded")
            {
                payment.Status = "refunded";
                await storage.SavePaymentsAsync(payments);
            }
            await storage.SaveOrdersAsync(orders);
            return Ok(order);
        }
        catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException)
        {
            logger.LogError(exception, "Refund outcome for order {OrderId} requires manual reconciliation.", order.Id);
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { error = "Refund status could not be confirmed. Check Razorpay before retrying to avoid a duplicate refund." });
        }
        catch (RazorpayGatewayException exception)
        {
            logger.LogError(exception, "Refund outcome for order {OrderId} requires manual reconciliation.", order.Id);
            return StatusCode(
                exception.StatusCode,
                new { error = "Refund status could not be confirmed. Check Razorpay before retrying to avoid a duplicate refund." });
        }
    }

    private async Task<Order?> FindCustomerOrderAsync(string id, string? email)
    {
        var orders = await storage.GetOrdersAsync();
        return FindCustomerOrder(orders, id, email);
    }

    private async Task SaveOrderAsync(Order order)
    {
        var orders = await storage.GetOrdersAsync();
        var index = orders.FindIndex(item => item.Id == order.Id);
        if (index >= 0)
        {
            orders[index] = order;
            await storage.SaveOrdersAsync(orders);
        }
    }

    private static Order? FindOrder(IEnumerable<Order> orders, string id) =>
        orders.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

    private static Order? FindCustomerOrder(IEnumerable<Order> orders, string id, string? email) =>
        !string.IsNullOrWhiteSpace(email)
            ? orders.FirstOrDefault(item =>
                string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Email, email.Trim(), StringComparison.OrdinalIgnoreCase))
            : null;

    private static void AddHistory(Order order, string status, string description)
    {
        order.TrackingHistory ??= [];
        AddTrackingEvent(order.TrackingHistory, new TrackingEvent
        {
            Status = status,
            Description = description,
            OccurredAt = DateTime.UtcNow,
        });
    }

    private static void AddTrackingEvent(List<TrackingEvent> history, TrackingEvent trackingEvent)
    {
        var duplicate = history.Any(existing =>
            existing.Status.Equals(trackingEvent.Status, StringComparison.OrdinalIgnoreCase) &&
            existing.OccurredAt == trackingEvent.OccurredAt &&
            existing.Location == trackingEvent.Location);
        if (!duplicate)
        {
            history.Add(trackingEvent);
        }
    }

    private static void UpdateOrderFromTracking(Order order, TrackingEvent trackingEvent)
    {
        if (IsDelivered(trackingEvent.Status))
        {
            order.Status = "Delivered";
            order.DeliveredAtUtc ??= trackingEvent.OccurredAt;
        }
        else if (IsInTransit(trackingEvent.Status))
        {
            order.Status = "Shipped";
        }
    }

    private static bool IsDelivered(string status) =>
        status.Contains("deliver", StringComparison.OrdinalIgnoreCase);

    private static bool IsInTransit(string status) =>
        status.Contains("transit", StringComparison.OrdinalIgnoreCase) ||
        status.Contains("picked", StringComparison.OrdinalIgnoreCase) ||
        status.Contains("out for delivery", StringComparison.OrdinalIgnoreCase);

    private static CustomerReturnResponse ToCustomerReturnResponse(OrderReturnRequest request) =>
        new(
            request.Status,
            request.Reason,
            new DateTimeOffset(DateTime.SpecifyKind(request.RequestedAtUtc, DateTimeKind.Utc)),
            request.Resolution,
            request.RejectionReason,
            request.AwbCode,
            request.CourierName,
            request.TrackingUrl,
            request.TrackingHistory,
            request.ReplacementShipment is null
                ? null
                : new ExchangeShipmentResponse(
                    request.ReplacementShipment.AwbCode,
                    request.ReplacementShipment.CourierName,
                    request.ReplacementShipment.TrackingUrl,
                    request.ReplacementShipment.TrackingHistory));

    private static Order CreateReplacementOrder(Order order, ExchangeShipment shipment) => new()
    {
        Id = $"EX-{order.Id}",
        Customer = order.Customer,
        Email = order.Email,
        Address = order.Address,
        Items = order.Items,
        Subtotal = order.Subtotal,
        DeliveryFee = 0,
        DiscountAmount = order.DiscountAmount,
        CouponCode = order.CouponCode,
        GstRate = order.GstRate,
        GstAmount = 0,
        Total = 0,
        Status = "Processing",
        PaymentId = order.PaymentId,
        CreatedAt = DateTime.UtcNow,
        Shipping = order.Shipping,
        ShiprocketOrderId = shipment.ShiprocketOrderId,
        ShiprocketShipmentId = shipment.ShiprocketShipmentId,
        ShiprocketStatus = shipment.ShiprocketStatus,
        ShiprocketCourierCompanyId = shipment.CourierCompanyId,
        AwbCode = shipment.AwbCode,
        CourierName = shipment.CourierName,
        TrackingUrl = shipment.TrackingUrl,
        PickupRequested = shipment.PickupRequested,
    };

    private static void CopyReplacementShipment(Order order, ExchangeShipment shipment)
    {
        shipment.ShiprocketOrderId = order.ShiprocketOrderId;
        shipment.ShiprocketShipmentId = order.ShiprocketShipmentId;
        shipment.ShiprocketStatus = order.ShiprocketStatus;
        shipment.CourierCompanyId = order.ShiprocketCourierCompanyId;
        shipment.AwbCode = order.AwbCode;
        shipment.CourierName = order.CourierName;
        shipment.TrackingUrl = order.TrackingUrl;
        shipment.PickupRequested = order.PickupRequested;
    }
}

/// <summary>Reason supplied by a customer when requesting a return.</summary>
public sealed record CreateReturnRequestDto
{
    /// <summary>Customer's explanation for requesting the return.</summary>
    [Required, MaxLength(1000)]
    public required string Reason { get; init; }
}

/// <summary>Administrator decision for a customer return request.</summary>
public sealed record ReviewReturnRequestDto
{
    /// <summary>Either approve or reject.</summary>
    [Required]
    public required string Decision { get; init; }

    /// <summary>Refund or exchange when approving.</summary>
    public string? Resolution { get; init; }

    /// <summary>Required explanation when rejecting.</summary>
    [MaxLength(1000)]
    public string? RejectionReason { get; init; }
}

/// <summary>Customer-safe summary of a return request and reverse shipment.</summary>
public sealed record CustomerReturnResponse(
    string Status,
    string Reason,
    DateTimeOffset RequestedAtUtc,
    string? Resolution,
    string? RejectionReason,
    string? AwbCode,
    string? CourierName,
    string? TrackingUrl,
    IReadOnlyList<TrackingEvent> TrackingHistory,
    ExchangeShipmentResponse? ReplacementShipment);

/// <summary>Customer-safe summary of a replacement shipment.</summary>
public sealed record ExchangeShipmentResponse(
    string? AwbCode,
    string? CourierName,
    string? TrackingUrl,
    IReadOnlyList<TrackingEvent> TrackingHistory);
