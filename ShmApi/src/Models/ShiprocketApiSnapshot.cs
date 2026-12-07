namespace ShmApi.Models;

public class ShiprocketApiSnapshot
{
    public string RequestKey { get; set; } = string.Empty;
    public string Method { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
    public DateTime FetchedAt { get; set; } = DateTime.UtcNow;
    public object? Payload { get; set; }
}