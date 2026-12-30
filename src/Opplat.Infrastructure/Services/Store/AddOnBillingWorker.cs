using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Services;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Store;

/// <summary>
/// Rolls online-store billing cycles forward (fees in advance, traffic overage in arrears),
/// renews purchased domains and collects the pending charges, suspending stores whose card keeps failing.
/// </summary>
public sealed class AddOnBillingWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<OnlineStoreOptions> options,
    ILogger<AddOnBillingWorker> logger) : BackgroundService
{
    private const int BatchSize = 50;
    private readonly OnlineStoreOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in AddOnBillingWorker tick");
            }

            await Task.Delay(_options.BillingInterval, stoppingToken);
        }
    }

    internal async Task ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>();
        var ledger = scope.ServiceProvider.GetRequiredService<IAddOnChargeLedger>();
        var collector = scope.ServiceProvider.GetRequiredService<IAddOnChargeCollector>();
        var registrar = scope.ServiceProvider.GetRequiredService<IDomainRegistrarService>();

        await RollCyclesAsync(db, ledger, cancellationToken);
        await RenewDomainsAsync(db, ledger, registrar, cancellationToken);
        await CollectPendingAsync(db, collector, cancellationToken);
    }

    private async Task RollCyclesAsync(AdminTenantCatalogDbContext db, IAddOnChargeLedger ledger, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var due = await db.TenantAddOns
            .Include(a => a.AddOn)
            .Include(a => a.TrafficPlan)
            .Include(a => a.PendingTrafficPlan)
            .Where(a => a.Status == AddOnStatus.Active && a.NextChargeDate <= now)
            .OrderBy(a => a.NextChargeDate)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var addOn in due)
        {
            try
            {
                await RollCycleAsync(db, ledger, addOn, now, cancellationToken);
            }
            catch (Exception ex)
            {
                db.ChangeTracker.Clear();
                logger.LogError(ex, "Failed to roll the online-store cycle for tenant {TenantId}", addOn.TenantId);
            }
        }
    }

    private async Task RollCycleAsync(
        AdminTenantCatalogDbContext db, IAddOnChargeLedger ledger, TenantAddOn addOn, DateTime now, CancellationToken cancellationToken)
    {
        var endingCycleStart = addOn.CurrentCycleStart;
        var newCycleStart = addOn.NextChargeDate;
        var newCycleEnd = OnlineStoreCharges.NextCycleEnd(newCycleStart);
        var cycleKey = newCycleStart.ToString("yyyyMMdd");

        if (addOn.TrafficPlan is { } endingPlan)
        {
            var usage = await db.TenantStoreUsages
                .FirstOrDefaultAsync(u => u.TenantId == addOn.TenantId && u.CycleStart == endingCycleStart, cancellationToken);
            if (usage is { OverageBilled: false })
            {
                var overage = OnlineStoreCharges.TrafficOverage(endingPlan, usage.PageViews);
                if (overage > 0)
                {
                    await ledger.AddChargeAsync(
                        addOn.TenantId, AddOnChargeType.TrafficOverage,
                        $"Online store traffic overage ({usage.PageViews:N0} views on plan {endingPlan.Name})",
                        overage, $"overage:{addOn.TenantId}:{endingCycleStart:yyyyMMdd}",
                        endingCycleStart, newCycleStart, cancellationToken: cancellationToken);
                }

                usage.OverageBilled = true;
                usage.ModifiedAt = now;
            }
        }

        if (addOn.CancelAtCycleEnd)
        {
            addOn.Status = AddOnStatus.Cancelled;
            addOn.CancelledAt = now;
            addOn.ModifiedAt = now;

            var purchased = await db.TenantStoreDomains
                .Where(d => d.TenantId == addOn.TenantId && d.Mode == StoreDomainMode.CustomPurchased)
                .ToListAsync(cancellationToken);
            foreach (var domain in purchased)
            {
                domain.AutoRenew = false;
                domain.ModifiedAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        if (addOn.PendingTrafficPlan is { } pendingPlan)
        {
            addOn.TrafficPlanId = pendingPlan.Id;
            addOn.TrafficPlan = pendingPlan;
            addOn.PendingTrafficPlanId = null;
            addOn.PendingTrafficPlan = null;
        }

        var fee = (addOn.AddOn?.MonthlyPrice ?? 0m) + (addOn.TrafficPlan?.MonthlyPrice ?? 0m);
        if (fee > 0)
        {
            await ledger.AddChargeAsync(
                addOn.TenantId, AddOnChargeType.StorePlanFee,
                $"Online store - {addOn.TrafficPlan?.Name} traffic plan",
                fee, $"planfee:{addOn.TenantId}:{cycleKey}", newCycleStart, newCycleEnd, cancellationToken: cancellationToken);
        }

        var hasCustomDomain = await db.TenantStoreDomains.AnyAsync(
            d => d.TenantId == addOn.TenantId
                && d.Mode != StoreDomainMode.OpplatSubdomain
                && d.Status == StoreDomainStatus.Active,
            cancellationToken);
        if (hasCustomDomain && _options.CustomDomainMonthlyFee > 0)
        {
            await ledger.AddChargeAsync(
                addOn.TenantId, AddOnChargeType.CustomDomainFee,
                "Online store - custom domain",
                _options.CustomDomainMonthlyFee, $"domainfee:{addOn.TenantId}:{cycleKey}", newCycleStart, newCycleEnd,
                cancellationToken: cancellationToken);
        }

        addOn.CurrentCycleStart = newCycleStart;
        addOn.NextChargeDate = newCycleEnd;
        addOn.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task RenewDomainsAsync(
        AdminTenantCatalogDbContext db, IAddOnChargeLedger ledger, IDomainRegistrarService registrar, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var horizon = now.AddDays(30);
        var domains = await db.TenantStoreDomains
            .Where(d => d.Mode == StoreDomainMode.CustomPurchased
                && d.Status == StoreDomainStatus.Active
                && d.AutoRenew
                && d.ExpiresAt != null
                && d.ExpiresAt <= horizon)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var domain in domains)
        {
            var renewal = await registrar.RenewAsync(domain.Host, domain.RegistrarReference ?? string.Empty, cancellationToken);
            if (!renewal.Succeeded || renewal.ExpiresAt is null)
            {
                logger.LogError("Renewal of domain {Host} failed: {Error}", domain.Host, renewal.Error);
                continue;
            }

            // Bill the client for the year we just renewed; the key makes a retried tick harmless.
            await ledger.AddChargeAsync(
                domain.TenantId, AddOnChargeType.DomainRenewal,
                $"Domain renewal {domain.Host}", domain.ClientYearlyPrice,
                $"domainrenew:{domain.Id}:{renewal.ExpiresAt:yyyyMMdd}", now, renewal.ExpiresAt,
                domain.Id, cancellationToken);
            domain.ExpiresAt = renewal.ExpiresAt;
            domain.ModifiedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task CollectPendingAsync(AdminTenantCatalogDbContext db, IAddOnChargeCollector collector, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var tenantIds = await db.TenantAddOnCharges
            .Where(c => c.Status == AddOnChargeStatus.Pending)
            .Select(c => c.TenantId)
            .Distinct()
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var tenantId in tenantIds)
        {
            var addOn = await db.TenantAddOns.FirstOrDefaultAsync(a => a.TenantId == tenantId, cancellationToken);
            // Suspended stores are only retried when the client asks to reactivate.
            if (addOn is null || addOn.Status == AddOnStatus.Suspended || addOn.NextCollectionAttemptAt > now)
            {
                continue;
            }

            var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
            if (tenant is null)
            {
                continue;
            }

            var result = await collector.CollectAsync(tenant, cancellationToken);
            if (result.Succeeded)
            {
                addOn.ChargeRetryCount = 0;
                addOn.NextCollectionAttemptAt = null;
            }
            else
            {
                addOn.ChargeRetryCount++;
                if (addOn.ChargeRetryCount > _options.MaxChargeRetries && addOn.Status == AddOnStatus.Active)
                {
                    addOn.Status = AddOnStatus.Suspended;
                    addOn.SuspendedAt = now;
                    logger.LogWarning("Online store suspended for tenant {Identifier}: {Error}", tenant.Identifier, result.Error);
                }
                else
                {
                    addOn.NextCollectionAttemptAt = now.Add(RetryBackoff(addOn.ChargeRetryCount));
                }
            }

            addOn.ModifiedAt = now;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    internal static TimeSpan RetryBackoff(int retryCount) => retryCount switch
    {
        1 => TimeSpan.FromDays(1),
        2 => TimeSpan.FromDays(3),
        _ => TimeSpan.FromDays(7)
    };
}
