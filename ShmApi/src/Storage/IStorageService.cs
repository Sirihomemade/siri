using ShmApi.Models;

namespace ShmApi.Services;

public interface IStorageService
{
    Task<List<Product>> GetProductsAsync();
    Task SaveProductsAsync(List<Product> products);
    Task<List<Customer>> GetCustomersAsync();
    Task SaveCustomersAsync(List<Customer> customers);
    Task<List<Order>> GetOrdersAsync();
    Task SaveOrdersAsync(List<Order> orders);
    Task<List<Payment>> GetPaymentsAsync();
    Task SavePaymentsAsync(List<Payment> payments);
    Task<PaymentOrderCommitResult> CommitPaidOrderAsync(string gatewayOrderId, string paymentId, Order order);
    Task<CheckoutPricing> GetCheckoutPricingAsync();
    Task SaveCheckoutPricingAsync(CheckoutPricing pricing);
    Task<List<SupportTicket>> GetSupportTicketsAsync();
    Task SaveSupportTicketsAsync(List<SupportTicket> tickets);
    Task<List<ProductSearch>> GetProductSearchesAsync();
    Task SaveProductSearchesAsync(List<ProductSearch> searches);
    Task<List<ShiprocketApiSnapshot>> GetShiprocketApiSnapshotsAsync();
    Task SaveShiprocketApiSnapshotsAsync(List<ShiprocketApiSnapshot> snapshots);
    Task<StorefrontAnnouncement> GetStorefrontAnnouncementAsync();
    Task SaveStorefrontAnnouncementAsync(StorefrontAnnouncement announcement);
    Task<StorefrontFooterSettings> GetStorefrontFooterSettingsAsync();
    Task SaveStorefrontFooterSettingsAsync(StorefrontFooterSettings settings);
    Task<StoreShippingSettings> GetStoreShippingSettingsAsync();
    Task SaveStoreShippingSettingsAsync(StoreShippingSettings settings);
    Task InitializeAsync();
    Task<bool> HealthCheckAsync();
}

public enum PaymentOrderCommitStatus
{
    Created,
    AlreadyCreated,
    PaymentNotFound,
    PaymentStateConflict,
    OrderIdConflict,
    InventoryUnavailable
}

public sealed record PaymentOrderCommitResult(PaymentOrderCommitStatus Status, Order? Order);