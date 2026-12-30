using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Store;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Services;
using Opplat.Infrastructure.Persistance.Configurations.Administration;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Application.Features.Admin.AddOns;

public sealed record GetOnlineStoreOverviewQuery(string TenantIdentifier) : IRequest<StoreResult<OnlineStoreOverviewDto>>;

public sealed record EnableOnlineStoreCommand(string TenantIdentifier, string TrafficPlanCode, string Subdomain)
    : IRequest<StoreResult<OnlineStoreOverviewDto>>;

public sealed record ChangeStoreTrafficPlanCommand(string TenantIdentifier, string TrafficPlanCode)
    : IRequest<StoreResult<OnlineStoreOverviewDto>>;

public sealed record CancelOnlineStoreCommand(string TenantIdentifier) : IRequest<StoreResult<OnlineStoreOverviewDto>>;

public sealed record ReactivateOnlineStoreCommand(string TenantIdentifier) : IRequest<StoreResult<OnlineStoreOverviewDto>>;

public sealed record SearchStoreDomainQuery(string TenantIdentifier, string Name) : IRequest<StoreResult<IReadOnlyList<StoreDomainOfferDto>>>;

public sealed record PurchaseStoreDomainCommand(string TenantIdentifier, string Domain, string RegistrantEmail)
    : IRequest<StoreResult<StoreDomainDto>>;

public sealed record AddOwnedStoreDomainCommand(string TenantIdentifier, string Host) : IRequest<StoreResult<StoreDomainDto>>;

public sealed record VerifyStoreDomainCommand(string TenantIdentifier, Guid DomainId) : IRequest<StoreResult<StoreDomainDto>>;

/// <summary>Anonymous lookup used by the storefront to find which tenant owns a host name.</summary>
public sealed record ResolveStoreHostQuery(string Host) : IRequest<StoreHostDto?>;

internal static partial class OnlineStoreBilling
{
    private static readonly HashSet<string> ReservedSubdomains = new(StringComparer.Ordinal)
    {
        "www", "admin", "api", "app", "shop", "store", "stores", "mail", "ftp", "static", "cdn", "billing", "auth"
    };

    [GeneratedRegex(@"^[a-z0-9][a-z0-9-]{1,38}[a-z0-9]$")]
    private static partial Regex SubdomainPattern();

