using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Domain.Entities.Administration;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Application.Features.Admin.Commands;

public sealed record PlatformFiscalSettingsDto(
    string? CompanyName,
    string? TaxId,
    string? Address,
    string? Country,
    string? Email,
    string? Phone,
    string? Website,
    decimal VatRate,
    bool IsSaved = false);

public sealed record GetPlatformFiscalSettingsQuery : IRequest<PlatformFiscalSettingsDto>;

public sealed class GetPlatformFiscalSettingsQueryHandler(
    AdminTenantCatalogDbContext db,
    IOptions<OpplatLegalDataOptions> configured)
    : IRequestHandler<GetPlatformFiscalSettingsQuery, PlatformFiscalSettingsDto>
{
    public async Task<PlatformFiscalSettingsDto> Handle(GetPlatformFiscalSettingsQuery request, CancellationToken cancellationToken)
    {
        var saved = await db.PlatformFiscalSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (saved is not null)
        {
            return new PlatformFiscalSettingsDto(
                saved.CompanyName, saved.TaxId, saved.Address, saved.Country,
                saved.Email, saved.Phone, saved.Website, saved.VatRate, IsSaved: true);
        }

        var defaults = configured.Value;
        return new PlatformFiscalSettingsDto(
            defaults.CompanyName, defaults.TaxId, defaults.Address,
            string.IsNullOrWhiteSpace(defaults.Country) ? "ES" : defaults.Country,
            defaults.Email, defaults.Phone, defaults.Website, defaults.VatRate);
    }
}

public sealed record SavePlatformFiscalSettingsCommand(PlatformFiscalSettingsDto Settings) : IRequest<PlatformFiscalSettingsDto>;

public sealed class SavePlatformFiscalSettingsCommandHandler(AdminTenantCatalogDbContext db)
    : IRequestHandler<SavePlatformFiscalSettingsCommand, PlatformFiscalSettingsDto>
{
    public async Task<PlatformFiscalSettingsDto> Handle(SavePlatformFiscalSettingsCommand request, CancellationToken cancellationToken)
    {
        var input = request.Settings;
        var companyName = Required(input.CompanyName, "Company name", 200);
        var taxId = Required(input.TaxId, "Tax ID", 20).ToUpperInvariant();
        var address = Required(input.Address, "Address", 300);
        var country = Optional(input.Country, "Country", 60) ?? "ES";
        var email = Optional(input.Email, "Email", 256);
        var phone = Optional(input.Phone, "Phone", 40);
        var website = Optional(input.Website, "Website", 256);
        if (email is not null && !MailAddress.TryCreate(email, out _))
        {
            throw new ArgumentException("The email address is not valid.");
        }

        if (input.VatRate is < 0 or >= 100)
        {
            throw new ArgumentException("The VAT rate must be between 0 and 100.");
        }

        var settings = await db.PlatformFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new PlatformFiscalSettings
            {
                Id = PlatformFiscalSettings.SingletonId,
                CompanyName = companyName,
                TaxId = taxId,
                Address = address,
                CreatedAt = DateTime.UtcNow
            };
            db.PlatformFiscalSettings.Add(settings);
        }

        settings.CompanyName = companyName;
        settings.TaxId = taxId;
        settings.Address = address;
        settings.Country = country;
        settings.Email = email;
        settings.Phone = phone;
        settings.Website = website;
        settings.VatRate = input.VatRate;
        settings.ModifiedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);

        return new PlatformFiscalSettingsDto(
            companyName, taxId, address, country, email, phone, website, input.VatRate, IsSaved: true);
    }

    private static string? Optional(string? value, string field, int maxLength)
    {
        var trimmed = value?.Trim();
        if (trimmed?.Length > maxLength)
        {
            throw new ArgumentException($"{field} can have up to {maxLength} characters.");
        }

        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static string Required(string? value, string field, int maxLength)
        => Optional(value, field, maxLength) ?? throw new ArgumentException($"{field} is required.");
}
