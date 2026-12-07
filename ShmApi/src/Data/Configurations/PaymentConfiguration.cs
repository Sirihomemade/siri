using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShmApi.Models;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(payment => payment.GatewayOrderId);
        builder.Property(payment => payment.GatewayOrderId).HasMaxLength(128);
        builder.Property(payment => payment.Receipt).HasMaxLength(128).IsRequired();
        builder.Property(payment => payment.Subtotal).HasPrecision(18, 2);
        builder.Property(payment => payment.DeliveryFee).HasPrecision(18, 2);
        builder.Property(payment => payment.DiscountAmount).HasPrecision(18, 2);
        builder.Property(payment => payment.CouponCode).HasMaxLength(32);
        builder.Property(payment => payment.GstRate).HasPrecision(8, 4);
        builder.Property(payment => payment.GstAmount).HasPrecision(18, 2);
        builder.Property(payment => payment.Total).HasPrecision(18, 2);
        builder.Property(payment => payment.Status).HasMaxLength(64).IsRequired();
        builder.Property(payment => payment.OrderId).HasMaxLength(100);
        builder.Property(payment => payment.PaymentId).HasMaxLength(128);
        builder.HasIndex(payment => payment.OrderId);
        builder.HasIndex(payment => payment.PaymentId);
        builder.HasIndex(payment => payment.Status);

        builder.OwnsMany(payment => payment.Items, items =>
        {
            items.ToTable("PaymentItems");
            items.WithOwner().HasForeignKey("GatewayOrderId");
            items.Property<int>("Id").ValueGeneratedOnAdd();
            items.HasKey("GatewayOrderId", "Id");
            items.Property(item => item.ProductId).HasMaxLength(100).IsRequired();
            items.Property(item => item.Name).HasMaxLength(200).IsRequired();
            items.Property(item => item.Size).HasMaxLength(32).IsRequired();
            items.Property(item => item.Price).HasPrecision(18, 2);
            items.Property(item => item.Image).HasMaxLength(2048);
        });

        builder.OwnsMany(payment => payment.FailedAttempts, attempts =>
        {
            attempts.ToTable("PaymentFailedAttempts");
            attempts.WithOwner().HasForeignKey("GatewayOrderId");
            attempts.Property<int>("Id").ValueGeneratedOnAdd();
            attempts.HasKey("GatewayOrderId", "Id");
            attempts.Property(attempt => attempt.PaymentId).HasMaxLength(128).IsRequired();
            attempts.Property(attempt => attempt.Reason).HasMaxLength(240).IsRequired();
        });

        builder.OwnsOne(payment => payment.Shipping, shipping =>
        {
            shipping.ToTable("PaymentShippingDetails");
            shipping.WithOwner().HasForeignKey("GatewayOrderId");
            shipping.HasKey("GatewayOrderId");
            OrderConfiguration.ConfigureShipping(shipping);
        });
    }
}
