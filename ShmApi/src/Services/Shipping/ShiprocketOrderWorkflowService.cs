using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using ShmApi.Dtos;
using ShmApi.Models;
using ShiprocketException = ShmApi.Services.ShiprocketApiException;

namespace ShmApi.Services.Shipping;

public sealed class ShiprocketOrderWorkflowService(
    IShiprocketService shiprocket,
    IShiprocketAuditService audit,
    ICheckoutShippingService shipping,
    ILogger<ShiprocketOrderWorkflowService> logger) : IShiprocketOrderWorkflowService
{
    public async Task<PickupLocation> GetPickupLocationAsync(
        string pincode,
        CancellationToken cancellationToken)
    {
        using var document = await SendJsonAsync(
            HttpMethod.Get,
            "settings/company/pickup",
            null,
            cancellationToken);
        foreach (var candidate in FindPickupCandidates(document.RootElement))
        {
            if (!string.Equals(
                    ReadString(candidate, "pin_code", "pincode", "pickup_pincode"),
                    pincode,
                    StringComparison.Ordinal))
            {
                continue;
            }

            var name = ReadString(candidate, "pickup_location", "name");
            var contact = ReadString(candidate, "name", "contact_name", "company_name");
            var email = ReadString(candidate, "email", "contact_email");
            var phone = ReadString(candidate, "phone", "contact_phone");
            var address = ReadString(candidate, "address", "address_line_1");
            var city = ReadString(candidate, "city");
            var state = ReadString(candidate, "state");
            var country = ReadString(candidate, "country") ?? "India";
            var locationId = ReadString(candidate, "id", "pickup_location_id");
            if (string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(locationId) ||
                string.IsNullOrWhiteSpace(contact) ||
                string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(phone) ||
                string.IsNullOrWhiteSpace(address) ||
                string.IsNullOrWhiteSpace(city) ||
                string.IsNullOrWhiteSpace(state))
            {
                throw new ShiprocketException(
                    StatusCodes.Status502BadGateway,
                    "Shiprocket's pickup location is missing required address or contact details.");
            }

            return new PickupLocation(
                name,
                pincode,
                locationId,
                contact,
                email,
                phone,
                address,
                ReadString(candidate, "address_2", "address2") ?? string.Empty,
                city,
                state,
                country);
        }

        throw new ShiprocketException(
            StatusCodes.Status503ServiceUnavailable,
            $"Shiprocket has no registered pickup location for PIN {pincode}. Add the store pickup address before creating shipments.");
    }

    public async Task CreateForwardOrderAsync(
        Order order,
        StoreShippingSettings settings,
        PickupLocation pickupLocation,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(order.ShiprocketOrderId) &&
            !string.IsNullOrWhiteSpace(order.ShiprocketShipmentId))
        {
            return;
        }

        var shippingAddress = order.Shipping;
        if (shippingAddress is null)
        {
            throw new ShiprocketException(StatusCodes.Status400BadRequest, "The order has no shipping address.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "orders/create",
            new
            {
                order_id = order.Id,
                order_date = order.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                pickup_location = pickupLocation.Name,
                comment = order.Id,
                billing_customer_name = shippingAddress.FirstName,
                billing_last_name = shippingAddress.LastName,
                billing_address = shippingAddress.Address1,
                billing_address_2 = JoinAddress(shippingAddress.Address2, shippingAddress.Landmark),
                billing_city = shippingAddress.City,
                billing_pincode = shippingAddress.Pincode,
                billing_state = shippingAddress.State,
                billing_country = shippingAddress.Country,
                billing_email = shippingAddress.Email,
                billing_phone = shippingAddress.Phone,
                shipping_is_billing = 1,
                order_items = ToShiprocketItems(order.Items),
                payment_method = "Prepaid",
                shipping_charges = FormatAmount(order.DeliveryFee),
                total_discount = FormatAmount(order.DiscountAmount),
                sub_total = FormatAmount(order.Subtotal),
                length = FormatAmount(settings.PackageLengthCm),
                breadth = FormatAmount(settings.PackageBreadthCm),
                height = FormatAmount(settings.PackageHeightCm),
                weight = FormatAmount(WeightFor(order.Items)),
            },
            cancellationToken);

        var data = ReadData(document.RootElement);
        var orderId = ReadString(data, "order_id", "id");
        var shipmentId = ReadString(data, "shipment_id");
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(shipmentId))
        {
            throw InvalidResponse("Shiprocket did not return order and shipment IDs.");
        }

        order.ShiprocketOrderId = orderId;
        order.ShiprocketShipmentId = shipmentId;
        order.ShiprocketStatus = ReadString(data, "status") ?? "Order created";
    }

    public async Task AssignForwardCourierAsync(Order order, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(order.AwbCode))
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(order.ShiprocketShipmentId))
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "Create the Shiprocket order before assigning a courier.");
        }
        if (order.ShiprocketCourierCompanyId is not int courierId)
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "No courier was saved for this order. Recalculate shipping before retrying.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "courier/assign/awb",
            new { shipment_id = order.ShiprocketShipmentId, courier_id = courierId },
            cancellationToken);
        var data = ReadData(document.RootElement);
        var awb = ReadString(data, "awb_code", "awb");
        if (string.IsNullOrWhiteSpace(awb))
        {
            throw InvalidResponse("Shiprocket did not return an AWB for the shipment.");
        }

        order.AwbCode = awb;
        order.CourierName = ReadString(data, "courier_name") ?? order.CourierName;
        order.TrackingUrl = ReadString(data, "tracking_url") ?? order.TrackingUrl;
        order.ShiprocketStatus = ReadString(data, "status") ?? "AWB assigned";
    }

    public async Task RequestForwardPickupAsync(Order order, CancellationToken cancellationToken)
    {
        if (order.PickupRequested)
        {
            return;
        }
        var shipmentId = order.ShiprocketShipmentId;
        if (string.IsNullOrWhiteSpace(shipmentId) ||
            !long.TryParse(shipmentId, NumberStyles.None, CultureInfo.InvariantCulture, out var numericShipmentId))
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "A valid Shiprocket shipment ID is required before requesting pickup.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "courier/generate/pickup",
            new { shipment_id = new[] { numericShipmentId } },
            cancellationToken);
        EnsureSuccessfulOperation(document.RootElement, "Shiprocket did not confirm the courier pickup request.");
        order.PickupRequested = true;
        order.ShiprocketStatus = ReadString(ReadData(document.RootElement), "status") ?? "Pickup requested";
    }

    public async Task CreateReturnOrderAsync(
        Order order,
        StoreShippingSettings settings,
        PickupLocation pickupLocation,
        CancellationToken cancellationToken)
    {
        var returnRequest = order.ReturnRequest;
        var customer = order.Shipping;
        if (returnRequest is null || customer is null)
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "The order has no valid return request or shipping address.");
        }
        if (!string.IsNullOrWhiteSpace(returnRequest.ShiprocketOrderId) &&
            !string.IsNullOrWhiteSpace(returnRequest.ShiprocketShipmentId))
        {
            return;
        }

        var rate = await shipping.GetCheapestRateAsync(
            customer.Pincode,
            "India",
            settings.PickupPincode,
            order.Subtotal,
            order.Items.Select(item => new CheckoutItemDto
            {
                ProductId = item.ProductId,
                Size = item.Size,
                Quantity = item.Quantity,
            }).ToArray(),
            settings,
            cancellationToken);
        if (rate is null)
        {
            throw new ShiprocketException(
                StatusCodes.Status422UnprocessableEntity,
                "Shiprocket has no return courier available from the customer's PIN code.");
        }
        returnRequest.CourierCompanyId = rate.CourierCompanyId;

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "orders/create/return",
            new
            {
                order_id = $"RET-{order.Id}",
                order_date = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                pickup_customer_name = customer.FirstName,
                pickup_last_name = customer.LastName,
                pickup_address = customer.Address1,
                pickup_address_2 = JoinAddress(customer.Address2, customer.Landmark),
                pickup_city = customer.City,
                pickup_state = customer.State,
                pickup_country = customer.Country,
                pickup_pincode = customer.Pincode,
                pickup_email = customer.Email,
                pickup_phone = customer.Phone,
                pickup_isd_code = "91",
                shipping_customer_name = pickupLocation.ContactName,
                shipping_address = pickupLocation.Address,
                shipping_address_2 = pickupLocation.Address2,
                shipping_city = pickupLocation.City,
                shipping_country = pickupLocation.Country,
                shipping_pincode = pickupLocation.Pincode,
                shipping_state = pickupLocation.State,
                shipping_email = pickupLocation.Email,
                shipping_isd_code = "91",
                shipping_phone = pickupLocation.Phone,
                order_items = ToShiprocketItems(order.Items),
                payment_method = "PREPAID",
                total_discount = FormatAmount(order.DiscountAmount),
                sub_total = FormatAmount(order.Subtotal),
                length = FormatAmount(settings.PackageLengthCm),
                breadth = FormatAmount(settings.PackageBreadthCm),
                height = FormatAmount(settings.PackageHeightCm),
                weight = FormatAmount(WeightFor(order.Items)),
            },
            cancellationToken);

        var data = ReadData(document.RootElement);
        var orderId = ReadString(data, "order_id", "id");
        var shipmentId = ReadString(data, "shipment_id");
        if (string.IsNullOrWhiteSpace(orderId) || string.IsNullOrWhiteSpace(shipmentId))
        {
            throw InvalidResponse("Shiprocket did not return return-order and shipment IDs.");
        }

        returnRequest.ShiprocketOrderId = orderId;
        returnRequest.ShiprocketShipmentId = shipmentId;
        returnRequest.ShiprocketStatus = ReadString(data, "status") ?? "Return order created";
    }

    public async Task AssignReturnCourierAsync(Order order, CancellationToken cancellationToken)
    {
        var returnRequest = order.ReturnRequest;
        if (returnRequest is null || !string.IsNullOrWhiteSpace(returnRequest.AwbCode))
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(returnRequest.ShiprocketShipmentId) ||
            returnRequest.CourierCompanyId is not int courierId)
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "Create the Shiprocket return order before assigning a courier.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "courier/assign/awb",
            new { shipment_id = returnRequest.ShiprocketShipmentId, courier_id = courierId },
            cancellationToken);
        var data = ReadData(document.RootElement);
        var awb = ReadString(data, "awb_code", "awb");
        if (string.IsNullOrWhiteSpace(awb))
        {
            throw InvalidResponse("Shiprocket did not return an AWB for the return shipment.");
        }

        returnRequest.AwbCode = awb;
        returnRequest.CourierName = ReadString(data, "courier_name");
        returnRequest.TrackingUrl = ReadString(data, "tracking_url");
        returnRequest.ShiprocketStatus = ReadString(data, "status") ?? "Return AWB assigned";
    }

    public async Task RequestReturnPickupAsync(Order order, CancellationToken cancellationToken)
    {
        var returnRequest = order.ReturnRequest;
        if (returnRequest is null || returnRequest.PickupRequested)
        {
            return;
        }
        if (string.IsNullOrWhiteSpace(returnRequest.ShiprocketShipmentId) ||
            !long.TryParse(returnRequest.ShiprocketShipmentId, NumberStyles.None, CultureInfo.InvariantCulture, out var shipmentId))
        {
            throw new ShiprocketException(StatusCodes.Status409Conflict, "A valid Shiprocket return shipment ID is required before pickup.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Post,
            "courier/generate/pickup",
            new { shipment_id = new[] { shipmentId } },
            cancellationToken);
        EnsureSuccessfulOperation(document.RootElement, "Shiprocket did not confirm the return pickup request.");
        returnRequest.PickupRequested = true;
        returnRequest.ShiprocketStatus = ReadString(ReadData(document.RootElement), "status") ?? "Return pickup requested";
    }

    public async Task<IReadOnlyList<TrackingEvent>> GetTrackingAsync(
        string awb,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(awb))
        {
            throw new ShiprocketException(StatusCodes.Status400BadRequest, "A tracking AWB is required.");
        }

        using var document = await SendJsonAsync(
            HttpMethod.Get,
            $"courier/track/awb/{Uri.EscapeDataString(awb.Trim())}",
            null,
            cancellationToken);
        var trackingData = FindProperty(document.RootElement, "tracking_data") ?? document.RootElement;
        var events = new List<TrackingEvent>();
        var tracks = FindProperty(trackingData, "shipment_track");
        if (tracks is { ValueKind: JsonValueKind.Array })
        {
            foreach (var track in tracks.Value.EnumerateArray())
            {
                var status = ReadString(track, "status", "current_status", "activity");
                if (string.IsNullOrWhiteSpace(status))
                {
                    continue;
                }

                var rawDate = ReadString(track, "date", "date_time", "occurred_at");
                var occurredAt = DateTime.TryParse(
                    rawDate,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var parsedDate)
                    ? parsedDate
                    : DateTime.UtcNow;
                var description = ReadString(track, "activity", "description") ?? status;
                var location = ReadString(track, "location");
                events.Add(new TrackingEvent
                {
                    EventId = $"{status}|{occurredAt:O}|{location}",
                    Status = status,
                    Description = description,
                    Location = location,
                    OccurredAt = occurredAt,
                });
            }
        }

        if (events.Count == 0)
        {
            var status = ReadString(trackingData, "current_status", "shipment_status");
            if (string.IsNullOrWhiteSpace(status) ||
                status.Equals("NA", StringComparison.OrdinalIgnoreCase) ||
                status.Equals("Not Available", StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidResponse("Shiprocket did not return tracking events for this AWB.");
            }
            events.Add(new TrackingEvent
            {
                EventId = $"{status}|{DateTime.UtcNow:O}",
                Status = status,
                Description = status,
                OccurredAt = DateTime.UtcNow,
            });
        }

        return events;
    }

    private async Task<JsonDocument> SendJsonAsync(
        HttpMethod method,
        string route,
        object? body,
        CancellationToken cancellationToken)
    {
        var apiCallId = await audit.BeginCallAsync("orders", route, method.Method, route, cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        var callCompleted = false;
        try
        {
            using var response = await shiprocket.SendAsync(
                method,
                route,
                string.Empty,
                body is null ? null : JsonContent.Create(body),
                cancellationToken);
            await audit.CompleteCallAsync(
                apiCallId,
                (int)response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                cancellationToken);
            callCompleted = true;
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Shiprocket workflow call {Route} failed with status {StatusCode}.",
                    route,
                    (int)response.StatusCode);
                throw new ShiprocketException(
                    StatusCodes.Status502BadGateway,
                    "Shiprocket could not complete the shipping request. Please retry or contact support.");
            }

            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            }
            catch (JsonException exception)
            {
                logger.LogWarning(exception, "Shiprocket returned invalid JSON for {Route}.", route);
                throw InvalidResponse("Shiprocket returned an invalid response.");
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            await audit.FailCallAsync(apiCallId, "timeout", stopwatch.ElapsedMilliseconds, cancellationToken);
            throw new ShiprocketException(StatusCodes.Status504GatewayTimeout, "Shiprocket took too long to respond. Please retry.");
        }
        catch (HttpRequestException exception)
        {
            await audit.FailCallAsync(apiCallId, "network_error", stopwatch.ElapsedMilliseconds, cancellationToken);
            logger.LogWarning(exception, "Shiprocket network request failed for {Route}.", route);
            throw new ShiprocketException(StatusCodes.Status502BadGateway, "Shiprocket is temporarily unavailable. Please retry.");
        }
        catch (ShiprocketException)
        {
            if (!callCompleted)
            {
                await audit.FailCallAsync(apiCallId, "provider_error", stopwatch.ElapsedMilliseconds, cancellationToken);
            }
            throw;
        }
    }

    private static IReadOnlyList<object> ToShiprocketItems(IEnumerable<OrderItem> items) =>
        items.Select(item => (object)new
        {
            name = item.Name,
            sku = item.ProductId,
            units = item.Quantity,
            selling_price = FormatAmount(item.Price),
            discount = "0",
            tax = "0",
            hsn = "",
        }).ToArray();

    private static IEnumerable<JsonElement> FindPickupCandidates(JsonElement root)
    {
        var data = FindProperty(root, "data");
        if (data is not { } value)
        {
            yield break;
        }
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in value.EnumerateArray())
            {
                yield return entry;
            }
            yield break;
        }
        var locations = FindProperty(value, "shipping_address") ?? FindProperty(value, "pickup_locations");
        if (locations is { ValueKind: JsonValueKind.Array })
        {
            foreach (var entry in locations.Value.EnumerateArray())
            {
                yield return entry;
            }
        }
    }

    private static JsonElement ReadData(JsonElement root)
    {
        var data = FindProperty(root, "data");
        if (data is not null)
        {
            return data.Value;
        }

        var response = FindProperty(root, "response");
        return response is not null
            ? FindProperty(response.Value, "data") ?? response.Value
            : root;
    }

    private static JsonElement? FindProperty(JsonElement element, string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        foreach (var property in element.EnumerateObject())
        {
            if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }
        return null;
    }

    private static string? ReadString(JsonElement element, params string[] propertyNames)
    {
        foreach (var propertyName in propertyNames)
        {
            var value = FindProperty(element, propertyName);
            if (value is null)
            {
                continue;
            }
            if (value.Value.ValueKind == JsonValueKind.String)
            {
                return value.Value.GetString();
            }
            if (value.Value.ValueKind == JsonValueKind.Number)
            {
                return value.Value.GetRawText();
            }
        }
        return null;
    }

    private static void EnsureSuccessfulOperation(JsonElement root, string errorMessage)
    {
        var status = ReadString(root, "status", "status_code", "pickup_status");
        if (status is not null &&
            (status.Equals("0", StringComparison.OrdinalIgnoreCase) ||
             status.Equals("false", StringComparison.OrdinalIgnoreCase) ||
             status.Equals("error", StringComparison.OrdinalIgnoreCase) ||
             status.Equals("failed", StringComparison.OrdinalIgnoreCase)))
        {
            throw new ShiprocketException(StatusCodes.Status502BadGateway, errorMessage);
        }
    }

    private static decimal WeightFor(IEnumerable<OrderItem> items) =>
        items.Sum(item => (item.Size == "500g" ? 0.5m : 0.25m) * item.Quantity);

    private static string JoinAddress(string? first, string? second) =>
        string.Join(", ", new[] { first, second }.Where(part => !string.IsNullOrWhiteSpace(part)));

    private static string FormatAmount(decimal amount) =>
        amount.ToString("0.##", CultureInfo.InvariantCulture);

    private static ShiprocketException InvalidResponse(string message) =>
        new(StatusCodes.Status502BadGateway, message);
}
