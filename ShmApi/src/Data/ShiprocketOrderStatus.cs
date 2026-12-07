namespace ShmApi.Data;

/// <summary>Reference label for a Shiprocket order status code.</summary>
public sealed class ShiprocketOrderStatus
{
    public short StatusCode { get; set; }

    public string StatusLabel { get; set; } = string.Empty;
}
