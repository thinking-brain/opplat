using Finbuckle.MultiTenant.Abstractions;
using Finbuckle.MultiTenant.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SalesEntities = Opplat.Domain.Entities.Sales;
using InvoicingEntities = Opplat.Domain.Entities.Invoicing;
using InventoryEntities = Opplat.Domain.Entities.Inventory;
using StoreEntities = Opplat.Domain.Entities.Store;
using Opplat.Domain.Models;
using Finbuckle.MultiTenant.EntityFrameworkCore.Extensions;

namespace Opplat.Infrastructure.Persistance.Data;

public class OpplatDbContext(
    DbContextOptions<OpplatDbContext> options,
    IMultiTenantContextAccessor<AppTenantInfo>? tenantAccessor = null) : DbContext(options), IMultiTenantDbContext
{
    private readonly IMultiTenantContextAccessor<AppTenantInfo>? _tenantAccessor = tenantAccessor;
    
    public ITenantInfo? TenantInfo => _tenantAccessor?.MultiTenantContext?.TenantInfo;
    public TenantMismatchMode TenantMismatchMode => TenantMismatchMode.Throw;
    public TenantNotSetMode TenantNotSetMode => TenantNotSetMode.Throw;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.UseIdentityByDefaultColumns();
        base.OnModelCreating(builder);
        
        builder.ConfigureMultiTenant();
        
        builder.ApplyConfigurationsFromAssembly(
            typeof(OpplatDbContext).Assembly,
            t => t.Namespace != null && (
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Common") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Sales") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Invoicing") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Inventory") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Store") ||
                t.Namespace.StartsWith("Opplat.Infrastructure.Persistance.Configurations.Core")));
    }
    
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        this.EnforceMultiTenant();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }
    
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        this.EnforceMultiTenant();
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public DbSet<License> Licenses { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public DbSet<UserNotification> UserNotifications { get; set; }

    // Sales Entities
    public DbSet<SalesEntities.ProductForSale> ProductsForSale { get; set; }
    public DbSet<SalesEntities.Topping> Toppings { get; set; }
    public DbSet<SalesEntities.CostTab> CostTabs { get; set; }
    public DbSet<SalesEntities.ProductTag> ProductTags { get; set; }
    public DbSet<SalesEntities.Annotation> Annotations { get; set; }
    public DbSet<SalesEntities.Sale> Sales { get; set; }
    public DbSet<SalesEntities.PosRegister> PosRegisters { get; set; }
    public DbSet<SalesEntities.PosShift> PosShifts { get; set; }
    public DbSet<SalesEntities.PosCashMovement> PosCashMovements { get; set; }
    public DbSet<SalesEntities.PaymentTerminal> PaymentTerminals { get; set; }
    public DbSet<SalesEntities.SalePayment> SalePayments { get; set; }
    public DbSet<SalesEntities.PaymentAttempt> PaymentAttempts { get; set; }

    // Invoicing Entities
    public DbSet<InvoicingEntities.Customer> Customers { get; set; }
    public DbSet<InvoicingEntities.Invoice> Invoices { get; set; }
    public DbSet<InvoicingEntities.InvoiceLine> InvoiceLines { get; set; }
    public DbSet<InvoicingEntities.InvoiceTaxBreakdown> InvoiceTaxBreakdowns { get; set; }
    public DbSet<InvoicingEntities.InvoiceCounter> InvoiceCounters { get; set; }
    public DbSet<InvoicingEntities.InvoiceFiscalRecord> InvoiceFiscalRecords { get; set; }
    public DbSet<InvoicingEntities.TenantFiscalSettings> TenantFiscalSettings { get; set; }
    public DbSet<InvoicingEntities.TenantLogo> TenantLogos { get; set; }
    public DbSet<InvoicingEntities.TenantOnboardingState> TenantOnboardingStates { get; set; }
    public DbSet<InvoicingEntities.VerifactuChannel> VerifactuChannels { get; set; }

    // Inventory Entities
    public DbSet<InventoryEntities.Product> Products { get; set; }
    public DbSet<InventoryEntities.ProductGroup> ProductGroups { get; set; }
    public DbSet<InventoryEntities.ProductClassification> ProductClassifications { get; set; }
    public DbSet<InventoryEntities.Storage> Storages { get; set; }
    public DbSet<InventoryEntities.ProductMovement> ProductMovements { get; set; }
    public DbSet<InventoryEntities.ProductInventory> Inventories { get; set; }

    // Online store entities
    public DbSet<StoreEntities.StoreSettings> StoreSettings { get; set; }
    public DbSet<StoreEntities.StoreProduct> StoreProducts { get; set; }
    public DbSet<StoreEntities.StoreProductImage> StoreProductImages { get; set; }
    public DbSet<StoreEntities.OnlineOrder> OnlineOrders { get; set; }
    public DbSet<StoreEntities.OnlineOrderLine> OnlineOrderLines { get; set; }
    public DbSet<StoreEntities.StockReservation> StockReservations { get; set; }

    // Online store shoppers (per tenant database, separate from Opplat users)
    public DbSet<StoreEntities.ShopCustomer> ShopCustomers { get; set; }
    public DbSet<StoreEntities.ShopCustomerIdentity> ShopCustomerIdentities { get; set; }
    public DbSet<StoreEntities.ShopCustomerTaxProfile> ShopCustomerTaxProfiles { get; set; }
    public DbSet<StoreEntities.ShopCustomerAddress> ShopCustomerAddresses { get; set; }
    public DbSet<StoreEntities.ShopCustomerPaymentMethod> ShopCustomerPaymentMethods { get; set; }
}