    [GeneratedRegex(@"^(?=.{4,253}$)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex HostPattern();

    public static bool IsValidSubdomain(string value) => SubdomainPattern().IsMatch(value) && !ReservedSubdomains.Contains(value);

    public static bool IsValidHost(string value) => HostPattern().IsMatch(value);

    public static string NormalizeHost(string value) => value.Trim().ToLowerInvariant().TrimEnd('.');

    public static Task<Tenant?> FindTenantAsync(AdminTenantCatalogDbContext db, string tenantIdentifier, CancellationToken cancellationToken)
    {
        var identifier = tenantIdentifier.Trim().ToLowerInvariant();
        return db.Tenants.FirstOrDefaultAsync(t => t.Identifier == identifier, cancellationToken);
    }

    public static Task<TenantAddOn?> FindStoreAddOnAsync(AdminTenantCatalogDbContext db, Guid tenantId, CancellationToken cancellationToken) =>
        db.TenantAddOns
            .Include(a => a.AddOn)
            .Include(a => a.TrafficPlan)
            .Include(a => a.PendingTrafficPlan)
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.AddOnId == OnlineStoreSeed.OnlineStoreAddOnId, cancellationToken);

    public static StoreTrafficPlanDto ToDto(StoreTrafficPlan plan) => new(
        plan.Id, plan.Code, plan.Name, plan.Description, plan.MonthlyPrice, plan.Currency, plan.MaxMonthlyPageViews,
        plan.MaxMonthlyOrders, plan.MaxImageStorageGb, plan.HardCap, plan.OverageBlockViews, plan.OverageBlockPrice,
        plan.ShowPoweredByBadge);

    public static StoreDomainDto ToDto(TenantStoreDomain domain) => new(
        domain.Id, domain.Host, domain.Mode.ToString(), domain.Status.ToString(), domain.IsPrimary, domain.ExpiresAt,
        domain.ClientYearlyPrice, domain.Currency);

    public static async Task<StoreResult<OnlineStoreOverviewDto>> OverviewAsync(
        AdminTenantCatalogDbContext db, OnlineStoreOptions options, Tenant tenant, CancellationToken cancellationToken)
    {
        var addOn = await FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        var plans = await db.StoreTrafficPlans.AsNoTracking()
            .Where(p => p.IsActive).OrderBy(p => p.SortOrder).ToListAsync(cancellationToken);
        var domains = await db.TenantStoreDomains.AsNoTracking()
            .Where(d => d.TenantId == tenant.Id).OrderByDescending(d => d.IsPrimary).ThenBy(d => d.Host).ToListAsync(cancellationToken);
        var pendingCharges = (await db.TenantAddOnCharges.AsNoTracking()
            .Where(c => c.TenantId == tenant.Id && c.Status == AddOnChargeStatus.Pending)
            .Select(c => c.Amount).ToListAsync(cancellationToken)).Sum();

        var pricing = new StorePricingDto(
            options.CustomDomainMonthlyFee, options.DomainMarkupPercent, options.DomainHandlingFee,
            options.SubdomainRoot, options.StorefrontTargetHost);
        var available = plans.Select(ToDto).ToList();
        var domainDtos = domains.Select(ToDto).ToList();

        if (addOn is null || addOn.Status == AddOnStatus.Cancelled)
        {
            return StoreResult<OnlineStoreOverviewDto>.Ok(new OnlineStoreOverviewDto(
                false, addOn?.Status.ToString(), false, null, null, null, 0m, pendingCharges, null, domainDtos, available, pricing));
        }

        var hasCustomDomain = domains.Any(d => d.Mode != StoreDomainMode.OpplatSubdomain && d.Status == StoreDomainStatus.Active);
        var estimated = (addOn.AddOn?.MonthlyPrice ?? 0m)
            + (addOn.TrafficPlan?.MonthlyPrice ?? 0m)
            + (hasCustomDomain ? options.CustomDomainMonthlyFee : 0m);

        var usage = await db.TenantStoreUsages.AsNoTracking()
            .FirstOrDefaultAsync(u => u.TenantId == tenant.Id && u.CycleStart == addOn.CurrentCycleStart, cancellationToken);
        var usageDto = new StoreUsageDto(
            addOn.CurrentCycleStart,
            usage?.PageViews ?? 0,
            addOn.TrafficPlan?.MaxMonthlyPageViews ?? 0,
            usage?.Orders ?? 0,
            addOn.TrafficPlan?.MaxMonthlyOrders ?? 0);

        return StoreResult<OnlineStoreOverviewDto>.Ok(new OnlineStoreOverviewDto(
            true,
            addOn.Status.ToString(),
            addOn.CancelAtCycleEnd,
            addOn.TrafficPlan is null ? null : ToDto(addOn.TrafficPlan),
            addOn.PendingTrafficPlan is null ? null : ToDto(addOn.PendingTrafficPlan),
            addOn.NextChargeDate,
            OnlineStoreCharges.Round(estimated),
            pendingCharges,
            usageDto,
            domainDtos,
            available,
            pricing));
    }

    /// <summary>Undoes entities saved before a payment that then failed.</summary>
    public static async Task RollbackAsync(AdminTenantCatalogDbContext db, IEnumerable<object> entities, CancellationToken cancellationToken)
    {
        foreach (var entity in entities)
        {
            db.Remove(entity);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class GetOnlineStoreOverviewQueryHandler(AdminTenantCatalogDbContext db, IOptions<OnlineStoreOptions> options)
    : IRequestHandler<GetOnlineStoreOverviewQuery, StoreResult<OnlineStoreOverviewDto>>
{
    public async Task<StoreResult<OnlineStoreOverviewDto>> Handle(GetOnlineStoreOverviewQuery request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        return tenant is null
            ? StoreResult<OnlineStoreOverviewDto>.NotFound("Tenant was not found.")
            : await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
    }
}

public sealed class EnableOnlineStoreCommandHandler(
    AdminTenantCatalogDbContext db,
    IAddOnChargeLedger ledger,
    IAddOnChargeCollector collector,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<EnableOnlineStoreCommand, StoreResult<OnlineStoreOverviewDto>>
{
    public async Task<StoreResult<OnlineStoreOverviewDto>> Handle(EnableOnlineStoreCommand request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotFound("Tenant was not found.");
        }

        var planCode = request.TrafficPlanCode.Trim().ToLowerInvariant();
        var plan = await db.StoreTrafficPlans.FirstOrDefaultAsync(p => p.Code == planCode && p.IsActive, cancellationToken);
        if (plan is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.Invalid("The traffic plan does not exist.");
        }

        var subdomain = request.Subdomain.Trim().ToLowerInvariant();
        if (!OnlineStoreBilling.IsValidSubdomain(subdomain))
        {
            return StoreResult<OnlineStoreOverviewDto>.Invalid(
                "The store address must be 3-40 characters (letters, digits and hyphens) and not a reserved name.");
        }

        var addOnDefinition = await db.PlanAddOns.FirstOrDefaultAsync(a => a.Id == OnlineStoreSeed.OnlineStoreAddOnId, cancellationToken);
        if (addOnDefinition is null || !addOnDefinition.IsActive)
        {
            return StoreResult<OnlineStoreOverviewDto>.Invalid("The online store add-on is not available.");
        }

        var existing = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (existing is not null && existing.Status != AddOnStatus.Cancelled)
        {
            return StoreResult<OnlineStoreOverviewDto>.Conflict("The online store is already enabled.");
        }

        var host = $"{subdomain}.{options.Value.SubdomainRoot}";
        var hostTaken = await db.TenantStoreDomains.AnyAsync(d => d.Host == host && d.TenantId != tenant.Id, cancellationToken);
        if (hostTaken)
        {
            return StoreResult<OnlineStoreOverviewDto>.Conflict("That store address is already taken.");
        }

        var now = DateTime.UtcNow;
        var created = new List<object>();

        var addOn = existing ?? new TenantAddOn { Id = Guid.NewGuid(), TenantId = tenant.Id, AddOnId = addOnDefinition.Id, CreatedAt = now };
        var previousCancelledAt = existing?.CancelledAt;
        addOn.Status = AddOnStatus.Active;
        addOn.EnabledAt = now;
        addOn.CancelledAt = null;
        addOn.CancelAtCycleEnd = false;
        addOn.CurrentCycleStart = now;
        addOn.NextChargeDate = OnlineStoreCharges.NextCycleEnd(now);
        addOn.TrafficPlanId = plan.Id;
        addOn.PendingTrafficPlanId = null;
        addOn.ChargeRetryCount = 0;
        addOn.NextCollectionAttemptAt = null;
        addOn.SuspendedAt = null;
        addOn.ModifiedAt = now;
        if (existing is null)
        {
            db.TenantAddOns.Add(addOn);
            created.Add(addOn);
        }

        var oldSubdomains = await db.TenantStoreDomains
            .Where(d => d.TenantId == tenant.Id && d.Mode == StoreDomainMode.OpplatSubdomain).ToListAsync(cancellationToken);
        db.TenantStoreDomains.RemoveRange(oldSubdomains);

        var hasCustomDomain = await db.TenantStoreDomains.AnyAsync(
            d => d.TenantId == tenant.Id && d.Mode != StoreDomainMode.OpplatSubdomain && d.Status == StoreDomainStatus.Active, cancellationToken);
        var domain = new TenantStoreDomain
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Host = host,
            Mode = StoreDomainMode.OpplatSubdomain,
            Status = StoreDomainStatus.Active,
            IsPrimary = !hasCustomDomain,
            VerifiedAt = now,
            Currency = "EUR",
            CreatedAt = now,
            ModifiedAt = now
        };
        db.TenantStoreDomains.Add(domain);
        created.Add(domain);

        var fee = addOnDefinition.MonthlyPrice + plan.MonthlyPrice;
        if (fee > 0)
        {
            var charge = await ledger.AddChargeAsync(
                tenant.Id, AddOnChargeType.StorePlanFee, $"Online store - {plan.Name} traffic plan",
                fee, $"planfee:{tenant.Id}:{now:yyyyMMddHHmmss}", now, addOn.NextChargeDate, cancellationToken: cancellationToken);
            if (charge is not null)
            {
                created.Add(charge);
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        var collected = await collector.CollectAsync(tenant, cancellationToken);
        if (!collected.Succeeded)
        {
            // Nothing was activated: remove what was written for this attempt.
            created.Remove(addOn);
            if (existing is null)
            {
                db.Remove(addOn);
            }
            else
            {
                existing.Status = AddOnStatus.Cancelled;
                existing.CancelledAt = previousCancelledAt ?? now;
            }

            db.TenantStoreDomains.RemoveRange(created.OfType<TenantStoreDomain>());
            db.TenantAddOnCharges.RemoveRange(created.OfType<TenantAddOnCharge>());
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<OnlineStoreOverviewDto>.PaymentFailed(collected.Error ?? "The payment could not be completed.");
        }

        return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
    }
}

public sealed class ChangeStoreTrafficPlanCommandHandler(
    AdminTenantCatalogDbContext db,
    IAddOnChargeLedger ledger,
    IAddOnChargeCollector collector,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<ChangeStoreTrafficPlanCommand, StoreResult<OnlineStoreOverviewDto>>
{
    public async Task<StoreResult<OnlineStoreOverviewDto>> Handle(ChangeStoreTrafficPlanCommand request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotFound("Tenant was not found.");
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn?.TrafficPlan is not { } current || addOn.Status != AddOnStatus.Active)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotEntitled();
        }

        var code = request.TrafficPlanCode.Trim().ToLowerInvariant();
        var target = await db.StoreTrafficPlans.FirstOrDefaultAsync(p => p.Code == code && p.IsActive, cancellationToken);
        if (target is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.Invalid("The traffic plan does not exist.");
        }

        var now = DateTime.UtcNow;
        if (target.Id == current.Id)
        {
            addOn.PendingTrafficPlanId = null;
            addOn.ModifiedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
        }

        if (target.MonthlyPrice <= current.MonthlyPrice)
        {
            // Downgrades wait for the end of the paid cycle.
            addOn.PendingTrafficPlanId = target.Id;
            addOn.ModifiedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
        }

        var proration = OnlineStoreCharges.UpgradeProration(current.MonthlyPrice, target.MonthlyPrice, now, addOn.CurrentCycleStart, addOn.NextChargeDate);
        TenantAddOnCharge? charge = null;
        if (proration > 0)
        {
            charge = await ledger.AddChargeAsync(
                tenant.Id, AddOnChargeType.PlanChangeProration, $"Upgrade to {target.Name} traffic plan (prorated)",
                proration, $"upgrade:{tenant.Id}:{target.Code}:{now:yyyyMMddHHmmss}", now, addOn.NextChargeDate,
                cancellationToken: cancellationToken);
        }

        addOn.TrafficPlanId = target.Id;
        addOn.TrafficPlan = target;
        addOn.PendingTrafficPlanId = null;
        addOn.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);

        var collected = await collector.CollectAsync(tenant, cancellationToken);
        if (!collected.Succeeded)
        {
            addOn.TrafficPlanId = current.Id;
            addOn.TrafficPlan = current;
            if (charge is not null)
            {
                db.TenantAddOnCharges.Remove(charge);
            }

            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<OnlineStoreOverviewDto>.PaymentFailed(collected.Error ?? "The payment could not be completed.");
        }

        return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
    }
}

public sealed class CancelOnlineStoreCommandHandler(AdminTenantCatalogDbContext db, IOptions<OnlineStoreOptions> options)
    : IRequestHandler<CancelOnlineStoreCommand, StoreResult<OnlineStoreOverviewDto>>
{
    public async Task<StoreResult<OnlineStoreOverviewDto>> Handle(CancelOnlineStoreCommand request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotFound("Tenant was not found.");
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is null || addOn.Status == AddOnStatus.Cancelled)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotEntitled();
        }

        var now = DateTime.UtcNow;
        if (addOn.Status == AddOnStatus.Suspended)
        {
            addOn.Status = AddOnStatus.Cancelled;
            addOn.CancelledAt = now;
        }
        else
        {
            // The store stays online until the end of the cycle the client already paid for.
            addOn.CancelAtCycleEnd = true;
        }

        addOn.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
    }
}

public sealed class ReactivateOnlineStoreCommandHandler(
    AdminTenantCatalogDbContext db,
    IAddOnChargeCollector collector,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<ReactivateOnlineStoreCommand, StoreResult<OnlineStoreOverviewDto>>
{
    public async Task<StoreResult<OnlineStoreOverviewDto>> Handle(ReactivateOnlineStoreCommand request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<OnlineStoreOverviewDto>.NotFound("Tenant was not found.");
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is null || addOn.Status == AddOnStatus.Cancelled)
        {
            return StoreResult<OnlineStoreOverviewDto>.Invalid("The online store was cancelled; enable it again.");
        }

        var now = DateTime.UtcNow;
        if (addOn.Status == AddOnStatus.Suspended)
        {
            var collected = await collector.CollectAsync(tenant, cancellationToken);
            if (!collected.Succeeded)
            {
                return StoreResult<OnlineStoreOverviewDto>.PaymentFailed(collected.Error ?? "The payment could not be completed.");
            }

            addOn.Status = AddOnStatus.Active;
            addOn.SuspendedAt = null;
            addOn.ChargeRetryCount = 0;
            addOn.NextCollectionAttemptAt = null;
        }

        addOn.CancelAtCycleEnd = false;
        addOn.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return await OnlineStoreBilling.OverviewAsync(db, options.Value, tenant, cancellationToken);
    }
}

public sealed class SearchStoreDomainQueryHandler(
    AdminTenantCatalogDbContext db,
    IDomainRegistrarService registrar,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<SearchStoreDomainQuery, StoreResult<IReadOnlyList<StoreDomainOfferDto>>>
{
    private static readonly string[] DefaultSuffixes = [".com", ".es", ".shop"];

    public async Task<StoreResult<IReadOnlyList<StoreDomainOfferDto>>> Handle(SearchStoreDomainQuery request, CancellationToken cancellationToken)
    {
        var name = OnlineStoreBilling.NormalizeHost(request.Name);
        var candidates = name.Contains('.') ? [name] : DefaultSuffixes.Select(suffix => name + suffix).ToArray();
        if (candidates.Any(c => !OnlineStoreBilling.IsValidHost(c)))
        {
            return StoreResult<IReadOnlyList<StoreDomainOfferDto>>.Invalid("The domain name is not valid.");
        }

        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        var addOn = tenant is null ? null : await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is not { Status: AddOnStatus.Active })
        {
            return StoreResult<IReadOnlyList<StoreDomainOfferDto>>.NotEntitled();
        }

        var settings = options.Value;
        var offers = new List<StoreDomainOfferDto>();
        foreach (var candidate in candidates)
        {
            var availability = await registrar.CheckAvailabilityAsync(candidate, cancellationToken);
            offers.Add(new StoreDomainOfferDto(
                availability.Domain,
                availability.Available,
                availability.YearlyCost,
                OnlineStoreCharges.DomainClientPrice(availability.YearlyCost, settings.DomainMarkupPercent, settings.DomainHandlingFee),
                availability.Currency));
        }

        return StoreResult<IReadOnlyList<StoreDomainOfferDto>>.Ok(offers);
    }
}

public sealed class PurchaseStoreDomainCommandHandler(
    AdminTenantCatalogDbContext db,
    IDomainRegistrarService registrar,
    IAddOnChargeLedger ledger,
    IAddOnChargeCollector collector,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<PurchaseStoreDomainCommand, StoreResult<StoreDomainDto>>
{
    public async Task<StoreResult<StoreDomainDto>> Handle(PurchaseStoreDomainCommand request, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var host = OnlineStoreBilling.NormalizeHost(request.Domain);
        if (!OnlineStoreBilling.IsValidHost(host))
        {
            return StoreResult<StoreDomainDto>.Invalid("The domain name is not valid.");
        }

        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<StoreDomainDto>.NotFound("Tenant was not found.");
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is not { Status: AddOnStatus.Active })
        {
            return StoreResult<StoreDomainDto>.NotEntitled();
        }

        if (await HasCustomDomainAsync(tenant.Id, cancellationToken))
        {
            return StoreResult<StoreDomainDto>.Conflict("This store already has a custom domain.");
        }

        if (await db.TenantStoreDomains.AnyAsync(d => d.Host == host, cancellationToken))
        {
            return StoreResult<StoreDomainDto>.Conflict("That domain is already in use.");
        }

        if (string.IsNullOrWhiteSpace(request.RegistrantEmail))
        {
            return StoreResult<StoreDomainDto>.Invalid("A registrant email is required.");
        }

        var availability = await registrar.CheckAvailabilityAsync(host, cancellationToken);
        if (!availability.Available)
        {
            return StoreResult<StoreDomainDto>.Conflict("That domain is not available.");
        }

        var now = DateTime.UtcNow;
        var clientPrice = OnlineStoreCharges.DomainClientPrice(availability.YearlyCost, settings.DomainMarkupPercent, settings.DomainHandlingFee);
        var domain = new TenantStoreDomain
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Host = host,
            Mode = StoreDomainMode.CustomPurchased,
            Status = StoreDomainStatus.Registering,
            IsPrimary = false,
            RegistrarYearlyCost = availability.YearlyCost,
            ClientYearlyPrice = clientPrice,
            Currency = availability.Currency,
            AutoRenew = true,
            CreatedAt = now,
            ModifiedAt = now
        };
        db.TenantStoreDomains.Add(domain);

        var registrationCharge = await ledger.AddChargeAsync(
            tenant.Id, AddOnChargeType.DomainRegistration, $"Domain registration {host} (1 year)",
            clientPrice, $"domainreg:{domain.Id}", now, now.AddYears(1), domain.Id, cancellationToken);
        var proratedFee = OnlineStoreCharges.UpgradeProration(0m, settings.CustomDomainMonthlyFee, now, addOn.CurrentCycleStart, addOn.NextChargeDate);
        var feeCharge = proratedFee > 0
            ? await ledger.AddChargeAsync(
                tenant.Id, AddOnChargeType.PlanChangeProration, "Custom domain (prorated)",
                proratedFee, $"domainfee-first:{domain.Id}", now, addOn.NextChargeDate, domain.Id, cancellationToken)
            : null;
        await db.SaveChangesAsync(cancellationToken);

        // The client pays before Opplat spends money at the registrar.
        var collected = await collector.CollectAsync(tenant, cancellationToken);
        if (!collected.Succeeded)
        {
            await OnlineStoreBilling.RollbackAsync(
                db, new object?[] { domain, registrationCharge, feeCharge }.Where(e => e is not null)!, cancellationToken);
            return StoreResult<StoreDomainDto>.PaymentFailed(collected.Error ?? "The payment could not be completed.");
        }

        var registration = await registrar.RegisterAsync(host, request.RegistrantEmail.Trim(), cancellationToken);
        if (!registration.Succeeded)
        {
            // Registration failed after payment: remove the domain and credit what was charged.
            db.TenantStoreDomains.Remove(domain);
            await ledger.AddChargeAsync(
                tenant.Id, AddOnChargeType.DomainRegistration, $"Credit: domain registration {host} failed",
                -(clientPrice + proratedFee), $"domainrefund:{domain.Id}", cancellationToken: cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<StoreDomainDto>.Conflict(
                $"The registrar could not register the domain ({registration.Error}). The amount charged was credited to your account.");
        }

        var others = await db.TenantStoreDomains.Where(d => d.TenantId == tenant.Id && d.Id != domain.Id).ToListAsync(cancellationToken);
        foreach (var other in others)
        {
            other.IsPrimary = false;
        }

        domain.Status = StoreDomainStatus.Active;
        domain.IsPrimary = true;
        domain.VerifiedAt = now;
        domain.RegistrarReference = registration.Reference;
        domain.ExpiresAt = registration.ExpiresAt;
        domain.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreDomainDto>.Ok(OnlineStoreBilling.ToDto(domain));
    }

    private Task<bool> HasCustomDomainAsync(Guid tenantId, CancellationToken cancellationToken) =>
        db.TenantStoreDomains.AnyAsync(d => d.TenantId == tenantId && d.Mode != StoreDomainMode.OpplatSubdomain, cancellationToken);
}

public sealed class AddOwnedStoreDomainCommandHandler(AdminTenantCatalogDbContext db, IOptions<OnlineStoreOptions> options)
    : IRequestHandler<AddOwnedStoreDomainCommand, StoreResult<StoreDomainDto>>
{
    public async Task<StoreResult<StoreDomainDto>> Handle(AddOwnedStoreDomainCommand request, CancellationToken cancellationToken)
    {
        var host = OnlineStoreBilling.NormalizeHost(request.Host);
        var root = options.Value.SubdomainRoot;
        if (!OnlineStoreBilling.IsValidHost(host) || host == root || host.EndsWith("." + root, StringComparison.Ordinal))
        {
            return StoreResult<StoreDomainDto>.Invalid("The domain name is not valid.");
        }

        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<StoreDomainDto>.NotFound("Tenant was not found.");
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is not { Status: AddOnStatus.Active })
        {
            return StoreResult<StoreDomainDto>.NotEntitled();
        }

        if (await db.TenantStoreDomains.AnyAsync(d => d.TenantId == tenant.Id && d.Mode != StoreDomainMode.OpplatSubdomain, cancellationToken))
        {
            return StoreResult<StoreDomainDto>.Conflict("This store already has a custom domain.");
        }

        if (await db.TenantStoreDomains.AnyAsync(d => d.Host == host, cancellationToken))
        {
            return StoreResult<StoreDomainDto>.Conflict("That domain is already in use.");
        }

        var now = DateTime.UtcNow;
        var domain = new TenantStoreDomain
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            Host = host,
            Mode = StoreDomainMode.CustomOwned,
            Status = StoreDomainStatus.PendingVerification,
            IsPrimary = false,
            Currency = "EUR",
            AutoRenew = false,
            CreatedAt = now,
            ModifiedAt = now
        };
        db.TenantStoreDomains.Add(domain);
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreDomainDto>.Ok(OnlineStoreBilling.ToDto(domain));
    }
}

