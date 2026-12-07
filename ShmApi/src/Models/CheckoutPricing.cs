namespace ShmApi.Models;

public class CheckoutPricing
{
    public bool Configured { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal FreeShippingThreshold { get; set; }
    public decimal GstRate { get; set; }
    public bool PricesIncludeGst { get; set; }
    public bool TaxShipping { get; set; }
}