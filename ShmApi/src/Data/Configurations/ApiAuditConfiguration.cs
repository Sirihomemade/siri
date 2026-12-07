using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shm.Infrastructure.Database.Entities;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class RazorpayApiCategoryConfiguration : IEntityTypeConfiguration<RazorpayApiCategory>
{
    public void Configure(EntityTypeBuilder<RazorpayApiCategory> builder)
    {
        builder.ToTable("RazorpayApiCategories");
        builder.HasKey(category => category.CategoryKey);
        builder.Property(category => category.CategoryKey).HasMaxLength(64);
        builder.Property(category => category.DisplayName).HasMaxLength(120).IsRequired();
        builder.HasData(
            new RazorpayApiCategory { CategoryKey = "api", DisplayName = "Razorpay REST API" },
            new RazorpayApiCategory { CategoryKey = "oauth", DisplayName = "Razorpay OAuth API" });
    }
}

public sealed class RazorpayApiCallConfiguration : IEntityTypeConfiguration<RazorpayApiCall>
{
    public void Configure(EntityTypeBuilder<RazorpayApiCall> builder)
    {
        builder.ToTable("RazorpayApiCalls");
        builder.HasKey(call => call.ApiCallId);
        builder.Property(call => call.ApiCallId).ValueGeneratedOnAdd();
        builder.Property(call => call.CategoryKey).HasMaxLength(64).IsRequired();
        builder.Property(call => call.HttpMethod).HasMaxLength(10).IsRequired();
        builder.Property(call => call.UpstreamRoute).HasMaxLength(512).IsRequired();
        builder.Property(call => call.StartedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(call => call.CompletedAtUtc).HasColumnType("datetime2(3)");
        builder.Property(call => call.HttpStatusCode).HasColumnType("smallint");
        builder.Property(call => call.ErrorCode).HasMaxLength(64);
        builder.HasOne(call => call.Category)
            .WithMany(category => category.Calls)
            .HasForeignKey(call => call.CategoryKey)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(call => new { call.CategoryKey, call.StartedAtUtc })
            .HasDatabaseName("IX_RazorpayApiCalls_Category_StartedAt");
    }
}

public sealed class ShiprocketApiCategoryConfiguration : IEntityTypeConfiguration<ShiprocketApiCategory>
{
    public void Configure(EntityTypeBuilder<ShiprocketApiCategory> builder)
    {
        builder.ToTable("ShiprocketApiCategories");
        builder.HasKey(category => category.CategoryKey);
        builder.Property(category => category.CategoryKey).HasMaxLength(64);
        builder.Property(category => category.DisplayName).HasMaxLength(120).IsRequired();
        builder.HasData(
            new ShiprocketApiCategory { CategoryKey = "authentication", DisplayName = "Authentication API" },
            new ShiprocketApiCategory { CategoryKey = "create-update-order", DisplayName = "Create Or Update Order" },
            new ShiprocketApiCategory { CategoryKey = "couriers", DisplayName = "Couriers" },
            new ShiprocketApiCategory { CategoryKey = "orders", DisplayName = "Orders" },
            new ShiprocketApiCategory { CategoryKey = "return-exchange-orders", DisplayName = "Return & Exchange Orders" },
            new ShiprocketApiCategory { CategoryKey = "shipments", DisplayName = "Shipments" },
            new ShiprocketApiCategory { CategoryKey = "labels-manifests-invoice", DisplayName = "Labels | Manifests | Invoice" },
            new ShiprocketApiCategory { CategoryKey = "wrapper", DisplayName = "Wrapper API" },
            new ShiprocketApiCategory { CategoryKey = "ndr", DisplayName = "NDR" },
            new ShiprocketApiCategory { CategoryKey = "tracking", DisplayName = "Tracking" },
            new ShiprocketApiCategory { CategoryKey = "pickup-addresses", DisplayName = "Pickup Addresses" },
            new ShiprocketApiCategory { CategoryKey = "hyperlocal", DisplayName = "Hyperlocal" },
            new ShiprocketApiCategory { CategoryKey = "international", DisplayName = "International" },
            new ShiprocketApiCategory { CategoryKey = "account", DisplayName = "Account" },
            new ShiprocketApiCategory { CategoryKey = "products", DisplayName = "Products" },
            new ShiprocketApiCategory { CategoryKey = "listings", DisplayName = "Listings" },
            new ShiprocketApiCategory { CategoryKey = "channels", DisplayName = "Channels" },
            new ShiprocketApiCategory { CategoryKey = "inventory", DisplayName = "Inventory" },
            new ShiprocketApiCategory { CategoryKey = "countries", DisplayName = "Countries" },
            new ShiprocketApiCategory { CategoryKey = "statement-details", DisplayName = "Statement Details" },
            new ShiprocketApiCategory { CategoryKey = "discrepancy-details", DisplayName = "Discrepancy Details" },
            new ShiprocketApiCategory { CategoryKey = "file-imports", DisplayName = "File Imports" });
    }
}

public sealed class ShiprocketApiCallConfiguration : IEntityTypeConfiguration<ShiprocketApiCall>
{
    public void Configure(EntityTypeBuilder<ShiprocketApiCall> builder)
    {
        builder.ToTable("ShiprocketApiCalls");
        builder.HasKey(call => call.ApiCallId);
        builder.Property(call => call.ApiCallId).ValueGeneratedOnAdd();
        builder.Property(call => call.CategoryKey).HasMaxLength(64).IsRequired();
        builder.Property(call => call.OperationName).HasMaxLength(128).IsRequired();
        builder.Property(call => call.HttpMethod).HasMaxLength(10).IsRequired();
        builder.Property(call => call.UpstreamRoute).HasMaxLength(512).IsRequired();
        builder.Property(call => call.StartedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(call => call.CompletedAtUtc).HasColumnType("datetime2(3)");
        builder.Property(call => call.HttpStatusCode).HasColumnType("smallint");
        builder.Property(call => call.ErrorCode).HasMaxLength(64);
        builder.HasOne(call => call.Category)
            .WithMany(category => category.Calls)
            .HasForeignKey(call => call.CategoryKey)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(call => new { call.CategoryKey, call.StartedAtUtc })
            .HasDatabaseName("IX_ShiprocketApiCalls_Category_StartedAt");
    }
}
