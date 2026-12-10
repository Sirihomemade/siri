using System.Globalization;
using System.Text.Json;
using ShmApi.Dtos;
using ShmApi.Integrations.Shiprocket;
using ShmApi.Models;
using ShiprocketException = ShmApi.Integrations.Shiprocket.ShiprocketApiException;

namespace ShmApi.Services.Shipping;

public sealed class ShiprocketCheckoutShippingService(
    IShiprocketGatewayService shiprocket,
    ILogger<ShiprocketCheckoutShippingService> logger) : ICheckoutShippingService
{
    public async Task<CheckoutShippingRate?> GetCheapestRateAsync(
        string pickupPincode,
        string country,
        string deliveryPincode,
        decimal declaredValue,
        IReadOnlyCollection<CheckoutItemDto> items,
        StoreShippingSettings settings,
        CancellationToken cancellationToken)
    {
        if (!IsIndia(country))
        {
            return null;
        }

        if (!IsValidIndianPincode(deliveryPincode))
        {
            throw new ArgumentException("Enter a valid 6-digit Indian PIN code.", nameof(deliveryPincode));
        }
        if (!IsValidIndianPincode(pickupPincode))
        {
            throw new ArgumentException("The store pickup PIN code is invalid.", nameof(pickupPincode));
        }

        var weight = items.Sum(item =>
            (item.Size == "500g" ? 0.5m : 0.25m) * item.Quantity);
        if (!IsValidPackageDimension(settings.PackageLengthCm) ||
            !IsValidPackageDimension(settings.PackageBreadthCm) ||
            !IsValidPackageDimension(settings.PackageHeightCm))
        {
            throw new ShiprocketException(
                StatusCodes.Status503ServiceUnavailable,
                "The store has not configured package dimensions for shipping.");
        }

        var query = QueryString.Create(new Dictionary<string, string?>
        {
            ["pickup_postcode"] = pickupPincode,
            ["delivery_postcode"] = deliveryPincode,
            ["cod"] = "0",
            ["weight"] = weight.ToString("0.###", CultureInfo.InvariantCulture),
            ["declared_value"] = declaredValue.ToString("0.##", CultureInfo.InvariantCulture),
            ["length"] = settings.PackageLengthCm.ToString("0.##", CultureInfo.InvariantCulture),
            ["breadth"] = settings.PackageBreadthCm.ToString("0.##", CultureInfo.InvariantCulture),
            ["height"] = settings.PackageHeightCm.ToString("0.##", CultureInfo.InvariantCulture),
        }).Value!;

        HttpResponseMessage response;
        try
        {
            response = await shiprocket.SendAsync(
                HttpMethod.Get,
                "courier/serviceability/",
                query,
                null,
                cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ShiprocketException(
                StatusCodes.Status504GatewayTimeout,
                "Shipping rates could not be calculated in time. Please try again.");
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Shiprocket shipping-rate request failed.");
            throw new ShiprocketException(
                StatusCodes.Status502BadGateway,
                "Shipping rates are temporarily unavailable. Please try again.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Shiprocket serviceability request failed with status {StatusCode}.",
                    (int)response.StatusCode);
                throw new ShiprocketException(
                    StatusCodes.Status502BadGateway,
                    "Shipping rates are temporarily unavailable. Please try again.");
            }

            using var document = await ReadResponseAsync(response, cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("data", out var data) ||
                data.ValueKind != JsonValueKind.Object ||
                !data.TryGetProperty("available_courier_companies", out var couriers) ||
                couriers.ValueKind != JsonValueKind.Array)
            {
                throw new ShiprocketException(
                    StatusCodes.Status502BadGateway,
                    "Shiprocket returned an invalid shipping-rate response.");
            }

            var courierResults = couriers.EnumerateArray().ToArray();
            if (courierResults.Any(courier => courier.ValueKind != JsonValueKind.Object))
            {
                throw new ShiprocketException(
                    StatusCodes.Status502BadGateway,
                    "Shiprocket returned an invalid shipping-rate response.");
            }

            var serviceableCouriers = courierResults
                .Where(courier => ReadServiceability(courier) != false)
                .Select(courier => new CourierCandidate(
                    ReadAmount(courier, "freight_charge") ?? ReadAmount(courier, "rate"),
                    ReadInteger(courier, "courier_company_id"),
                    ReadString(courier, "courier_name"),
                    ReadValueText(courier, "estimated_delivery_days") ?? ReadValueText(courier, "etd"),
                    ReadEstimatedDeliveryDays(courier),
                    ReadAmount(courier, "rating") ?? ReadAmount(courier, "courier_rating"),
                    ReadAmount(courier, "delivery_performance"),
                    ReadEstimatedDeliveryDate(courier)))
                .ToArray();

            var available = serviceableCouriers
                .Where(option => option.Amount is >= 0 && option.CourierCompanyId is > 0)
                .OrderBy(option => option.Amount)
                .ThenBy(option => option.EstimatedDays ?? decimal.MaxValue)
                .ThenByDescending(option => option.Rating ?? decimal.MinValue)
                .ThenByDescending(option => option.DeliveryPerformance ?? decimal.MinValue)
                .ThenBy(option => option.CourierCompanyId)
                .FirstOrDefault();

            if (available is null)
            {
                return serviceableCouriers.Length == 0
                    ? null
                    : throw new ShiprocketException(
                        StatusCodes.Status502BadGateway,
                        "Shiprocket did not return a usable shipping rate.");
            }

            return new CheckoutShippingRate(
                available.CourierName ?? $"Courier {available.CourierCompanyId}",
                available.CourierCompanyId!.Value,
                Math.Round(available.Amount!.Value, 2, MidpointRounding.AwayFromZero),
                available.EstimatedDeliveryDays,
                available.EstimatedDeliveryDate);
        }
    }

    public static bool IsValidIndianPincode(string pincode) =>
        !string.IsNullOrEmpty(pincode) &&
        pincode.Length == 6 &&
        pincode.All(character => character is >= '0' and <= '9');

    private static bool IsIndia(string country) =>
        country.Trim().Equals("India", StringComparison.OrdinalIgnoreCase) ||
        country.Trim().Equals("IN", StringComparison.OrdinalIgnoreCase);

    private static bool IsValidPackageDimension(decimal value) => value is > 0 and <= 200;

    private static int? ReadInteger(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        return value.ValueKind == JsonValueKind.String &&
               int.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out number)
            ? number
            : null;
    }

    private static decimal? ReadAmount(JsonElement courier, string propertyName)
    {
        if (!courier.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var amount))
        {
            return amount;
        }

        return value.ValueKind == JsonValueKind.String &&
               decimal.TryParse(
                   value.GetString(),
                   NumberStyles.Number,
                   CultureInfo.InvariantCulture,
                   out amount)
            ? amount
            : null;
    }

    private static bool? ReadServiceability(JsonElement courier)
    {
        bool? serviceable = null;
        foreach (var propertyName in new[] { "is_serviceable", "serviceable", "is_available", "available" })
        {
            if (!courier.TryGetProperty(propertyName, out var value))
            {
                continue;
            }

            if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                if (!value.GetBoolean())
                {
                    return false;
                }
                serviceable = true;
            }
            else if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number is 0 or 1)
            {
                if (number == 0)
                {
                    return false;
                }
                serviceable = true;
            }
            else if (value.ValueKind == JsonValueKind.String)
            {
                bool? parsed = value.GetString()?.Trim().ToLowerInvariant() switch
                {
                    "true" or "yes" or "1" or "available" or "serviceable" => true,
                    "false" or "no" or "0" or "unavailable" or "not serviceable" => false,
                    _ => null,
                };
                if (parsed == false)
                {
                    return false;
                }
                if (parsed == true)
                {
                    serviceable = true;
                }
            }
        }

        return serviceable;
    }

    private static decimal? ReadEstimatedDeliveryDays(JsonElement courier)
    {
        var days = ReadAmount(courier, "estimated_delivery_days");
        if (days.HasValue)
        {
            return NormalizeEtaDays(days.Value);
        }

        var daysText = ReadValueText(courier, "estimated_delivery_days");
        var parsedDays = ReadLeadingNumber(daysText);
        if (parsedDays.HasValue)
        {
            return NormalizeEtaDays(parsedDays.Value);
        }

        var etd = ReadValueText(courier, "etd") ?? ReadValueText(courier, "estimated_delivery_date");
        if (DateTimeOffset.TryParse(
                etd,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var estimatedDate))
        {
            return NormalizeEtaDays(Math.Max(0, (estimatedDate.UtcDateTime.Date - DateTime.UtcNow.Date).Days));
        }

        var parsedEtdDays = ReadLeadingNumber(etd);
        return parsedEtdDays.HasValue ? NormalizeEtaDays(parsedEtdDays.Value) : null;
    }

    private static decimal? NormalizeEtaDays(decimal days) => days is >= 0 and <= 365 ? days : null;

    private static decimal? ReadLeadingNumber(string? value)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var numericLength = text.TakeWhile(character => char.IsDigit(character) || character == '.').Count();
        return numericLength > 0 &&
               decimal.TryParse(
                   text[..numericLength],
                   NumberStyles.Number,
                   CultureInfo.InvariantCulture,
                   out var estimatedDays)
            ? estimatedDays
            : null;
    }

    private static DateTimeOffset? ReadEstimatedDeliveryDate(JsonElement courier)
    {
        var etd = ReadValueText(courier, "etd") ?? ReadValueText(courier, "estimated_delivery_date");
        if (DateTimeOffset.TryParse(
                etd,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var estimatedDate))
        {
            return estimatedDate;
        }

        var estimatedDays = ReadEstimatedDeliveryDays(courier);
        return estimatedDays.HasValue
            ? new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(Math.Ceiling((double)estimatedDays.Value))
            : null;
    }

    private static string? ReadValueText(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    private static string? ReadString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private sealed record CourierCandidate(
        decimal? Amount,
        int? CourierCompanyId,
        string? CourierName,
        string? EstimatedDeliveryDays,
        decimal? EstimatedDays,
        decimal? Rating,
        decimal? DeliveryPerformance,
        DateTimeOffset? EstimatedDeliveryDate);

    private static async Task<JsonDocument> ReadResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException)
        {
            throw new ShiprocketException(
                StatusCodes.Status502BadGateway,
                "Shiprocket returned an invalid shipping-rate response.");
        }
    }
}
