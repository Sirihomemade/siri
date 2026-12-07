using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ShmApi.Models;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class CheckoutPricingConfiguration : IEntityTypeConfiguration<CheckoutPricing>
{
    public void Configure(EntityTypeBuilder<CheckoutPricing> builder)
    {
        builder.ToTable("CheckoutPricing");
        builder.Property<int>("Id").ValueGeneratedNever();
        builder.HasKey("Id");
        builder.HasData(new
        {
            Id = 1,
            Configured = false,
            DeliveryFee = 0m,
            FreeShippingThreshold = 999m,
            GstRate = 0m,
            PricesIncludeGst = false,
            TaxShipping = false
        });
    }
}

public sealed class ProductSearchConfiguration : IEntityTypeConfiguration<ProductSearch>
{
    public void Configure(EntityTypeBuilder<ProductSearch> builder)
    {
        builder.ToTable("ProductSearches");
        builder.HasKey(search => new { search.ProductId, search.VisitorHash, search.SearchTerm });
        builder.Property(search => search.ProductId).HasMaxLength(100);
        builder.Property(search => search.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(search => search.SearchDate).HasMaxLength(32).IsRequired();
        builder.Property(search => search.VisitorHash).HasMaxLength(128);
        builder.Property(search => search.SearchTerm).HasMaxLength(256);
        builder.Property(search => search.LastSearchedAt).HasMaxLength(64).IsRequired();
    }
}

public sealed class ShiprocketApiSnapshotConfiguration : IEntityTypeConfiguration<ShiprocketApiSnapshot>
{
    public void Configure(EntityTypeBuilder<ShiprocketApiSnapshot> builder)
    {
        builder.ToTable("ShiprocketApiSnapshots");
        builder.HasKey(snapshot => snapshot.RequestKey);
        builder.Property(snapshot => snapshot.RequestKey).HasMaxLength(256);
        builder.Property(snapshot => snapshot.Method).HasMaxLength(16).IsRequired();
        builder.Property(snapshot => snapshot.Route).HasMaxLength(512).IsRequired();
        builder.Property(snapshot => snapshot.ResourceType).HasMaxLength(128).IsRequired();
        builder.Property(snapshot => snapshot.Payload)
            .HasConversion(JsonValueConverter.Create<object>())
            .HasColumnType("nvarchar(max)");
        builder.HasIndex(snapshot => snapshot.FetchedAt);
    }
}

internal static class JsonValueConverter
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);

    public static ValueConverter<T?, string?> Create<T>()
        where T : class =>
        new(
            value => value == null ? null : JsonSerializer.Serialize(value, SerializerOptions),
            value => value == null ? null : JsonSerializer.Deserialize<T>(value, SerializerOptions));
}
