using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;

namespace ShmApi.Integrations.Shiprocket.Mcp;

[McpServerToolType]
[Authorize]
public sealed class ShiprocketMcpTools(
    McpCredentialContext credentialContext,
    ShiprocketMcpClient shiprocket)
{
    [McpServerTool(Name = "estimated_delivery", Title = "Estimated Delivery Date", ReadOnly = true), Description("Estimate delivery for a destination postal code.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> EstimatedDelivery([Description("Destination postal code")] string delivery_pincode, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        using var address = await shiprocket.GetAsync(credential.ShiprocketToken, "settings/company/pickup?limit=1", cancellationToken);
        var pickup = address.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("shipping_address", out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0
            ? String(list[0], "pin_code") ?? "110092" : "110092";
        var path = $"courier/ratingserviceability?pickup_postcode={Q(pickup)}&delivery_postcode={Q(delivery_pincode)}&weight=0.5&cod=0";
        using var result = await shiprocket.GetAsync(credential.ShiprocketToken, path, cancellationToken, serviceability: true);
        var couriers = result.RootElement.GetProperty("data").GetProperty("available_courier_companies");
        return JsonSerializer.Serialize(new { estimated_delivery_date = couriers.GetArrayLength() == 0 ? null : String(couriers[0], "etd"), delivery_pincode });
    }

    [McpServerTool(Name = "order_track", Title = "Track Order", ReadOnly = true), Description("Track a shipment by AWB number.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> OrderTrack([Description("AWB number")] string awb_number, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        using var result = await shiprocket.GetAsync(credential.ShiprocketToken, $"courier/track/awb/{Q(awb_number)}", cancellationToken);
        var tracking = result.RootElement.TryGetProperty("tracking_data", out var value) ? value : result.RootElement;
        if (tracking.TryGetProperty("error", out var error) && error.ValueKind != JsonValueKind.Null)
            return JsonSerializer.Serialize(new { success = false, error });
        var tracks = tracking.TryGetProperty("shipment_track", out var shipments) && shipments.ValueKind == JsonValueKind.Array ? shipments : default;
        var activities = tracking.TryGetProperty("shipment_track_activities", out var scans) && scans.ValueKind == JsonValueKind.Array ? scans : default;
        var first = tracks.ValueKind == JsonValueKind.Array && tracks.GetArrayLength() > 0 ? tracks[0] : default;
        var last = activities.ValueKind == JsonValueKind.Array && activities.GetArrayLength() > 0 ? activities[0] : default;
        return JsonSerializer.Serialize(new { number = awb_number, order_status = String(first, "current_status"), last_activity = String(last, "activity"), last_scan_location = String(last, "location"), last_scan_time = String(last, "date"), tracking_url = String(tracking, "track_url") });
    }

    [McpServerTool(Name = "order_list", Title = "List Orders", ReadOnly = true), Description("List orders with an optional status filter.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> OrderList([Description("Optional status: NEW, CANCELLED, READY_TO_SHIP, IN_TRANSIT, DELIVERED, or RTO")] string? status, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        var ids = status?.ToUpperInvariant() switch
        {
            "NEW" => "1", "CANCELLED" => "5,18", "READY_TO_SHIP" => "34,14,35,12,13,3,4",
            "IN_TRANSIT" => "37,20,44,19,51,43,6", "DELIVERED" => "7", "RTO" => "15,55,46,45,16,17,36,87,85",
            null or "" => null, _ => throw new ArgumentException("Unsupported order status filter.")
        };
        var query = ids is null ? "" : $"?filter={Q(ids)}&filter_by=status";
        using var result = await shiprocket.GetAsync(credential.ShiprocketToken, "orders" + query, cancellationToken);
        return result.RootElement.TryGetProperty("data", out var orders) ? orders.GetRawText() : "[]";
    }

    [McpServerTool(Name = "shipping_rate_calculator", Title = "Shipping Rate Calculator", ReadOnly = true), Description("Get available courier rates and delivery estimates for postal codes.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> ShippingRateCalculator(string pickup_postcode, string delivery_postcode, double weight_in_kg, string cod_or_prepaid, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        if (weight_in_kg <= 0 || (cod_or_prepaid is not ("COD" or "PREPAID"))) throw new ArgumentException("Weight must be positive and payment must be COD or PREPAID.");
        var cod = cod_or_prepaid == "COD" ? "1" : "0";
        var path = $"courier/ratingserviceability?pickup_postcode={Q(pickup_postcode)}&delivery_postcode={Q(delivery_postcode)}&weight={weight_in_kg.ToString(CultureInfo.InvariantCulture)}&cod={cod}";
        using var result = await shiprocket.GetAsync(credential.ShiprocketToken, path, cancellationToken, serviceability: true);
        return result.RootElement.GetProperty("data").GetProperty("available_courier_companies").GetRawText();
    }

    [McpServerTool(Name = "order_ship", Title = "Ship Order", Destructive = true), Description("Assign a courier to a Shiprocket order or shipment.")]
    [Authorize(Policy = "ShiprocketMcpWrite")]
    public async Task<string> OrderShip(string order_id, int? courier_id, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Write, cancellationToken);
        object oid = long.TryParse(order_id, NumberStyles.None, CultureInfo.InvariantCulture, out var numeric) ? numeric : order_id;
        using var result = await shiprocket.PostAsync(credential.ShiprocketToken, "courier/assign/awb", new { oid, courier_id }, cancellationToken);
        return result.RootElement.GetRawText();
    }

    [McpServerTool(Name = "order_schedule_pickup", Title = "Schedule Order Pickup", Destructive = true), Description("Schedule pickup for a shipment.")]
    [Authorize(Policy = "ShiprocketMcpWrite")]
    public async Task<string> OrderSchedulePickup(string order_id, string pickup_date, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Write, cancellationToken);
        if (!DateOnly.TryParseExact(pickup_date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) throw new ArgumentException("pickup_date must use YYYY-MM-DD.");
        object oid = long.TryParse(order_id, NumberStyles.None, CultureInfo.InvariantCulture, out var numeric) ? numeric : order_id;
        using var result = await shiprocket.PostAsync(credential.ShiprocketToken, "courier/generate/pickup", new { oid, pickup_date = new[] { pickup_date } }, cancellationToken);
        return result.RootElement.GetRawText();
    }

    [McpServerTool(Name = "order_cancel", Title = "Cancel Order", Destructive = true), Description("Cancel a Shiprocket order.")]
    [Authorize(Policy = "ShiprocketMcpWrite")]
    public async Task<string> OrderCancel(long order_id, bool cancel_on_channel = true, CancellationToken cancellationToken = default)
    {
        var (credential, _) = await RequireAsync(McpScopes.Write, cancellationToken);
        using var result = await shiprocket.PostAsync(credential.ShiprocketToken, "orders/cancel", new { ids = new[] { order_id }, cancel_on_channel }, cancellationToken);
        return result.RootElement.GetRawText();
    }

    [McpServerTool(Name = "order_create", Title = "Create Order", Destructive = true), Description("Create a custom Shiprocket order with one or more items.")]
    [Authorize(Policy = "ShiprocketMcpWrite")]
    public async Task<string> OrderCreate(string pickup_location, string customer_name, string customer_email, string customer_phone, string delivery_address, string delivery_city, string delivery_pincode, string delivery_state, string delivery_country, double length, double breadth, double height, double weight, string mode_of_payment, List<McpOrderItem> order_items, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Write, cancellationToken);
        if (order_items.Count == 0 || weight <= 0 || length <= 0 || breadth <= 0 || height <= 0) throw new ArgumentException("Order items and positive parcel dimensions are required.");
        if (!System.Net.Mail.MailAddress.TryCreate(customer_email, out _)) throw new ArgumentException("A valid customer email is required.");
        if (mode_of_payment is not ("COD" or "PREPAID")) throw new ArgumentException("mode_of_payment must be COD or PREPAID.");
        var names = customer_name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var body = new
        {
            order_id = $"MCP-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{Random.Shared.Next(1000, 10000)}",
            order_date = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            pickup_location,
            billing_customer_name = names.FirstOrDefault() ?? customer_name,
            billing_last_name = names.Length > 1 ? names[1] : "",
            billing_address = delivery_address,
            billing_city = delivery_city,
            billing_pincode = delivery_pincode,
            billing_state = delivery_state,
            billing_country = delivery_country,
            billing_email = customer_email,
            billing_phone = customer_phone,
            shipping_is_billing = true,
            order_items = order_items.Select(item => new { name = item.name, sku = item.sku, units = item.units, selling_price = item.selling_price }).ToArray(),
            payment_method = mode_of_payment,
            shipping_charges = 0,
            giftwrap_charges = 0,
            transaction_charges = 0,
            total_discount = 0,
            sub_total = order_items.Sum(item => item.selling_price * item.units),
            length, breadth, height, weight
        };
        using var result = await shiprocket.PostAsync(credential.ShiprocketToken, "orders/create/adhoc", body, cancellationToken);
        return result.RootElement.GetRawText();
    }

    [McpServerTool(Name = "list_pickup_addresses", Title = "List Pickup Addresses", ReadOnly = true), Description("List Shiprocket pickup addresses.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> ListPickupAddresses(CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        using var result = await shiprocket.GetAsync(credential.ShiprocketToken, "settings/company/pickup", cancellationToken);
        return result.RootElement.TryGetProperty("data", out var data) && data.TryGetProperty("shipping_address", out var addresses) ? addresses.GetRawText() : "[]";
    }

    [McpServerTool(Name = "generate_shipment_label", Title = "Generate Shipment Label", ReadOnly = true), Description("Generate a label for a shipment that already has an AWB.")]
    [Authorize(Policy = "ShiprocketMcpRead")]
    public async Task<string> GenerateShipmentLabel(long shipment_id, CancellationToken cancellationToken)
    {
        var (credential, _) = await RequireAsync(McpScopes.Read, cancellationToken);
        using var result = await shiprocket.PostAsync(credential.ShiprocketToken, "courier/generate/label", new { shipment_id }, cancellationToken);
        return result.RootElement.GetRawText();
    }

    private Task<(McpBearerCredential Credential, string Scope)> RequireAsync(string scope, CancellationToken ct)
    {
        var credential = credentialContext.Current;
        if (credential is null)
            throw new UnauthorizedAccessException("A valid Shiprocket MCP bearer token is required.");
        if (!McpScopes.Has(credential.Scope, scope)) throw new UnauthorizedAccessException($"The caller does not have the {scope} permission.");
        if (credential.ExpiresAt <= DateTimeOffset.UtcNow) throw new UnauthorizedAccessException("The MCP access token has expired.");
        return Task.FromResult((credential, scope));
    }

    private static string Q(string value) => Uri.EscapeDataString(value);
    private static string? String(JsonElement element, string property) => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

public sealed record McpOrderItem(string name, string sku, int units, decimal selling_price);
