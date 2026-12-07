namespace ShmApi.Data;

public sealed class Product
{
    private Product()
    {
    }

    public Product(string name, decimal price, string? description, string? imageUrl)
    {
        Id = Guid.NewGuid();
        Name = name;
        Price = price;
        Description = description;
        ImageUrl = imageUrl;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
