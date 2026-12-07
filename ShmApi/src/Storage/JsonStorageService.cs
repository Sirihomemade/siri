using ShmApi.Models;

namespace ShmApi.Services;

public class JsonStorageService : IStorageService
{
    private readonly string _dataPath;
    private List<Product> _products = new();
    private List<Customer> _customers = new();
    private List<Order> _orders = new();
    private List<Payment> _payments = new();
    private CheckoutPricing _checkoutPricing = new();
    private List<SupportTicket> _supportTickets = new();
    private List<ProductSearch> _productSearches = new();
    private List<ShiprocketApiSnapshot> _shiprocketApiSnapshots = new();
    private StorefrontAnnouncement _storefrontAnnouncement = new();
    private StorefrontFooterSettings _storefrontFooterSettings = new();

    public JsonStorageService(IConfiguration configuration)
    {
        _dataPath = configuration["DATA_FILE"] ?? Path.Combine(Directory.GetCurrentDirectory(), "data.json");
    }

    public async Task InitializeAsync()
    {
        var storageExists = File.Exists(_dataPath);
        var storageChanged = false;
        if (storageExists)
        {
            var json = await File.ReadAllTextAsync(_dataPath);
            StorageData? data;
            try
            {
                data = System.Text.Json.JsonSerializer.Deserialize<StorageData>(
                    json,
                    new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (System.Text.Json.JsonException exception)
            {
                throw new InvalidDataException(
                    $"The JSON storage file '{_dataPath}' is invalid and was not changed.",
                    exception);
            }

            if (data is null)
            {
                throw new InvalidDataException(
                    $"The JSON storage file '{_dataPath}' did not contain a valid storage document.");
            }

            _products = data.Products ?? new();
            _customers = data.Customers ?? new();
            _orders = data.Orders ?? new();
            _payments = data.Payments ?? new();
            _checkoutPricing = data.CheckoutPricing ?? new CheckoutPricing();
            _supportTickets = data.SupportTickets ?? new();
            _productSearches = data.ProductSearches ?? new();
            _shiprocketApiSnapshots = data.ShiprocketApiSnapshots ?? new();
            _storefrontAnnouncement = data.StorefrontAnnouncement ?? new StorefrontAnnouncement();
            _storefrontFooterSettings = data.StorefrontFooterSettings ?? new StorefrontFooterSettings();
            if (string.Equals(_storefrontAnnouncement.BackgroundColor, "#617862", StringComparison.OrdinalIgnoreCase))
            {
                _storefrontAnnouncement.BackgroundColor = "#557b3e";
                storageChanged = true;
            }

            var oldDefaultAppearance = _storefrontAnnouncement.Enabled &&
                _storefrontAnnouncement.Height == 34 &&
                _storefrontAnnouncement.SpeedSeconds == 24 &&
                string.Equals(_storefrontAnnouncement.BackgroundColor, "#557b3e", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_storefrontAnnouncement.TextColor, "#f7f8f3", StringComparison.OrdinalIgnoreCase) &&
                _storefrontAnnouncement.FontSize == 10;
            var oldDefaultItem = oldDefaultAppearance &&
                _storefrontAnnouncement.Items is { Count: 1 } &&
                _storefrontAnnouncement.Items[0] is
                {
                    Id: "welcome",
                    Text: "Traditional sweets & pickles, made with care · Complimentary shipping over ₹999",
                    Image: "",
                    Link: ""
                };
            if (oldDefaultItem)
            {
                _storefrontAnnouncement = new StorefrontAnnouncement();
                storageChanged = true;
            }

            var oldDefaultPresentation = _storefrontAnnouncement.Enabled &&
                (_storefrontAnnouncement.Height == 58 && _storefrontAnnouncement.FontSize == 14 ||
                 _storefrontAnnouncement.Height == 46 && _storefrontAnnouncement.FontSize == 13) &&
                _storefrontAnnouncement.SpeedSeconds == 42 &&
                string.Equals(_storefrontAnnouncement.BackgroundColor, "#173d21", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_storefrontAnnouncement.TextColor, "#f8f2d8", StringComparison.OrdinalIgnoreCase) &&
                _storefrontAnnouncement.Items is { Count: 4 } &&
                _storefrontAnnouncement.Items[0] is { Id: "care", Text: "Traditional sweets & pickles, made with care", Image: "", Link: "" } &&
                _storefrontAnnouncement.Items[1] is { Id: "shipping", Text: "Free shipping over ₹999", Image: "", Link: "" } &&
                _storefrontAnnouncement.Items[2] is { Id: "homemade", Text: "Pure & Homemade", Image: "", Link: "" } &&
                _storefrontAnnouncement.Items[3] is { Id: "tradition", Text: "Taste the Tradition", Image: "", Link: "" };
            if (oldDefaultPresentation)
            {
                _storefrontAnnouncement.Height = 46;
                _storefrontAnnouncement.FontSize = 11;
                storageChanged = true;
            }
        }

        // Seed products if empty
        if (!_products.Any())
        {
            _products = SeedProducts();
            storageExists = false;
        }

        // Only set default pricing if not already loaded from file
        if (!_checkoutPricing.Configured)
        {
            _checkoutPricing = new CheckoutPricing
            {
                Configured = false,
                DeliveryFee = 0,
                FreeShippingThreshold = 999,
                GstRate = 0,
                PricesIncludeGst = false,
                TaxShipping = false
            };
        }

        if (!_products.Any())
        {
            throw new InvalidOperationException("Product seed data could not be initialized.");
        }

        if (!storageExists || storageChanged)
        {
            await SaveAsync();
        }
    }

    public Task<bool> HealthCheckAsync() => Task.FromResult(true);

    public Task<List<Product>> GetProductsAsync() => Task.FromResult(_products);
    public Task SaveProductsAsync(List<Product> products) { _products = products; return SaveAsync(); }

    public Task<List<Customer>> GetCustomersAsync() => Task.FromResult(_customers);
    public Task SaveCustomersAsync(List<Customer> customers) { _customers = customers; return SaveAsync(); }

    public Task<List<Order>> GetOrdersAsync() => Task.FromResult(_orders);
    public Task SaveOrdersAsync(List<Order> orders) { _orders = orders; return SaveAsync(); }

    public Task<List<Payment>> GetPaymentsAsync() => Task.FromResult(_payments);
    public Task SavePaymentsAsync(List<Payment> payments) { _payments = payments; return SaveAsync(); }

    public Task<CheckoutPricing> GetCheckoutPricingAsync() => Task.FromResult(_checkoutPricing);
    public Task SaveCheckoutPricingAsync(CheckoutPricing pricing) { _checkoutPricing = pricing; return SaveAsync(); }

    public Task<List<SupportTicket>> GetSupportTicketsAsync() => Task.FromResult(_supportTickets);
    public Task SaveSupportTicketsAsync(List<SupportTicket> tickets) { _supportTickets = tickets; return SaveAsync(); }

    public Task<List<ProductSearch>> GetProductSearchesAsync() => Task.FromResult(_productSearches);
    public Task SaveProductSearchesAsync(List<ProductSearch> searches) { _productSearches = searches; return SaveAsync(); }

    public Task<List<ShiprocketApiSnapshot>> GetShiprocketApiSnapshotsAsync() => Task.FromResult(_shiprocketApiSnapshots);
    public Task SaveShiprocketApiSnapshotsAsync(List<ShiprocketApiSnapshot> snapshots) { _shiprocketApiSnapshots = snapshots; return SaveAsync(); }
    public Task<StorefrontAnnouncement> GetStorefrontAnnouncementAsync() => Task.FromResult(_storefrontAnnouncement);
    public Task SaveStorefrontAnnouncementAsync(StorefrontAnnouncement announcement) { _storefrontAnnouncement = announcement; return SaveAsync(); }
    public Task<StorefrontFooterSettings> GetStorefrontFooterSettingsAsync() => Task.FromResult(_storefrontFooterSettings);
    public Task SaveStorefrontFooterSettingsAsync(StorefrontFooterSettings settings) { _storefrontFooterSettings = settings; return SaveAsync(); }

    private async Task SaveAsync()
    {
        var data = new StorageData
        {
            Products = _products,
            Customers = _customers,
            Orders = _orders,
            Payments = _payments,
            CheckoutPricing = _checkoutPricing,
            SupportTickets = _supportTickets,
            ProductSearches = _productSearches,
            ShiprocketApiSnapshots = _shiprocketApiSnapshots,
            StorefrontAnnouncement = _storefrontAnnouncement,
            StorefrontFooterSettings = _storefrontFooterSettings
        };

        var json = System.Text.Json.JsonSerializer.Serialize(data, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
        var dir = Path.GetDirectoryName(_dataPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        var tmpPath = _dataPath + ".tmp";
        await File.WriteAllTextAsync(tmpPath, json);
        File.Move(tmpPath, _dataPath, overwrite: true);
    }

    private static List<Product> SeedProducts()
    {
        return new List<Product>
        {
            new() { Id = "sweet-tiramisu", Name = "Tiramisu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/29707921/pexels-photo-29707921.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Coffee-soaked layers finished with a delicate dusting of cocoa.", Stock = 24, Rating = 5, Badge = "Bestseller" },
            new() { Id = "sweet-apricot-delight", Name = "Apricot Delight", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/4963778/pexels-photo-4963778.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "A bright, fruity dessert inspired by ripe apricots.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-ragi-ghee-laddu", Name = "Ragi Ghee Laddu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/8659010/pexels-photo-8659010.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Nutty ragi roasted with ghee and shaped into a traditional laddu.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-coconut-ghee-laddu", Name = "Coconut Ghee Laddu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/34153203/pexels-photo-34153203.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Coconut and rich ghee come together in a soft, fragrant laddu.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-rava-ghee-laddu", Name = "Rava Ghee Laddu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/34153206/pexels-photo-34153206.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Roasted rava, ghee, and a touch of sweetness in every bite.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-nippattu", Name = "Nippattu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/40867610/pexels-photo-40867610.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "A crisp, savoury South Indian snack with a gently spiced crunch.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-kaaralu", Name = "Kaaralu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/9807276/pexels-photo-9807276.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Crunchy, savoury bites seasoned with a traditional spice blend.", Stock = 24, Rating = 5 },
            new() { Id = "sweet-motichoor-laddu", Name = "Motichoor Laddu", Category = "Sweets", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/5878321/pexels-photo-5878321.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Delicate golden boondi pearls shaped into a festive classic.", Stock = 24, Rating = 5 },
            new() { Id = "veg-amla-pickle", Name = "Amla Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/8599636/pexels-photo-8599636.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Tangy amla preserved with oil and warming spices.", Stock = 24, Rating = 5 },
            new() { Id = "veg-red-chilli-pickle", Name = "Red Chilli Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/7812134/pexels-photo-7812134.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Red chillies packed with a bold, savoury pickle masala.", Stock = 24, Rating = 5 },
            new() { Id = "veg-mango-pickle", Name = "Mango Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/11584813/pexels-photo-11584813.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Traditional mango pickle with a tangy, spiced finish.", Stock = 24, Rating = 5, Badge = "Bestseller" },
            new() { Id = "veg-lemon-pickle", Name = "Lemon Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/39328842/pexels-photo-39328842.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Bright lemon pieces cured with fragrant Indian spices.", Stock = 24, Rating = 5 },
            new() { Id = "veg-gongura-pickle", Name = "Gongura Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/8599636/pexels-photo-8599636.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "A tangy Andhra-style pickle made with gongura leaves.", Stock = 24, Rating = 5 },
            new() { Id = "veg-drumstick-pickle", Name = "Drumstick Pickle", Category = "Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/39328842/pexels-photo-39328842.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Tender drumstick pieces preserved in a bold, spiced oil.", Stock = 24, Rating = 5 },
            new() { Id = "nonveg-boneless-chicken-pickle", Name = "Boneless Chicken Pickle", Category = "Non-Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/29684985/pexels-photo-29684985.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Boneless chicken in a rich, aromatic pickle masala.", Stock = 24, Rating = 5 },
            new() { Id = "nonveg-chicken-pickle", Name = "Chicken Pickle", Category = "Non-Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/4224304/pexels-photo-4224304.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "A hearty chicken pickle with a savoury, spicy finish.", Stock = 24, Rating = 5 },
            new() { Id = "nonveg-mutton-pickle", Name = "Mutton Pickle", Category = "Non-Veg Pickles", Price = 100, Price500 = 200, Image = "https://images.pexels.com/photos/28674568/pexels-photo-28674568.jpeg?auto=compress&cs=tinysrgb&w=900", Description = "Tender mutton preserved with a robust blend of spices.", Stock = 24, Rating = 5 },
        };
    }

    private class StorageData
    {
        public List<Product> Products { get; set; } = new();
        public List<Customer> Customers { get; set; } = new();
        public List<Order> Orders { get; set; } = new();
        public List<Payment> Payments { get; set; } = new();
        public CheckoutPricing CheckoutPricing { get; set; } = new();
        public List<SupportTicket> SupportTickets { get; set; } = new();
        public List<ProductSearch> ProductSearches { get; set; } = new();
        public List<ShiprocketApiSnapshot> ShiprocketApiSnapshots { get; set; } = new();
        public StorefrontAnnouncement StorefrontAnnouncement { get; set; } = new();
        public StorefrontFooterSettings StorefrontFooterSettings { get; set; } = new();
    }
}
