using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Opplat.Domain.Entities.Sales;
using Opplat.Domain.Entities.Store;

namespace Opplat.Infrastructure.Persistance.Configurations.Store;

public sealed class StoreSettingsConfiguration : IEntityTypeConfiguration<StoreSettings>
{
    public void Configure(EntityTypeBuilder<StoreSettings> builder)
    {
        builder.ToTable("StoreSettings");
        builder.Property(s => s.StoreName).HasMaxLength(120).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(2000);
        builder.Property(s => s.ContactEmail).HasMaxLength(256);
        builder.Property(s => s.ContactPhone).HasMaxLength(40);
        builder.Property(s => s.PickupInstructions).HasMaxLength(1000);
        builder.Property(s => s.BankTransferInstructions).HasMaxLength(1000);
        builder.Property(s => s.Currency).HasMaxLength(3).IsRequired();
        builder.Property(s => s.CardProvider).HasConversion<string>().HasMaxLength(16).HasDefaultValue(StoreCardProvider.None);
        builder.Property(s => s.RedsysMerchantCode).HasMaxLength(20);
        builder.Property(s => s.RedsysTerminal).HasMaxLength(5);
        builder.Property(s => s.RedsysSecretProtected).HasMaxLength(1000);
    }
}

public sealed class StoreProductConfiguration : IEntityTypeConfiguration<StoreProduct>
{
    public void Configure(EntityTypeBuilder<StoreProduct> builder)
    {
        builder.ToTable("StoreProducts");
        builder.Property(p => p.Title).HasMaxLength(200);
        builder.Property(p => p.PublicDescription).HasMaxLength(4000);
        builder.HasOne<ProductForSale>().WithMany().HasForeignKey(p => p.ProductForSaleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Images).WithOne(i => i.StoreProduct).HasForeignKey(i => i.StoreProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => p.ProductForSaleId).IsUnique();
    }
}

public sealed class StoreProductImageConfiguration : IEntityTypeConfiguration<StoreProductImage>
{
    public void Configure(EntityTypeBuilder<StoreProductImage> builder)
    {
        builder.ToTable("StoreProductImages");
        builder.Property(i => i.StorageKey).HasMaxLength(300).IsRequired();
        builder.Property(i => i.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(i => i.AltText).HasMaxLength(200);
    }
}

public sealed class OnlineOrderConfiguration : IEntityTypeConfiguration<OnlineOrder>
{
    public void Configure(EntityTypeBuilder<OnlineOrder> builder)
    {
        builder.ToTable("OnlineOrders");
        builder.Property(o => o.Number).ValueGeneratedOnAdd().UseIdentityByDefaultColumn();
        builder.Property(o => o.PublicToken).HasMaxLength(64).IsRequired();
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(o => o.PaymentMethod).HasConversion<string>().HasMaxLength(32);
        builder.Property(o => o.CustomerName).HasMaxLength(200).IsRequired();
        builder.Property(o => o.CustomerEmail).HasMaxLength(256).IsRequired();
        builder.Property(o => o.CustomerPhone).HasMaxLength(40);
        builder.Property(o => o.Notes).HasMaxLength(1000);
        builder.Property(o => o.ShippingAddress).HasMaxLength(1100);
        builder.Property(o => o.BillingName).HasMaxLength(200);
        builder.Property(o => o.BillingTaxId).HasMaxLength(32);
        builder.Property(o => o.BillingAddress).HasMaxLength(1100);
        builder.Property(o => o.PaymentReference).HasMaxLength(12);
        builder.Property(o => o.PaymentResponseCode).HasMaxLength(8);
        builder.HasIndex(o => o.PaymentReference).IsUnique();
        builder.HasOne<ShopCustomer>().WithMany().HasForeignKey(o => o.ShopCustomerId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(o => o.ShopCustomerId);
        builder.Property(o => o.Currency).HasMaxLength(3).IsRequired();
        builder.Property(o => o.TotalAmount).HasPrecision(14, 2);
        builder.HasMany(o => o.Lines).WithOne(l => l.Order).HasForeignKey(l => l.OnlineOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.Reservations).WithOne(r => r.Order).HasForeignKey(r => r.OnlineOrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => o.PublicToken).IsUnique();
        builder.HasIndex(o => o.Status);
    }
}

public sealed class OnlineOrderLineConfiguration : IEntityTypeConfiguration<OnlineOrderLine>
{
    public void Configure(EntityTypeBuilder<OnlineOrderLine> builder)
    {
        builder.ToTable("OnlineOrderLines");
        builder.Property(l => l.ProductName).HasMaxLength(200).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(14, 2);
        builder.Property(l => l.TaxRate).HasPrecision(5, 2);
    }
}

public sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> builder)
    {
        builder.ToTable("StockReservations");
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(32);
        builder.Property(r => r.Quantity).HasPrecision(14, 3);
        builder.HasIndex(r => new { r.InventoryProductId, r.Status, r.ExpiresAt });
    }
}
