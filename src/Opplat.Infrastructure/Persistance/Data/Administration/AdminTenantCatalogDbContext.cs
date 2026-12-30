using Microsoft.EntityFrameworkCore;
using Opplat.Domain.Entities.Administration;

namespace Opplat.Infrastructure.Persistance.Data.Administration;

public sealed class AdminTenantCatalogDbContext(DbContextOptions<AdminTenantCatalogDbContext> options) : DbContext(options)
{
    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();
    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<TenantUser> TenantUsers => Set<TenantUser>();
    public DbSet<DatabaseInstance> DatabaseInstances => Set<DatabaseInstance>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<TenantPaymentMethod> TenantPaymentMethods => Set<TenantPaymentMethod>();
    public DbSet<SubscriptionInvoice> SubscriptionInvoices => Set<SubscriptionInvoice>();
    public DbSet<RedsysTransaction> RedsysTransactions => Set<RedsysTransaction>();
    public DbSet<PlanAddOn> PlanAddOns => Set<PlanAddOn>();
    public DbSet<StoreTrafficPlan> StoreTrafficPlans => Set<StoreTrafficPlan>();
    public DbSet<TenantAddOn> TenantAddOns => Set<TenantAddOn>();
    public DbSet<TenantStoreDomain> TenantStoreDomains => Set<TenantStoreDomain>();
    public DbSet<TenantStoreUsage> TenantStoreUsages => Set<TenantStoreUsage>();
    public DbSet<TenantAddOnCharge> TenantAddOnCharges => Set<TenantAddOnCharge>();
    public DbSet<PlatformFiscalSettings> PlatformFiscalSettings => Set<PlatformFiscalSettings>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.ApplyConfigurationsFromAssembly(
            typeof(AdminTenantCatalogDbContext).Assembly,
            t => t.Namespace != null && (
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Common") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Administration")));
    }
}
