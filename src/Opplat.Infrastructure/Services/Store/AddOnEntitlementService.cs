using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Services;
using Opplat.Infrastructure.Persistance.Configurations.Administration;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Store;

public sealed class AddOnEntitlementService(AdminTenantCatalogDbContext db) : IAddOnEntitlementService
{
    public async Task<StoreEntitlement> GetStoreEntitlementAsync(string tenantIdentifier, CancellationToken cancellationToken = default)
    {
        var identifier = tenantIdentifier.Trim().ToLowerInvariant();
        var tenantId = await db.Tenants
            .AsNoTracking()
            .Where(t => t.Identifier == identifier)
            .Select(t => (Guid?)t.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (tenantId is null)
        {
            return StoreEntitlement.None(Guid.Empty);
        }

        var addOn = await db.TenantAddOns
            .AsNoTracking()
            .Include(a => a.TrafficPlan)
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.AddOnId == OnlineStoreSeed.OnlineStoreAddOnId, cancellationToken);

        if (addOn?.TrafficPlan is not { } plan)
        {
            return StoreEntitlement.None(tenantId.Value);
        }

        var limits = new StoreLimits(
            plan.Code, plan.MaxMonthlyPageViews, plan.MaxMonthlyOrders, plan.MaxImageStorageGb, plan.HardCap, plan.ShowPoweredByBadge);
        return new StoreEntitlement(tenantId.Value, addOn.Status, limits);
    }
}
