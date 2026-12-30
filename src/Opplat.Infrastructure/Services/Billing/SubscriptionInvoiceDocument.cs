using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Options;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Billing;

public sealed record SubscriptionInvoiceLine(string Description, decimal Amount);

public sealed record SubscriptionInvoiceRecipient(
    string Name, string? TaxId, string? Address, string? Country, string? Email);

/// <summary>Everything printed on a subscription invoice. Amounts include VAT, because they are what was charged.</summary>
public sealed record SubscriptionInvoiceDocument(
    string InvoiceId,
    string TenantIdentifier,
    OpplatLegalDataOptions Issuer,
    SubscriptionInvoiceRecipient Recipient,
    IReadOnlyList<SubscriptionInvoiceLine> Lines,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    DateTime IssuedAt,
    string Currency,
    decimal Total,
    decimal VatRate)
{
    public decimal TaxableBase => Math.Round(Total / (1 + VatRate / 100m), 2, MidpointRounding.AwayFromZero);

    public decimal VatAmount => Total - TaxableBase;

    /// <param name="tenantDb">
    /// The business profile is read only when this context belongs to the invoiced tenant.
    /// </param>
    /// <param name="configuredIssuer">Used until the operator saves its fiscal data in the admin portal.</param>
    public static async Task<SubscriptionInvoiceDocument?> LoadAsync(
        AdminTenantCatalogDbContext catalog,
        OpplatDbContext? tenantDb,
        string invoiceId,
        OpplatLegalDataOptions configuredIssuer,
        CancellationToken cancellationToken = default)
    {
        var invoice = await catalog.SubscriptionInvoices
            .AsNoTracking()
            .Include(item => item.Tenant)
            .ThenInclude(tenant => tenant!.SubscriptionPlan)
            .FirstOrDefaultAsync(item => item.StripeInvoiceId == invoiceId, cancellationToken);
        if (invoice?.Tenant is not { } tenant)
        {
            return null;
        }

        TenantFiscalSettings? profile = null;
        if (tenantDb?.TenantInfo is { } current
            && string.Equals(current.Identifier, tenant.Identifier, StringComparison.OrdinalIgnoreCase))
        {
            profile = await tenantDb.TenantFiscalSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        }

        var lines = await catalog.TenantAddOnCharges
            .AsNoTracking()
            .Where(charge => charge.SubscriptionInvoiceId == invoice.Id)
            .OrderBy(charge => charge.CreatedAt)
            .Select(charge => new SubscriptionInvoiceLine(charge.Description, charge.Amount))
            .ToListAsync(cancellationToken);
        if (lines.Count == 0)
        {
            // The invoice does not store its plan, so only name it when the price still matches.
            var plan = tenant.SubscriptionPlan;
            var description = plan is not null && (invoice.AmountDue == plan.PricingMonthly || invoice.AmountDue == plan.PricingAnnual)
                ? $"Opplat {plan.Name} plan subscription"
                : "Opplat subscription";
            lines.Add(new SubscriptionInvoiceLine(description, invoice.AmountDue));
        }

        var saved = await catalog.PlatformFiscalSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var issuer = saved is null
            ? configuredIssuer
            : new OpplatLegalDataOptions
            {
                CompanyName = saved.CompanyName,
                TaxId = saved.TaxId,
                Address = saved.Address,
                Country = saved.Country,
                Email = saved.Email ?? string.Empty,
                Phone = saved.Phone ?? string.Empty,
                Website = saved.Website ?? string.Empty,
                VatRate = saved.VatRate
            };

        return new SubscriptionInvoiceDocument(
            invoiceId,
            tenant.Identifier,
            issuer,
            new SubscriptionInvoiceRecipient(
                string.IsNullOrWhiteSpace(profile?.LegalName) ? tenant.Name : profile.LegalName,
                profile?.TaxId,
                profile?.FiscalAddress,
                profile?.Country,
                profile?.Email),
            lines,
            invoice.PeriodStart,
            invoice.PeriodEnd,
            invoice.PaidAt ?? invoice.PeriodEnd,
            invoice.Currency,
            invoice.AmountDue,
            IsSpain(profile?.Country) ? issuer.VatRate : 0m);
    }

    private static bool IsSpain(string? country)
        => string.IsNullOrWhiteSpace(country)
            || country.Trim().ToUpperInvariant() is "ES" or "ESP" or "SPAIN" or "ESPAÑA";
}
