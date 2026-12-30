using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Administration;
using Opplat.Infrastructure.Persistance.Configurations.Administration;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Store;

/// <summary>
/// Counts storefront page views and orders in memory and flushes them in batches, so public traffic
/// never costs one database write per request. Hard-capped plans are blocked from the buffered totals.
/// </summary>
public sealed class StoreTrafficMeter(
    IServiceScopeFactory scopeFactory,
    ILogger<StoreTrafficMeter> logger,
    TimeProvider? timeProvider = null) : IStoreTrafficMeter
{
    private static readonly TimeSpan StateTtl = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, MeterState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    public async Task<StoreAccessDecision> RecordPageViewAsync(string tenantIdentifier, CancellationToken cancellationToken = default) =>
        await EvaluateViewAsync(tenantIdentifier, count: true, cancellationToken);

    public async Task<StoreAccessDecision> CheckAccessAsync(string tenantIdentifier, CancellationToken cancellationToken = default) =>
        await EvaluateViewAsync(tenantIdentifier, count: false, cancellationToken);

    private async Task<StoreAccessDecision> EvaluateViewAsync(string tenantIdentifier, bool count, CancellationToken cancellationToken)
    {
        var state = await GetStateAsync(tenantIdentifier, cancellationToken);
        lock (state)
        {
            if (state.Limits is null)
            {
                return new StoreAccessDecision(false, StoreAccessDecision.StoreDisabled);
            }

            if (state.Limits.HardCap && state.PersistedViews + state.PendingViews >= state.Limits.MaxPageViews)
            {
                return new StoreAccessDecision(false, StoreAccessDecision.TrafficLimitReached, state.Limits.ShowPoweredByBadge);
            }

            if (count)
            {
                state.PendingViews++;
            }

            return new StoreAccessDecision(true, ShowPoweredByBadge: state.Limits.ShowPoweredByBadge);
        }
    }

    public async Task<StoreAccessDecision> RecordOrderAsync(string tenantIdentifier, CancellationToken cancellationToken = default)
    {
        var state = await GetStateAsync(tenantIdentifier, cancellationToken);
        lock (state)
        {
            if (state.Limits is null)
            {
                return new StoreAccessDecision(false, StoreAccessDecision.StoreDisabled);
            }

            // Orders have no overage price, so the cap is always firm.
            if (state.Limits.MaxOrders > 0 && state.PersistedOrders + state.PendingOrders >= state.Limits.MaxOrders)
            {
                return new StoreAccessDecision(false, StoreAccessDecision.OrderLimitReached, state.Limits.ShowPoweredByBadge);
            }

            state.PendingOrders++;
            return new StoreAccessDecision(true, ShowPoweredByBadge: state.Limits.ShowPoweredByBadge);
        }
    }

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        foreach (var (identifier, state) in _states)
        {
            long views;
            int orders;
            lock (state)
            {
                views = state.PendingViews;
                orders = state.PendingOrders;
                if (views == 0 && orders == 0)
                {
                    continue;
                }

                state.PendingViews = 0;
                state.PendingOrders = 0;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>();
                await PersistAsync(db, state.TenantId, state.CycleStart, views, orders, cancellationToken);
                lock (state)
                {
                    state.PersistedViews += views;
                    state.PersistedOrders += orders;
                }
            }
            catch (Exception ex)
            {
                // Put the counts back so the next flush retries them.
                lock (state)
                {
                    state.PendingViews += views;
                    state.PendingOrders += orders;
                }

                logger.LogError(ex, "Failed to flush store traffic for {Tenant}", identifier);
            }
        }
    }

    private async Task PersistAsync(
        AdminTenantCatalogDbContext db, Guid tenantId, DateTime cycleStart, long views, int orders, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var usage = await db.TenantStoreUsages.FirstOrDefaultAsync(u => u.TenantId == tenantId && u.CycleStart == cycleStart, cancellationToken);
        if (usage is null)
        {
            usage = new TenantStoreUsage { Id = Guid.NewGuid(), TenantId = tenantId, CycleStart = cycleStart, CreatedAt = now };
            db.TenantStoreUsages.Add(usage);
        }

        usage.PageViews += views;
        usage.Orders += orders;
        usage.ModifiedAt = now;

        var plan = await db.TenantAddOns
            .Where(a => a.TenantId == tenantId && a.AddOnId == OnlineStoreSeed.OnlineStoreAddOnId)
            .Select(a => a.TrafficPlan)
            .FirstOrDefaultAsync(cancellationToken);
        if (plan is not null && plan.MaxMonthlyPageViews > 0)
        {
            if (!usage.LimitNotified80 && usage.PageViews >= plan.MaxMonthlyPageViews * 0.8m)
            {
                usage.LimitNotified80 = true;
                logger.LogWarning("Tenant {TenantId} used 80% of its store traffic plan {Plan}", tenantId, plan.Code);
            }

            if (!usage.LimitNotified100 && usage.PageViews >= plan.MaxMonthlyPageViews)
            {
                usage.LimitNotified100 = true;
                logger.LogWarning("Tenant {TenantId} reached its store traffic limit of plan {Plan}", tenantId, plan.Code);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<MeterState> GetStateAsync(string tenantIdentifier, CancellationToken cancellationToken)
    {
        var key = tenantIdentifier.Trim().ToLowerInvariant();
        var now = _clock.GetUtcNow().UtcDateTime;
        var state = _states.GetOrAdd(key, _ => new MeterState());
        if (state.LoadedAt is { } loadedAt && now - loadedAt < StateTtl)
        {
            return state;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>();
        var addOn = await db.TenantAddOns
            .AsNoTracking()
            .Include(a => a.TrafficPlan)
            .Where(a => a.Tenant!.Identifier == key && a.AddOnId == OnlineStoreSeed.OnlineStoreAddOnId)
            .FirstOrDefaultAsync(cancellationToken);

        StoreLimits? limits = null;
        long persistedViews = 0;
        var persistedOrders = 0;
        if (addOn is { Status: AddOnStatus.Active, TrafficPlan: { } plan })
        {
            limits = new StoreLimits(
                plan.Code, plan.MaxMonthlyPageViews, plan.MaxMonthlyOrders, plan.MaxImageStorageGb, plan.HardCap, plan.ShowPoweredByBadge);
            var usage = await db.TenantStoreUsages
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.TenantId == addOn.TenantId && u.CycleStart == addOn.CurrentCycleStart, cancellationToken);
            persistedViews = usage?.PageViews ?? 0;
            persistedOrders = usage?.Orders ?? 0;
        }

        lock (state)
        {
            state.TenantId = addOn?.TenantId ?? Guid.Empty;
            state.CycleStart = addOn?.CurrentCycleStart ?? default;
            state.Limits = limits;
            state.PersistedViews = persistedViews;
            state.PersistedOrders = persistedOrders;
            state.LoadedAt = now;
        }

        return state;
    }

    private sealed class MeterState
    {
        public Guid TenantId;
        public DateTime CycleStart;
        public StoreLimits? Limits;
        public long PersistedViews;
        public int PersistedOrders;
        public long PendingViews;
        public int PendingOrders;
        public DateTime? LoadedAt;
    }
}

public sealed class StoreTrafficFlushWorker(
    IStoreTrafficMeter meter,
    IOptions<OnlineStoreOptions> options,
    ILogger<StoreTrafficFlushWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(options.Value.TrafficFlushInterval, stoppingToken);
                await meter.FlushAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error while flushing store traffic");
            }
        }

        // Do not lose the last buffered counts on shutdown.
        await meter.FlushAsync(CancellationToken.None);
    }
}
