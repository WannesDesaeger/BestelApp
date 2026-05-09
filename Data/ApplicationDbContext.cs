using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BestelApp.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Product> Products => Set<Product>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Product>(entity =>
        {
            entity.Property(product => product.Price).HasColumnType("decimal(10,2)");
            entity.Property(product => product.Category).HasConversion<string>();
        });

        builder.Entity<Order>(entity =>
        {
            entity.Property(order => order.Status).HasConversion<string>();
            entity.Property(order => order.Total).HasColumnType("decimal(10,2)");
            entity.HasOne(order => order.CreatedByUser)
                .WithMany()
                .HasForeignKey(order => order.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<OrderItem>(entity =>
        {
            entity.Property(item => item.ProductCategory).HasConversion<string>();
            entity.Property(item => item.UnitPrice).HasColumnType("decimal(10,2)");
            entity.Property(item => item.LineTotal).HasColumnType("decimal(10,2)");
        });
    }
}
