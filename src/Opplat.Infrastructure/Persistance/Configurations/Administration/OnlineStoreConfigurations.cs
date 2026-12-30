using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Opplat.Domain.Entities.Administration;

namespace Opplat.Infrastructure.Persistance.Configurations.Administration;

public static class OnlineStoreSeed
{
    public static readonly Guid OnlineStoreAddOnId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    public static readonly Guid FreeTrafficPlanId = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    public static readonly Guid StarterTrafficPlanId = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    public static readonly Guid GrowthTrafficPlanId = Guid.Parse("00000000-0000-0000-0000-0000000000b3");
    public static readonly Guid ScaleTrafficPlanId = Guid.Parse("00000000-0000-0000-0000-0000000000b4");

    public const string OnlineStoreCode = "online-store";

    internal static readonly DateTime SeededAt = new(2026, 10, 26, 0, 0, 0, DateTimeKind.Utc);
}

public sealed class PlanAddOnConfiguration : IEntityTypeConfiguration<PlanAddOn>
{
    public void Configure(EntityTypeBuilder<PlanAddOn> builder)
    {
        builder.ToTable("plan_add_ons");
        builder.Property(a => a.Code).HasMaxLength(64).IsRequired();
        builder.Property(a => a.Name).HasMaxLength(128).IsRequired();
        builder.Property(a => a.Description).HasMaxLength(512);
        builder.Property(a => a.MonthlyPrice).HasPrecision(12, 2);
        builder.Property(a => a.Currency).HasMaxLength(3).IsRequired();
        builder.HasIndex(a => a.Code).IsUnique();

        builder.HasData(new PlanAddOn
        {
            Id = OnlineStoreSeed.OnlineStoreAddOnId,
            Code = OnlineStoreSeed.OnlineStoreCode,
            Name = "Online store",
            Description = "Public storefront integrated with products and inventory.",
            MonthlyPrice = 0m,
            Currency = "EUR",
            IsActive = true,
            CreatedAt = OnlineStoreSeed.SeededAt,
            ModifiedAt = OnlineStoreSeed.SeededAt
        });
    }
}

public sealed class StoreTrafficPlanConfiguration : IEntityTypeConfiguration<StoreTrafficPlan>
{
    public void Configure(EntityTypeBuilder<StoreTrafficPlan> builder)
    {
        builder.ToTable("store_traffic_plans");
        builder.Property(p => p.Code).HasMaxLength(32).IsRequired();
        builder.Property(p => p.Name).HasMaxLength(64).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(512);
        builder.Property(p => p.Currency).HasMaxLength(3).IsRequired();
        builder.Property(p => p.MonthlyPrice).HasPrecision(12, 2);
        builder.Property(p => p.MaxImageStorageGb).HasPrecision(10, 2);
        builder.Property(p => p.OverageBlockPrice).HasPrecision(12, 2);
        builder.Property(p => p.OverageCapMultiplier).HasPrecision(6, 2);
        builder.HasIndex(p => p.Code).IsUnique();

        builder.HasData(
            Plan(OnlineStoreSeed.FreeTrafficPlanId, "free", "Free", "No extra cost. Store pauses when the monthly limits are reached.",
                0m, 2_000, 50, 1m, hardCap: true, 0, 0m, badge: true, 1),
            Plan(OnlineStoreSeed.StarterTrafficPlanId, "starter", "Starter", "Small shops with regular visitors.",
                9m, 20_000, 300, 5m, hardCap: false, 10_000, 1.50m, badge: false, 2),
            Plan(OnlineStoreSeed.GrowthTrafficPlanId, "growth", "Growth", "Growing shops and seasonal campaigns.",
                29m, 100_000, 1_500, 20m, hardCap: false, 10_000, 1.20m, badge: false, 3),
            Plan(OnlineStoreSeed.ScaleTrafficPlanId, "scale", "Scale", "High-traffic shops with unlimited orders.",
                79m, 500_000, 0, 100m, hardCap: false, 10_000, 1.00m, badge: false, 4));
    }

