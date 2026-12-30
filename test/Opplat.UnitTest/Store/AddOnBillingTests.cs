using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Admin.AddOns;
using Opplat.Application.Features.Store;
using Opplat.Domain.Entities.Administration;
using Opplat.Infrastructure.Persistance.Configurations.Administration;
using Opplat.Infrastructure.Persistance.Data.Administration;
using Opplat.Infrastructure.Services.Store;

namespace Opplat.UnitTest.Store;

public sealed class AddOnBillingTests
{
    private static readonly DateTime CycleStart = DateTime.UtcNow.AddDays(-31);

    [Fact]
    public async Task CycleRollover_ChargesPlanFeeAndAdvancesCycle()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId);

        await RunWorkerAsync(provider);

        var db = Db(provider);
        var addOn = await db.TenantAddOns.SingleAsync();
        Assert.Equal(CycleStart.AddMonths(1), addOn.CurrentCycleStart);
        Assert.Equal(CycleStart.AddMonths(2), addOn.NextChargeDate);
        Assert.Equal([9m], gateway.Charges);
        var invoice = await db.SubscriptionInvoices.SingleAsync();
        Assert.Equal(9m, invoice.AmountDue);
        Assert.All(await db.TenantAddOnCharges.ToListAsync(), c => Assert.Equal(AddOnChargeStatus.Paid, c.Status));
    }

    [Fact]
    public async Task CycleRollover_AddsTrafficOverageOfTheClosedCycle()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId, usageViews: 35_000);

        await RunWorkerAsync(provider);

        Assert.Equal([12m], gateway.Charges);
        Assert.True((await Db(provider).TenantStoreUsages.SingleAsync()).OverageBilled);
    }

    [Fact]
    public async Task CycleRollover_FreePlanNeverCallsTheGateway()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.FreeTrafficPlanId, usageViews: 500_000);

        await RunWorkerAsync(provider);

        Assert.Empty(gateway.Charges);
        Assert.Empty(await Db(provider).TenantAddOnCharges.ToListAsync());
    }

    [Fact]
    public async Task CancelAtCycleEnd_StopsBillingAndMarksCancelled()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId, cancelAtCycleEnd: true);

        await RunWorkerAsync(provider);

        Assert.Empty(gateway.Charges);
        Assert.Equal(AddOnStatus.Cancelled, (await Db(provider).TenantAddOns.SingleAsync()).Status);
    }

    [Fact]
    public async Task FailedCollection_IsRetriedThenSuspendsTheStore()
    {
        var gateway = new StubGateway { Succeed = false };
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            await RunWorkerAsync(provider);
            var db = Db(provider);
            var addOn = await db.TenantAddOns.SingleAsync();
            addOn.NextCollectionAttemptAt = null;
            await db.SaveChangesAsync();
        }

        var final = await Db(provider).TenantAddOns.SingleAsync();
        Assert.Equal(AddOnStatus.Suspended, final.Status);
        Assert.NotNull(final.SuspendedAt);
    }

    [Fact]
    public async Task Enable_RollsBackWhenThePaymentFails()
    {
        var gateway = new StubGateway { Succeed = false };
        await using var provider = await CreateProviderAsync(gateway, planId: null);
        await using var scope = provider.CreateAsyncScope();
        var handler = new EnableOnlineStoreCommandHandler(
            scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeLedger>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeCollector>(),
            scope.ServiceProvider.GetRequiredService<IOptions<OnlineStoreOptions>>());

        var result = await handler.Handle(new EnableOnlineStoreCommand("tenant-1", "starter", "mi-tienda"), CancellationToken.None);

        Assert.Equal(StoreErrorKind.PaymentFailed, result.Error);
        var db = Db(provider);
        Assert.Empty(await db.TenantAddOns.ToListAsync());
        Assert.Empty(await db.TenantStoreDomains.ToListAsync());
        Assert.Empty(await db.TenantAddOnCharges.ToListAsync());
    }

    [Fact]
    public async Task Enable_FreePlanNeedsNoPaymentMethod()
    {
        var gateway = new StubGateway { Succeed = false };
        await using var provider = await CreateProviderAsync(gateway, planId: null);
        await using var scope = provider.CreateAsyncScope();
        var handler = new EnableOnlineStoreCommandHandler(
            scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeLedger>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeCollector>(),
            scope.ServiceProvider.GetRequiredService<IOptions<OnlineStoreOptions>>());

        var result = await handler.Handle(new EnableOnlineStoreCommand("tenant-1", "free", "mi-tienda"), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Empty(gateway.Charges);
        Assert.Equal("mi-tienda.shop.opplat.local", (await Db(provider).TenantStoreDomains.SingleAsync()).Host);
    }

    [Fact]
    public async Task PurchaseDomain_CreditsTheClientWhenTheRegistrarFails()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId, nextChargeInFuture: true);
        await using var scope = provider.CreateAsyncScope();
        var handler = new PurchaseStoreDomainCommandHandler(
            scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>(),
            new FailingRegistrar(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeLedger>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeCollector>(),
            scope.ServiceProvider.GetRequiredService<IOptions<OnlineStoreOptions>>());

        var result = await handler.Handle(new PurchaseStoreDomainCommand("tenant-1", "mitienda.com", "owner@example.com"), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Conflict, result.Error);
        var db = Db(provider);
        Assert.Empty(await db.TenantStoreDomains.ToListAsync());
        var credit = await db.TenantAddOnCharges.SingleAsync(c => c.Status == AddOnChargeStatus.Pending);
        Assert.True(credit.Amount < 0);
        Assert.Single(gateway.Charges);
    }

    [Fact]
    public async Task PurchaseDomain_BillsMarkupAndHandlingFee()
    {
        var gateway = new StubGateway();
        await using var provider = await CreateProviderAsync(gateway, OnlineStoreSeed.StarterTrafficPlanId, nextChargeInFuture: true);
        await using var scope = provider.CreateAsyncScope();
        var handler = new PurchaseStoreDomainCommandHandler(
            scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>(),
            scope.ServiceProvider.GetRequiredService<IDomainRegistrarService>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeLedger>(),
            scope.ServiceProvider.GetRequiredService<IAddOnChargeCollector>(),
            scope.ServiceProvider.GetRequiredService<IOptions<OnlineStoreOptions>>());

        var result = await handler.Handle(new PurchaseStoreDomainCommand("tenant-1", "mitienda.com", "owner@example.com"), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(16.40m, result.Data!.ClientYearlyPrice); // 12 * 1.20 + 2
        Assert.Equal("Active", result.Data.Status);
        Assert.True(result.Data.IsPrimary);
    }

    private static AdminTenantCatalogDbContext Db(ServiceProvider provider) =>
        provider.CreateScope().ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>();

    private static async Task RunWorkerAsync(ServiceProvider provider)
    {
        var worker = new AddOnBillingWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<IOptions<OnlineStoreOptions>>(),
            NullLogger<AddOnBillingWorker>.Instance);
        await worker.ProcessBatchAsync(CancellationToken.None);
    }

    private static async Task<ServiceProvider> CreateProviderAsync(
        StubGateway gateway,
        Guid? planId,
        long usageViews = 0,
        bool cancelAtCycleEnd = false,
        bool nextChargeInFuture = false)
    {
        var databaseName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddSingleton(gateway);
        services.AddScoped<IPaymentGatewayService>(sp => sp.GetRequiredService<StubGateway>());
        services.AddScoped<IAddOnChargeLedger, AddOnChargeLedger>();
        services.AddScoped<IAddOnChargeCollector, AddOnChargeCollector>();
        services.AddScoped<IDomainRegistrarService, MockDomainRegistrarService>();
        services.AddLogging();
        services.AddSingleton<IOptions<OnlineStoreOptions>>(Options.Create(new OnlineStoreOptions()));
        services.AddDbContext<AdminTenantCatalogDbContext>(options => options.UseInMemoryDatabase(databaseName));
        var provider = services.BuildServiceProvider();

        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminTenantCatalogDbContext>();
        await db.Database.EnsureCreatedAsync();

        var plan = await db.SubscriptionPlans.AddAsync(new SubscriptionPlan
        {
            Id = Guid.NewGuid(), Name = "Basic", PricingMonthly = 10, PricingAnnual = 100, Currency = "EUR",
            CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow
        });
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Identifier = "tenant-1",
            Name = "Tenant 1",
            DatabaseSchema = "tenant_1",
            DatabaseInstanceId = Guid.NewGuid(),
            SubscriptionPlanId = plan.Entity.Id,
            StripeSubscriptionId = "sub_1",
            CreatedAt = DateTime.UtcNow,
            ModifiedAt = DateTime.UtcNow
        };
        db.Tenants.Add(tenant);

        if (planId is { } trafficPlanId)
        {
            var cycleStart = nextChargeInFuture ? DateTime.UtcNow.AddDays(-10) : CycleStart;
            db.TenantAddOns.Add(new TenantAddOn
            {
                Id = Guid.NewGuid(),
                TenantId = tenant.Id,
                AddOnId = OnlineStoreSeed.OnlineStoreAddOnId,
                Status = AddOnStatus.Active,
                EnabledAt = cycleStart,
                CurrentCycleStart = cycleStart,
                NextChargeDate = nextChargeInFuture ? cycleStart.AddMonths(1) : cycleStart.AddMonths(1),
                TrafficPlanId = trafficPlanId,
                CancelAtCycleEnd = cancelAtCycleEnd,
                CreatedAt = DateTime.UtcNow,
                ModifiedAt = DateTime.UtcNow
            });
            if (usageViews > 0)
            {
                db.TenantStoreUsages.Add(new TenantStoreUsage
                {
                    Id = Guid.NewGuid(), TenantId = tenant.Id, CycleStart = cycleStart, PageViews = usageViews,
                    CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow
                });
            }
        }

        await db.SaveChangesAsync();
        return provider;
    }

    private sealed class FailingRegistrar : IDomainRegistrarService
    {
        public Task<DomainAvailability> CheckAvailabilityAsync(string domain, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DomainAvailability(domain, true, 12m, "EUR"));

        public Task<DomainRegistrationResult> RegisterAsync(string domain, string registrantEmail, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DomainRegistrationResult(false, Error: "registry down"));

        public Task<DomainRegistrationResult> RenewAsync(string domain, string registrarReference, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DomainRegistrationResult(false, Error: "registry down"));
    }

    internal sealed class StubGateway : IPaymentGatewayService
    {
        public bool Succeed { get; set; } = true;

        public List<decimal> Charges { get; } = [];

        public Task<PaymentGatewayResult> ChargeAsync(string subscriptionId, decimal amount, string currency, string description, CancellationToken cancellationToken = default)
        {
            if (!Succeed)
            {
                return Task.FromResult(new PaymentGatewayResult(false, Error: "card declined"));
            }

            Charges.Add(amount);
            return Task.FromResult(new PaymentGatewayResult(true, $"inv_{Guid.NewGuid():N}"));
        }

        public Task<PaymentGatewayCardResult> CreatePaymentMethodAsync(string cardNumber, int expMonth, int expYear, string cvc, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewayResult> CreateCustomerAsync(string email, string businessName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewayResult> AttachPaymentMethodAsync(string customerId, string paymentMethodId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewaySubscriptionResult> CreateSubscriptionAsync(string customerId, string priceId, BillingInterval interval, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewayResult> CancelSubscriptionAsync(string subscriptionId, bool atPeriodEnd, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewayResult> ChangeSubscriptionPriceAsync(string subscriptionId, string priceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewayPortalResult> CreateBillingPortalSessionAsync(string customerId, string returnUrl, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<byte[]?> DownloadInvoicePdfAsync(string invoiceId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<PaymentGatewaySubscriptionResult> RenewSubscriptionAsync(string subscriptionId, BillingInterval interval, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
