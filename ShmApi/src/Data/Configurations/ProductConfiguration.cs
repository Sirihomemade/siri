using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShmApi.Models;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id).HasMaxLength(100);
        builder.Property(product => product.Name).HasMaxLength(200).IsRequired();
        builder.Property(product => product.Category).HasMaxLength(100).IsRequired();
        builder.Property(product => product.Price).HasPrecision(18, 2);
        builder.Property(product => product.Price500).HasPrecision(18, 2);
        builder.Property(product => product.CompareAt).HasPrecision(18, 2);
        builder.Property(product => product.Image).HasMaxLength(2048);
        builder.Property(product => product.Description).HasMaxLength(4000);
        builder.Property(product => product.Badge).HasMaxLength(100);
        builder.HasIndex(product => product.Category);
    }
}
