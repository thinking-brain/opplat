namespace Opplat.Domain.Entities.Administration;

public enum AddOnStatus
{
    Active,
    /// <summary>Charges kept failing; the store is offline but its data is retained.</summary>
    Suspended,
    Cancelled
}

public enum StoreDomainMode
{
    /// <summary>Free subdomain under the Opplat store domain.</summary>
    OpplatSubdomain,
    /// <summary>Domain registered and paid by the client; only DNS is configured.</summary>
    CustomOwned,
    /// <summary>Domain registered by Opplat and re-billed to the client.</summary>
    CustomPurchased
}

public enum StoreDomainStatus
{
    PendingVerification,
    Verified,
    Registering,
    Active,
    Failed,
    Released
}

public enum AddOnChargeType
{
    StorePlanFee,
    CustomDomainFee,
    DomainRegistration,
    DomainRenewal,
    TrafficOverage,
    PlanChangeProration
}

public enum AddOnChargeStatus
{
    Pending,
    Paid,
    Void
}

/// <summary>Optional product a tenant can attach to its subscription (for example the online store).</summary>
public sealed class PlanAddOn : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Flat monthly price of the add-on itself, before traffic plan and domain charges.</summary>
    public decimal MonthlyPrice { get; set; }

    public string Currency { get; set; } = "EUR";

    public bool IsActive { get; set; } = true;
}

/// <summary>Traffic tier of the online store. Free tiers are hard-capped so they never cost Opplat more.</summary>
public sealed class StoreTrafficPlan : BaseEntity
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public decimal MonthlyPrice { get; set; }

    public string Currency { get; set; } = "EUR";

    public long MaxMonthlyPageViews { get; set; }

    /// <summary>Zero means unlimited.</summary>
    public int MaxMonthlyOrders { get; set; }

    public decimal MaxImageStorageGb { get; set; }

    /// <summary>When true the store is paused at the cap; otherwise overage is billed.</summary>
    public bool HardCap { get; set; }

    /// <summary>Page views per overage block (for example 10,000).</summary>
    public int OverageBlockViews { get; set; }

    public decimal OverageBlockPrice { get; set; }

    /// <summary>Overage billed per cycle is capped at this multiple of <see cref="MonthlyPrice"/>.</summary>
    public decimal OverageCapMultiplier { get; set; } = 3m;

    public bool ShowPoweredByBadge { get; set; }

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>An add-on a tenant has enabled, with its own monthly billing cycle.</summary>
public sealed class TenantAddOn : BaseEntity
{
    public Guid TenantId { get; set; }

    public Guid AddOnId { get; set; }

    public AddOnStatus Status { get; set; } = AddOnStatus.Active;

    public DateTime EnabledAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public bool CancelAtCycleEnd { get; set; }

    public DateTime CurrentCycleStart { get; set; }

    public DateTime NextChargeDate { get; set; }

    public Guid? TrafficPlanId { get; set; }

    /// <summary>Downgrade requested mid-cycle; applied when the cycle renews.</summary>
    public Guid? PendingTrafficPlanId { get; set; }

    public int ChargeRetryCount { get; set; }

    /// <summary>Earliest time the pending charges may be collected again after a failed attempt.</summary>
    public DateTime? NextCollectionAttemptAt { get; set; }

    public DateTime? SuspendedAt { get; set; }

    public Tenant? Tenant { get; set; }

    public PlanAddOn? AddOn { get; set; }

    public StoreTrafficPlan? TrafficPlan { get; set; }

    public StoreTrafficPlan? PendingTrafficPlan { get; set; }
}

public sealed class TenantStoreDomain : BaseEntity
{
    public Guid TenantId { get; set; }

    public string Host { get; set; } = string.Empty;

    public StoreDomainMode Mode { get; set; }

    public StoreDomainStatus Status { get; set; }

    public bool IsPrimary { get; set; } = true;

    public DateTime? VerifiedAt { get; set; }

    public string? RegistrarReference { get; set; }

    /// <summary>What the registrar charges Opplat per year.</summary>
    public decimal RegistrarYearlyCost { get; set; }

    /// <summary>What the client is billed per year (cost + markup + handling).</summary>
    public decimal ClientYearlyPrice { get; set; }

    public string Currency { get; set; } = "EUR";

    public DateTime? ExpiresAt { get; set; }

    public bool AutoRenew { get; set; } = true;

    public Tenant? Tenant { get; set; }
}

/// <summary>Store traffic recorded for one add-on billing cycle.</summary>
public sealed class TenantStoreUsage : BaseEntity
{
    public Guid TenantId { get; set; }

    public DateTime CycleStart { get; set; }

    public long PageViews { get; set; }

    public int Orders { get; set; }

    /// <summary>Set once the overage for this cycle has been turned into a charge.</summary>
    public bool OverageBilled { get; set; }

    public bool LimitNotified80 { get; set; }

    public bool LimitNotified100 { get; set; }

    public Tenant? Tenant { get; set; }
}

/// <summary>Ledger line collected into a single payment by the add-on billing worker.</summary>
public sealed class TenantAddOnCharge : BaseEntity
{
    public Guid TenantId { get; set; }

    public AddOnChargeType Type { get; set; }

    public string Description { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string Currency { get; set; } = "EUR";

    public DateTime? PeriodStart { get; set; }

    public DateTime? PeriodEnd { get; set; }

    public AddOnChargeStatus Status { get; set; } = AddOnChargeStatus.Pending;

    public Guid? SubscriptionInvoiceId { get; set; }

    /// <summary>Domain the charge belongs to, for registration, renewal and refund credits.</summary>
    public Guid? RelatedEntityId { get; set; }

    /// <summary>Makes charge creation idempotent (one fee per tenant, type and cycle).</summary>
    public string ReferenceKey { get; set; } = string.Empty;

    public Tenant? Tenant { get; set; }
}
