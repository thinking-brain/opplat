using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Features.Invoicing.Common;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Domain.Services;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Invoicing.Settings;

public sealed record GetTenantFiscalSettingsQuery() : IQuery<TenantFiscalSettings?>;

public sealed class GetTenantFiscalSettingsQueryHandler(OpplatDbContext dbContext)
    : IQueryHandler<GetTenantFiscalSettingsQuery, TenantFiscalSettings?>
{
    public Task<TenantFiscalSettings?> Handle(GetTenantFiscalSettingsQuery request, CancellationToken cancellationToken)
        => dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
}

public sealed record UpsertTenantFiscalSettingsCommand(TenantFiscalSettings TenantFiscalSettings) : ICommand<InvoiceCommandResult>;

public sealed class UpsertTenantFiscalSettingsCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<UpsertTenantFiscalSettingsCommand, InvoiceCommandResult>
{
    public async Task<InvoiceCommandResult> Handle(UpsertTenantFiscalSettingsCommand request, CancellationToken cancellationToken)
    {
        var settings = request.TenantFiscalSettings;
        settings.Iban = Iban.Normalize(settings.Iban);
        if (settings.Iban is not null && !Iban.IsValid(settings.Iban))
        {
            return InvoiceCommandResult.From(false, "The IBAN is not valid.");
        }

        if (settings.CompanyType == CompanyType.SociedadLimitada)
        {
            settings.IrpfMethod = null;
        }

        var existing = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        if (existing is null)
        {
            settings.LogoFileId = null;
            await dbContext.TenantFiscalSettings.AddAsync(settings, cancellationToken);
        }
        else
        {
            existing.LegalName = settings.LegalName;
            existing.TaxId = settings.TaxId;
            existing.FiscalAddress = settings.FiscalAddress;
            existing.Country = settings.Country;
            existing.BusinessSector = settings.BusinessSector;
            existing.Email = settings.Email;
            existing.Phone = settings.Phone;
            existing.Website = settings.Website;
            existing.DefaultSeries = settings.DefaultSeries;
            existing.InvoicingMode = settings.InvoicingMode;
            existing.SimplifiedInvoiceThreshold = settings.SimplifiedInvoiceThreshold;
            existing.SoftwareLicenseId = settings.SoftwareLicenseId;
            existing.CompanyType = settings.CompanyType;
            existing.VatRegime = settings.VatRegime;
            existing.IrpfMethod = settings.IrpfMethod;
            existing.TaxPeriodicity = settings.TaxPeriodicity;
            existing.Iban = settings.Iban;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return InvoiceCommandResult.From(true, "Tenant fiscal settings saved.");
    }
}