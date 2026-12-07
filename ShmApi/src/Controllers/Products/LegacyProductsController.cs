using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Products;

[ApiController]
[Route("api/[controller]")]
public class ShmProductsController : ControllerBase
{
    private readonly IStorageService _storage;

    public ShmProductsController(IStorageService storage)
    {
        _storage = storage;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> GetProducts()
    {
        var products = await _storage.GetProductsAsync();
        return Ok(products.Select(p => new ProductDto
        {
            Id = p.Id,
            Name = p.Name,
            Category = p.Category,
            Price = p.Price,
            Price500 = p.Price500,
            CompareAt = p.CompareAt,
            Image = p.Image,
            Description = p.Description,
            Stock = p.Stock,
            Rating = p.Rating,
            Badge = p.Badge
        }).ToList());
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<ProductDto>> GetProduct(string id)
    {
        var products = await _storage.GetProductsAsync();
        var product = products.FirstOrDefault(p => p.Id == id);
        if (product == null) return NotFound(new { error = "Product not found." });

        return Ok(new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Category = product.Category,
            Price = product.Price,
            Price500 = product.Price500,
            CompareAt = product.CompareAt,
            Image = product.Image,
            Description = product.Description,
            Stock = product.Stock,
            Rating = product.Rating,
            Badge = product.Badge
        });
    }

    [HttpPost]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<ProductDto>> CreateProduct([FromBody] ProductDto request)
    {
        var products = await _storage.GetProductsAsync();
        var product = new Product
        {
            Id = request.Id ?? $"p-{Guid.NewGuid().ToString("N").Substring(0, 10)}",
            Name = request.Name,
            Category = request.Category,
            Price = request.Price,
            Price500 = request.Price500,
            CompareAt = request.CompareAt,
            Image = request.Image,
            Description = request.Description,
            Stock = request.Stock,
            Rating = request.Rating,
            Badge = request.Badge
        };
        products.Add(product);
        await _storage.SaveProductsAsync(products);
        return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Category = product.Category,
            Price = product.Price,
            Price500 = product.Price500,
            CompareAt = product.CompareAt,
            Image = product.Image,
            Description = product.Description,
            Stock = product.Stock,
            Rating = product.Rating,
            Badge = product.Badge
        });
    }

    [HttpPut("{id}")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<ProductDto>> UpdateProduct(string id, [FromBody] ProductDto request)
    {
        var products = await _storage.GetProductsAsync();
        var product = products.FirstOrDefault(p => p.Id == id);
        if (product == null) return NotFound(new { error = "Product not found." });

        product.Name = request.Name;
        product.Category = request.Category;
        product.Price = request.Price;
        product.Price500 = request.Price500;
        product.CompareAt = request.CompareAt;
        product.Image = request.Image;
        product.Description = request.Description;
        product.Stock = request.Stock;
        product.Rating = request.Rating;
        product.Badge = request.Badge;

        await _storage.SaveProductsAsync(products);
        return Ok(new ProductDto
        {
            Id = product.Id,
            Name = product.Name,
            Category = product.Category,
            Price = product.Price,
            Price500 = product.Price500,
            CompareAt = product.CompareAt,
            Image = product.Image,
            Description = product.Description,
            Stock = product.Stock,
            Rating = product.Rating,
            Badge = product.Badge
        });
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult> DeleteProduct(string id)
    {
        var products = await _storage.GetProductsAsync();
        var product = products.FirstOrDefault(p => p.Id == id);
        if (product == null) return NotFound(new { error = "Product not found." });

        products.Remove(product);
        await _storage.SaveProductsAsync(products);
        return NoContent();
    }
}
