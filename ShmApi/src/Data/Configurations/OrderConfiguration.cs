using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShmApi.Models;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders");
        builder.HasKey(order => order.Id);
        builder.Property(order => order.Id).HasMaxLength(100);
        builder.Property(order => order.Customer).HasMaxLength(200).IsRequired();
        builder.Property(order => order.Email).HasMaxLength(320).IsRequired();
        builder.Property(order => order.Address).HasMaxLength(2000).IsRequired();
        builder.Property(order => order.Subtotal).HasPrecision(18, 2);
        builder.Property(order => order.DeliveryFee).HasPrecision(18, 2);
        builder.Property(order => order.DiscountAmount).HasPrecision(18, 2);
        builder.Property(order => order.CouponCode).HasMaxLength(32);
        builder.Property(order => order.GstRate).HasPrecision(8, 4);
        builder.Property(order => order.GstAmount).HasPrecision(18, 2);
        builder.Property(order => order.Total).HasPrecision(18, 2);
        builder.Property(order => order.Status).HasMaxLength(64).IsRequired();
        builder.Property(order => order.PaymentId).HasMaxLength(128);
        builder.Property(order => order.ShiprocketOrderId).HasMaxLength(128);
        builder.Property(order => order.ShiprocketShipmentId).HasMaxLength(128);
        builder.Property(order => order.ShiprocketChannelOrderId).HasMaxLength(128);
        builder.Property(order => order.ShiprocketStatus).HasMaxLength(128);
        builder.Property(order => order.ManifestUrl).HasMaxLength(2048);
        builder.Property(order => order.AwbCode).HasMaxLength(128);
        builder.Property(order => order.TrackingUrl).HasMaxLength(2048);
        builder.Property(order => order.CourierName).HasMaxLength(200);
        builder.HasIndex(order => order.CreatedAt);
        builder.HasIndex(order => order.Status);

        builder.OwnsMany(order => order.Items, items =>
        {
            items.ToTable("OrderItems");
            items.WithOwner().HasForeignKey("OrderId");
            items.Property<int>("Id").ValueGeneratedOnAdd();
            items.HasKey("OrderId", "Id");
            items.Property(item => item.ProductId).HasMaxLength(100).IsRequired();
            items.Property(item => item.Name).HasMaxLength(200).IsRequired();
            items.Property(item => item.Size).HasMaxLength(32).IsRequired();
            items.Property(item => item.Price).HasPrecision(18, 2);
            items.Property(item => item.Image).HasMaxLength(2048);
        });

        builder.OwnsMany(order => order.TrackingHistory, events =>
        {
            events.ToTable("OrderStatusHistory");
            events.WithOwner().HasForeignKey("OrderId");
            events.Property<int>("Id").ValueGeneratedOnAdd();
            events.HasKey("OrderId", "Id");
            events.Property(@event => @event.EventId).HasMaxLength(128);
            events.Property(@event => @event.Status).HasMaxLength(128).IsRequired();
            events.Property(@event => @event.Location).HasMaxLength(256);
            events.Property(@event => @event.Description).HasMaxLength(2000);
            events.HasIndex(@event => @event.OccurredAt);
        });

        builder.OwnsOne(order => order.Shipping, shipping =>
        {
            shipping.ToTable("OrderShippingDetails");
            shipping.WithOwner().HasForeignKey("OrderId");
            shipping.HasKey("OrderId");
            ConfigureShipping(shipping);
        });

        builder.Property(order => order.NotificationStatus)
            .HasConversion(JsonValueConverter.Create<NotificationStatus>())
            .HasColumnType("nvarchar(max)");
    }

    internal static void ConfigureShipping<TOwned>(
        OwnedNavigationBuilder<TOwned, ShippingDetails> shipping)
        where TOwned : class
    {
        shipping.Property(details => details.FirstName).HasMaxLength(100).IsRequired();
        shipping.Property(details => details.LastName).HasMaxLength(100).IsRequired();
        shipping.Property(details => details.Email).HasMaxLength(320).IsRequired();
        shipping.Property(details => details.Phone).HasMaxLength(32).IsRequired();
        shipping.Property(details => details.Address1).HasMaxLength(500).IsRequired();
        shipping.Property(details => details.Address2).HasMaxLength(500).IsRequired();
        shipping.Property(details => details.Landmark).HasMaxLength(250).IsRequired();
        shipping.Property(details => details.City).HasMaxLength(128).IsRequired();
        shipping.Property(details => details.State).HasMaxLength(128).IsRequired();
        shipping.Property(details => details.Country).HasMaxLength(128).IsRequired();
        shipping.Property(details => details.Pincode).HasMaxLength(32).IsRequired();
    }
}
