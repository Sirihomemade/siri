namespace ShmApi.Models;

public class Product
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal Price500 { get; set; }
    public decimal? CompareAt { get; set; }
    public string Image { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Stock { get; set; }
    public int Rating { get; set; } = 5;
    public string Badge { get; set; } = string.Empty;
}