namespace ShmApi.Models;

/// <summary>Product details returned by the API.</summary>
public sealed record ProductResponse(
    Guid Id,
    string Name,
    decimal Price,
    string? Description,
    string? ImageUrl,
    DateTimeOffset CreatedAt);
