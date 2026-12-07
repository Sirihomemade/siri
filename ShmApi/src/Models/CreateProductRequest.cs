using System.ComponentModel.DataAnnotations;

namespace ShmApi.Models;

/// <summary>Request payload for creating a product.</summary>
public sealed record CreateProductRequest
{
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    [Range(0.01, 999999.99)]
    public required decimal Price { get; init; }

    [MaxLength(2000)]
    public string? Description { get; init; }

    [Url, MaxLength(2048)]
    public string? ImageUrl { get; init; }
}
