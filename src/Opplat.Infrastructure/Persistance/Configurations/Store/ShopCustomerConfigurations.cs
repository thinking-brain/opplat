using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Opplat.Domain.Entities.Store;

namespace Opplat.Infrastructure.Persistance.Configurations.Store;

public sealed class ShopCustomerConfiguration : IEntityTypeConfiguration<ShopCustomer>
{
    public void Configure(EntityTypeBuilder<ShopCustomer> builder)
    {
        builder.ToTable("ShopCustomers");
        builder.Property(c => c.Email).HasMaxLength(256).IsRequired();
        builder.Property(c => c.DisplayName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Phone).HasMaxLength(40);
        builder.Property(c => c.PictureUrl).HasMaxLength(500);
        builder.HasIndex(c => c.Email).IsUnique();
        builder.HasMany(c => c.Identities).WithOne(i => i.ShopCustomer).HasForeignKey(i => i.ShopCustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.Addresses).WithOne(a => a.ShopCustomer).HasForeignKey(a => a.ShopCustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.PaymentMethods).WithOne(p => p.ShopCustomer).HasForeignKey(p => p.ShopCustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(c => c.TaxProfile).WithOne(t => t.ShopCustomer).HasForeignKey<ShopCustomerTaxProfile>(t => t.ShopCustomerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ShopCustomerIdentityConfiguration : IEntityTypeConfiguration<ShopCustomerIdentity>
{
    public void Configure(EntityTypeBuilder<ShopCustomerIdentity> builder)
    {
        builder.ToTable("ShopCustomerIdentities");
        builder.Property(i => i.Provider).HasMaxLength(32).IsRequired();
        builder.Property(i => i.Subject).HasMaxLength(256).IsRequired();
        builder.Property(i => i.Email).HasMaxLength(256);
        builder.HasIndex(i => new { i.Provider, i.Subject }).IsUnique();
    }
}

public sealed class ShopCustomerTaxProfileConfiguration : IEntityTypeConfiguration<ShopCustomerTaxProfile>
{
    public void Configure(EntityTypeBuilder<ShopCustomerTaxProfile> builder)
    {
        builder.ToTable("ShopCustomerTaxProfiles");
        builder.Property(t => t.LegalName).HasMaxLength(200).IsRequired();
        builder.Property(t => t.TaxId).HasMaxLength(32).IsRequired();
        builder.Property(t => t.CountryCode).HasMaxLength(2).IsRequired();
        builder.HasIndex(t => t.ShopCustomerId).IsUnique();
    }
}

public sealed class ShopCustomerAddressConfiguration : IEntityTypeConfiguration<ShopCustomerAddress>
{
    public void Configure(EntityTypeBuilder<ShopCustomerAddress> builder)
    {
        builder.ToTable("ShopCustomerAddresses");
        builder.Property(a => a.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.Label).HasMaxLength(60);
        builder.Property(a => a.RecipientName).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Company).HasMaxLength(200);
        builder.Property(a => a.Line1).HasMaxLength(200).IsRequired();
        builder.Property(a => a.Line2).HasMaxLength(200);
        builder.Property(a => a.PostalCode).HasMaxLength(20).IsRequired();
        builder.Property(a => a.City).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Region).HasMaxLength(100);
        builder.Property(a => a.CountryCode).HasMaxLength(2).IsRequired();
        builder.Property(a => a.Phone).HasMaxLength(40);
        builder.HasIndex(a => new { a.ShopCustomerId, a.Kind });
    }
}

public sealed class ShopCustomerPaymentMethodConfiguration : IEntityTypeConfiguration<ShopCustomerPaymentMethod>
{
    public void Configure(EntityTypeBuilder<ShopCustomerPaymentMethod> builder)
    {
        builder.ToTable("ShopCustomerPaymentMethods");
        builder.Property(p => p.Provider).HasMaxLength(32).IsRequired();
        builder.Property(p => p.ProviderToken).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Brand).HasMaxLength(32);
        builder.Property(p => p.Last4).HasMaxLength(4).IsRequired();
        builder.Property(p => p.HolderName).HasMaxLength(100);
        builder.HasIndex(p => new { p.ShopCustomerId, p.Provider, p.ProviderToken }).IsUnique();
    }
}
