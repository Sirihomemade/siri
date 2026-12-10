using ShmApi.Models;

namespace ShmApi.Services.Shipping;

public interface IShiprocketOrderWorkflowService
{
    Task<PickupLocation> GetPickupLocationAsync(string pincode, CancellationToken cancellationToken);
    Task CreateForwardOrderAsync(
        Order order,
        StoreShippingSettings settings,
        PickupLocation pickupLocation,
        CancellationToken cancellationToken);
    Task AssignForwardCourierAsync(Order order, CancellationToken cancellationToken);
    Task RequestForwardPickupAsync(Order order, CancellationToken cancellationToken);
    Task CreateReturnOrderAsync(
        Order order,
        StoreShippingSettings settings,
        PickupLocation pickupLocation,
        CancellationToken cancellationToken);
    Task AssignReturnCourierAsync(Order order, CancellationToken cancellationToken);
    Task RequestReturnPickupAsync(Order order, CancellationToken cancellationToken);
    Task<IReadOnlyList<TrackingEvent>> GetTrackingAsync(string awb, CancellationToken cancellationToken);
}

public sealed record PickupLocation(
    string Name,
    string Pincode,
    string LocationId,
    string ContactName,
    string Email,
    string Phone,
    string Address,
    string Address2,
    string City,
    string State,
    string Country);
