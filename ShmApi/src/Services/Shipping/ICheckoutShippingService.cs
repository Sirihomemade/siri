using ShmApi.Dtos;
using ShmApi.Models;

namespace ShmApi.Services.Shipping;

public interface ICheckoutShippingService
{
    Task<CheckoutShippingRate?> GetCheapestRateAsync(
        string pickupPincode,
        string country,
        string deliveryPincode,
        decimal declaredValue,
        IReadOnlyCollection<CheckoutItemDto> items,
        StoreShippingSettings settings,
        CancellationToken cancellationToken);
}

public sealed record CheckoutShippingRate(
    string CourierName,
    int CourierCompanyId,
    decimal Amount,
    string? EstimatedDeliveryDays,
    DateTimeOffset? EstimatedDeliveryDate = null);
