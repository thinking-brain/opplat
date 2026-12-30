using Opplat.Domain.Entities.Administration;

namespace Opplat.Application.Abstractions.Services;

/// <summary>Traffic limits of a store, copied from its <see cref="StoreTrafficPlan"/>.</summary>
public sealed record StoreLimits(
    string PlanCode,
    long MaxPageViews,
    int MaxOrders,
    decimal MaxImageStorageGb,
    bool HardCap,
    bool ShowPoweredByBadge);

public sealed record StoreEntitlement(Guid TenantId, AddOnStatus? Status, StoreLimits? Limits)
{
    public bool IsActive => Status == AddOnStatus.Active && Limits is not null;

    public static StoreEntitlement None(Guid tenantId) => new(tenantId, null, null);
}

public interface IAddOnEntitlementService
{
    /// <summary>Resolves whether the tenant has an active online-store add-on and its traffic limits.</summary>
    Task<StoreEntitlement> GetStoreEntitlementAsync(string tenantIdentifier, CancellationToken cancellationToken = default);
}

public sealed record StoreAccessDecision(bool Allowed, string? Reason = null, bool ShowPoweredByBadge = false)
{
    public const string StoreDisabled = "store_disabled";
    public const string TrafficLimitReached = "traffic_limit_reached";
    public const string OrderLimitReached = "order_limit_reached";
}

/// <summary>Counts storefront traffic and enforces the hard caps of free traffic plans.</summary>
public interface IStoreTrafficMeter
{
    Task<StoreAccessDecision> RecordPageViewAsync(string tenantIdentifier, CancellationToken cancellationToken = default);

    /// <summary>Same gate as <see cref="RecordPageViewAsync"/> without counting a view.</summary>
    Task<StoreAccessDecision> CheckAccessAsync(string tenantIdentifier, CancellationToken cancellationToken = default);

    /// <summary>Checks the order cap and, when allowed, counts the order.</summary>
    Task<StoreAccessDecision> RecordOrderAsync(string tenantIdentifier, CancellationToken cancellationToken = default);

    /// <summary>Writes buffered counters to the database.</summary>
    Task FlushAsync(CancellationToken cancellationToken = default);
}

public sealed record DomainAvailability(string Domain, bool Available, decimal YearlyCost, string Currency);

public sealed record DomainRegistrationResult(bool Succeeded, string? Reference = null, DateTime? ExpiresAt = null, string? Error = null);

/// <summary>Registrar integration used when Opplat buys a domain on behalf of a client.</summary>
public interface IDomainRegistrarService
{
    Task<DomainAvailability> CheckAvailabilityAsync(string domain, CancellationToken cancellationToken = default);

    /// <summary>Registers the domain for one year and points it to the storefront.</summary>
    Task<DomainRegistrationResult> RegisterAsync(string domain, string registrantEmail, CancellationToken cancellationToken = default);

    Task<DomainRegistrationResult> RenewAsync(string domain, string registrarReference, CancellationToken cancellationToken = default);
}

public sealed record DomainVerificationResult(bool Verified, string? Error = null);

/// <summary>Checks that a client-owned domain already points to the storefront.</summary>
public interface IDomainOwnershipVerifier
{
    Task<DomainVerificationResult> VerifyAsync(string host, CancellationToken cancellationToken = default);
}

public interface IStoreImageStorage
{
    /// <summary>Stores the image and returns its storage key.</summary>
    Task<string> SaveAsync(string tenantIdentifier, Stream content, string contentType, CancellationToken cancellationToken = default);

    Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default);

    /// <summary>Public URL a browser can use to display the image.</summary>
    string GetPublicUrl(string storageKey);

    Task<(Stream Content, string ContentType)?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default);
}