public sealed class VerifyStoreDomainCommandHandler(
    AdminTenantCatalogDbContext db,
    IDomainOwnershipVerifier verifier,
    IAddOnChargeLedger ledger,
    IAddOnChargeCollector collector,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<VerifyStoreDomainCommand, StoreResult<StoreDomainDto>>
{
    public async Task<StoreResult<StoreDomainDto>> Handle(VerifyStoreDomainCommand request, CancellationToken cancellationToken)
    {
        var tenant = await OnlineStoreBilling.FindTenantAsync(db, request.TenantIdentifier, cancellationToken);
        if (tenant is null)
        {
            return StoreResult<StoreDomainDto>.NotFound("Tenant was not found.");
        }

        var domain = await db.TenantStoreDomains.FirstOrDefaultAsync(d => d.Id == request.DomainId && d.TenantId == tenant.Id, cancellationToken);
        if (domain is null)
        {
            return StoreResult<StoreDomainDto>.NotFound("Domain was not found.");
        }

        if (domain.Status == StoreDomainStatus.Active)
        {
            return StoreResult<StoreDomainDto>.Ok(OnlineStoreBilling.ToDto(domain));
        }

        var addOn = await OnlineStoreBilling.FindStoreAddOnAsync(db, tenant.Id, cancellationToken);
        if (addOn is not { Status: AddOnStatus.Active } || domain.Mode != StoreDomainMode.CustomOwned)
        {
            return StoreResult<StoreDomainDto>.NotEntitled();
        }

        var verification = await verifier.VerifyAsync(domain.Host, cancellationToken);
        if (!verification.Verified)
        {
            return StoreResult<StoreDomainDto>.Invalid(verification.Error ?? "The domain is not pointing to the store yet.");
        }

        var now = DateTime.UtcNow;
        var fee = OnlineStoreCharges.UpgradeProration(0m, options.Value.CustomDomainMonthlyFee, now, addOn.CurrentCycleStart, addOn.NextChargeDate);
        var charge = fee > 0
            ? await ledger.AddChargeAsync(
                tenant.Id, AddOnChargeType.PlanChangeProration, "Custom domain (prorated)",
                fee, $"domainfee-first:{domain.Id}", now, addOn.NextChargeDate, domain.Id, cancellationToken)
            : null;
        await db.SaveChangesAsync(cancellationToken);

        var collected = await collector.CollectAsync(tenant, cancellationToken);
        if (!collected.Succeeded)
        {
            if (charge is not null)
            {
                db.TenantAddOnCharges.Remove(charge);
                await db.SaveChangesAsync(cancellationToken);
            }

            return StoreResult<StoreDomainDto>.PaymentFailed(collected.Error ?? "The payment could not be completed.");
        }

        var others = await db.TenantStoreDomains.Where(d => d.TenantId == tenant.Id && d.Id != domain.Id).ToListAsync(cancellationToken);
        foreach (var other in others)
        {
            other.IsPrimary = false;
        }

        domain.Status = StoreDomainStatus.Active;
        domain.IsPrimary = true;
        domain.VerifiedAt = now;
        domain.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreDomainDto>.Ok(OnlineStoreBilling.ToDto(domain));
    }
}

public sealed class ResolveStoreHostQueryHandler(AdminTenantCatalogDbContext db) : IRequestHandler<ResolveStoreHostQuery, StoreHostDto?>
{
    public async Task<StoreHostDto?> Handle(ResolveStoreHostQuery request, CancellationToken cancellationToken)
    {
        var host = OnlineStoreBilling.NormalizeHost(request.Host);
        var identifier = await db.TenantStoreDomains.AsNoTracking()
            .Where(d => d.Host == host && d.Status == StoreDomainStatus.Active)
            .Select(d => d.Tenant!.Identifier)
            .FirstOrDefaultAsync(cancellationToken);
        return identifier is null ? null : new StoreHostDto(identifier);
    }
}
