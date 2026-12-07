using Microsoft.EntityFrameworkCore;
using ShmApi.Models;
using Shm.Infrastructure.Database.Entities;

namespace Shm.Infrastructure.Database.Context;

public sealed class ShmSqlServerDbContext(DbContextOptions<ShmSqlServerDbContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<CheckoutPricing> CheckoutPricing => Set<CheckoutPricing>();
    public DbSet<ProductSearch> ProductSearches => Set<ProductSearch>();
    public DbSet<ShiprocketApiSnapshot> ShiprocketApiSnapshots => Set<ShiprocketApiSnapshot>();
    public DbSet<RazorpayApiCategory> RazorpayApiCategories => Set<RazorpayApiCategory>();
    public DbSet<RazorpayApiCall> RazorpayApiCalls => Set<RazorpayApiCall>();
    public DbSet<ShiprocketApiCategory> ShiprocketApiCategories => Set<ShiprocketApiCategory>();
    public DbSet<ShiprocketApiCall> ShiprocketApiCalls => Set<ShiprocketApiCall>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ShmSqlServerDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
