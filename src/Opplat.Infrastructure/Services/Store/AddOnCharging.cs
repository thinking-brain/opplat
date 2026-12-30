using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Services;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Store;

public sealed class AddOnChargeLedger(AdminTenantCatalogDbContext db) : IAddOnChargeLedger
{
    public async Task<TenantAddOnCharge?> AddChargeAsync(
        Guid tenantId,
        AddOnChargeType type,
        string description,
        decimal amount,
        string referenceKey,
        DateTime? periodStart = null,
        DateTime? periodEnd = null,
        Guid? relatedEntityId = null,
        CancellationToken cancellationToken = default)
    {
        if (db.TenantAddOnCharges.Local.Any(c => c.ReferenceKey == referenceKey)
            || await db.TenantAddOnCharges.AnyAsync(c => c.ReferenceKey == referenceKey, cancellationToken))
        {
            return null;
        }

        var now = DateTime.UtcNow;
        var charge = new TenantAddOnCharge
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Type = type,
            Description = description.Length > 256 ? description[..256] : description,
            Amount = OnlineStoreCharges.Round(amount),
            Currency = "EUR",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Status = AddOnChargeStatus.Pending,
            ReferenceKey = referenceKey,
            RelatedEntityId = relatedEntityId,
            CreatedAt = now,
            ModifiedAt = now
        };
        db.TenantAddOnCharges.Add(charge);
        return charge;
    }
}

public sealed class AddOnChargeCollector(
    AdminTenantCatalogDbContext db,
    IPaymentGatewayService gateway,
    ILogger<AddOnChargeCollector> logger) : IAddOnChargeCollector
{
    public async Task<AddOnCollectionResult> CollectAsync(Tenant tenant, CancellationToken cancellationToken = default)
    {
        var pending = await db.TenantAddOnCharges
            .Where(c => c.TenantId == tenant.Id && c.Status == AddOnChargeStatus.Pending)
            .OrderBy(c => c.CreatedAt)
            .ToListAsync(cancellationToken);

        if (pending.Count == 0)
        {
            return new AddOnCollectionResult(true, 0m);
        }

        var total = OnlineStoreCharges.Round(pending.Sum(c => c.Amount));
        if (total < 0)
        {
            // A refund credit stays on the ledger and is netted against the next charges.
            return new AddOnCollectionResult(true, 0m);
        }

        var now = DateTime.UtcNow;
        if (total == 0)
        {
            MarkPaid(pending, invoiceId: null, now);
            await db.SaveChangesAsync(cancellationToken);
            return new AddOnCollectionResult(true, 0m);
        }

        if (string.IsNullOrWhiteSpace(tenant.StripeSubscriptionId))
        {
            return new AddOnCollectionResult(false, 0m, Error: "No payment method is configured for this tenant.");
        }

        var description = string.Join("; ", pending.Select(c => c.Description));
        var result = await gateway.ChargeAsync(tenant.StripeSubscriptionId, total, pending[0].Currency, description, cancellationToken);
        if (!result.Succeeded || string.IsNullOrWhiteSpace(result.ExternalId))
        {
            logger.LogWarning("Add-on charge of {Amount} failed for tenant {Identifier}: {Error}", total, tenant.Identifier, result.Error);
            return new AddOnCollectionResult(false, 0m, Error: result.Error ?? "The payment was declined.");
        }

        var invoice = new SubscriptionInvoice
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            StripeInvoiceId = result.ExternalId,
            AmountDue = total,
            Currency = pending[0].Currency,
            Status = SubscriptionInvoiceStatus.Paid,
            PeriodStart = pending.Min(c => c.PeriodStart ?? now),
            PeriodEnd = pending.Max(c => c.PeriodEnd ?? now),
            PaidAt = now,
            HostedInvoiceUrl = $"/billing/invoices/{result.ExternalId}/pdf",
            CreatedAt = now,
            ModifiedAt = now
        };
        db.SubscriptionInvoices.Add(invoice);
        MarkPaid(pending, invoice.Id, now);
        await db.SaveChangesAsync(cancellationToken);

        return new AddOnCollectionResult(true, total, result.ExternalId);
    }

    private static void MarkPaid(IEnumerable<TenantAddOnCharge> charges, Guid? invoiceId, DateTime now)
    {
        foreach (var charge in charges)
        {
            charge.Status = AddOnChargeStatus.Paid;
            charge.SubscriptionInvoiceId = invoiceId;
            charge.ModifiedAt = now;
        }
    }
}
