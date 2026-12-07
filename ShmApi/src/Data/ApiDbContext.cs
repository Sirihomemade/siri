using Microsoft.EntityFrameworkCore;

namespace ShmApi.Data;

public sealed class ShmApiDbContext(DbContextOptions<ShmApiDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ShiprocketOrderStatus> ShiprocketOrderStatuses => Set<ShiprocketOrderStatus>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(product => product.Id);
            entity.Property(product => product.Name).HasMaxLength(200).IsRequired();
            entity.Property(product => product.Price).HasPrecision(18, 2);
            entity.Property(product => product.Description).HasMaxLength(2000);
            entity.Property(product => product.ImageUrl).HasMaxLength(2048);
            entity.HasIndex(product => product.Name);
        });

        modelBuilder.Entity<ShiprocketOrderStatus>(entity =>
        {
            entity.ToTable("ShiprocketOrderStatuses");
            entity.HasKey(status => status.StatusCode);
            entity.Property(status => status.StatusCode).ValueGeneratedNever();
            entity.Property(status => status.StatusLabel).HasMaxLength(100).IsRequired();
        });
    }
}
