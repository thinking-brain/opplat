using Opplat.Domain.Entities.Administration;

namespace Opplat.Application.Abstractions.Services;

public sealed record AddOnCollectionResult(bool Succeeded, decimal AmountCharged, string? InvoiceId = null, string? Error = null);

/// <summary>Turns a tenant's pending add-on charges into one payment on its stored card.</summary>
public interface IAddOnChargeCollector
{
    /// <summary>Collects pending charges; credits (negative lines) are netted and a non-positive total is not charged.</summary>
    Task<AddOnCollectionResult> CollectAsync(Tenant tenant, CancellationToken cancellationToken = default);
}

/// <summary>Writes idempotent lines to the add-on charge ledger.</summary>
public interface IAddOnChargeLedger
{
    /// <summary>Adds a pending charge unless one with the same reference key exists; the caller saves. Returns null for duplicates.</summary>
    Task<TenantAddOnCharge?> AddChargeAsync(
        Guid tenantId,
        AddOnChargeType type,
        string description,
        decimal amount,
        string referenceKey,
        DateTime? periodStart = null,
        DateTime? periodEnd = null,
        Guid? relatedEntityId = null,
        CancellationToken cancellationToken = default);
}
