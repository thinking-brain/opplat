using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Opplat.Domain.Entities.Administration;

namespace Opplat.Infrastructure.Persistance.Configurations.Administration;

public sealed class PlatformFiscalSettingsConfiguration : IEntityTypeConfiguration<PlatformFiscalSettings>
{
    public void Configure(EntityTypeBuilder<PlatformFiscalSettings> builder)
    {
        builder.ToTable("platform_fiscal_settings");
        builder.Property(settings => settings.CompanyName).HasMaxLength(200).IsRequired();
        builder.Property(settings => settings.TaxId).HasMaxLength(20).IsRequired();
        builder.Property(settings => settings.Address).HasMaxLength(300).IsRequired();
        builder.Property(settings => settings.Country).HasMaxLength(60).IsRequired();
        builder.Property(settings => settings.Email).HasMaxLength(256);
        builder.Property(settings => settings.Phone).HasMaxLength(40);
        builder.Property(settings => settings.Website).HasMaxLength(256);
        builder.Property(settings => settings.VatRate).HasPrecision(5, 2);
    }
}
