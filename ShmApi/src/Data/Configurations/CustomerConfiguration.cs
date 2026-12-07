using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShmApi.Models;

namespace Shm.Infrastructure.Database.Configurations;

public sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.HasKey(customer => customer.Id);
        builder.Property(customer => customer.Id).HasMaxLength(100);
        builder.Property(customer => customer.Name).HasMaxLength(200).IsRequired();
        builder.Property(customer => customer.Email).HasMaxLength(320).IsRequired();
        builder.Property(customer => customer.Phone).HasMaxLength(32);
        builder.Property(customer => customer.Address).HasMaxLength(1000);
        builder.Property(customer => customer.PasswordHash).HasMaxLength(512);
        builder.Property(customer => customer.Role).HasMaxLength(64).IsRequired();
        builder.HasIndex(customer => customer.Email);
    }
}
