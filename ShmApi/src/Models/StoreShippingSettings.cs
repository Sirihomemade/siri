namespace ShmApi.Models;

public sealed class StoreShippingSettings
{
    public bool CustomerReturnsEnabled { get; set; }
    public int ReturnWindowDays { get; set; } = 7;
    public string PickupPincode { get; set; } = "560015";
    public decimal PackageLengthCm { get; set; }
    public decimal PackageBreadthCm { get; set; }
    public decimal PackageHeightCm { get; set; }
}