    private static StoreTrafficPlan Plan(
        Guid id, string code, string name, string description, decimal price, long views, int orders, decimal storageGb,
        bool hardCap, int blockViews, decimal blockPrice, bool badge, int sortOrder) => new()
    {
        Id = id,
        Code = code,
        Name = name,
        Description = description,
        MonthlyPrice = price,
        Currency = "EUR",
        MaxMonthlyPageViews = views,
        MaxMonthlyOrders = orders,
        MaxImageStorageGb = storageGb,
        HardCap = hardCap,
        OverageBlockViews = blockViews,
        OverageBlockPrice = blockPrice,
        OverageCapMultiplier = 3m,
        ShowPoweredByBadge = badge,
        SortOrder = sortOrder,
        IsActive = true,
        CreatedAt = OnlineStoreSeed.SeededAt,
        ModifiedAt = OnlineStoreSeed.SeededAt
    };
}

public sealed class TenantAddOnConfiguration : IEntityTypeConfiguration<TenantAddOn>
{
    public void Configure(EntityTypeBuilder<TenantAddOn> builder)
    {
        builder.ToTable("tenant_add_ons");
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.HasOne(a => a.Tenant).WithMany().HasForeignKey(a => a.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(a => a.AddOn).WithMany().HasForeignKey(a => a.AddOnId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.TrafficPlan).WithMany().HasForeignKey(a => a.TrafficPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.PendingTrafficPlan).WithMany().HasForeignKey(a => a.PendingTrafficPlanId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.TenantId, a.AddOnId }).IsUnique();
        builder.HasIndex(a => a.NextChargeDate);
    }
}

public sealed class TenantStoreDomainConfiguration : IEntityTypeConfiguration<TenantStoreDomain>
{
    public void Configure(EntityTypeBuilder<TenantStoreDomain> builder)
    {
        builder.ToTable("tenant_store_domains");
        builder.Property(d => d.Host).HasMaxLength(253).IsRequired();
        builder.Property(d => d.Mode).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(d => d.RegistrarReference).HasMaxLength(128);
        builder.Property(d => d.RegistrarYearlyCost).HasPrecision(12, 2);
        builder.Property(d => d.ClientYearlyPrice).HasPrecision(12, 2);
        builder.Property(d => d.Currency).HasMaxLength(3).IsRequired();
        builder.HasOne(d => d.Tenant).WithMany().HasForeignKey(d => d.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => d.Host).IsUnique();
        builder.HasIndex(d => d.TenantId);
    }
}

public sealed class TenantStoreUsageConfiguration : IEntityTypeConfiguration<TenantStoreUsage>
{
    public void Configure(EntityTypeBuilder<TenantStoreUsage> builder)
    {
        builder.ToTable("tenant_store_usage");
        builder.HasOne(u => u.Tenant).WithMany().HasForeignKey(u => u.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(u => new { u.TenantId, u.CycleStart }).IsUnique();
    }
}

public sealed class TenantAddOnChargeConfiguration : IEntityTypeConfiguration<TenantAddOnCharge>
{
    public void Configure(EntityTypeBuilder<TenantAddOnCharge> builder)
    {
        builder.ToTable("tenant_add_on_charges");
        builder.Property(c => c.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(c => c.Description).HasMaxLength(256).IsRequired();
        builder.Property(c => c.Amount).HasPrecision(12, 2);
        builder.Property(c => c.Currency).HasMaxLength(3).IsRequired();
        builder.Property(c => c.ReferenceKey).HasMaxLength(200).IsRequired();
        builder.HasOne(c => c.Tenant).WithMany().HasForeignKey(c => c.TenantId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.ReferenceKey).IsUnique();
        builder.HasIndex(c => new { c.TenantId, c.Status });
    }
}
