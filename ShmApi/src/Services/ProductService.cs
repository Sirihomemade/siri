using Microsoft.EntityFrameworkCore;
using ShmApi.Data;
using ShmApi.Models;

namespace ShmApi.Services;

public sealed class ProductService(ShmApiDbContext dbContext) : IProductService
{
    public async Task<IReadOnlyList<ProductResponse>> GetAllAsync(
        CancellationToken cancellationToken)
    {
        return await dbContext.Products
            .AsNoTracking()
            .OrderBy(product => product.Name)
            .Select(product => new ProductResponse(
                product.Id,
                product.Name,
                product.Price,
                product.Description,
                product.ImageUrl,
                product.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductResponse?> GetByIdAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        return await dbContext.Products
            .AsNoTracking()
            .Where(product => product.Id == id)
            .Select(product => new ProductResponse(
                product.Id,
                product.Name,
                product.Price,
                product.Description,
                product.ImageUrl,
                product.CreatedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<ProductResponse> CreateAsync(
        CreateProductRequest request,
        CancellationToken cancellationToken)
    {
        var product = new ShmApi.Data.Product(
            request.Name.Trim(),
            request.Price,
            request.Description?.Trim(),
            request.ImageUrl);

        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new ProductResponse(
            product.Id,
            product.Name,
            product.Price,
            product.Description,
            product.ImageUrl,
            product.CreatedAt);
    }
}
