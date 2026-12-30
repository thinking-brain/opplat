using Finbuckle.MultiTenant;
using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Features.Admin.Commands;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Persistance.Data.Administration;
using Opplat.Infrastructure.Services.Billing;

namespace Opplat.UnitTest.Billing;

public sealed class SubscriptionInvoiceDocumentTests
{
    [Fact]
    public async Task Load_BillsTheBusinessProfile_AndSplitsVatOutOfTheAmountCharged()
    {
        await using var catalog = await CreateCatalogAsync();
        await using var tenantDb = await CreateTenantDbAsync("acme", "ES");

        var document = await LoadAsync(catalog, tenantDb);

        Assert.Equal(new SubscriptionInvoiceRecipient("Acme Servicios SL", "B12345678", "Calle Mayor 1", "ES", "facturas@acme.example"), document.Recipient);
        Assert.Equal([new SubscriptionInvoiceLine("Opplat Starter plan subscription", 9.99m)], document.Lines);
        Assert.Equal((9.99m, 8.26m, 1.73m), (document.Total, document.TaxableBase, document.VatAmount));
    }

    [Fact]
    public async Task Load_NeverReadsAnotherTenantsProfile()
    {
        await using var catalog = await CreateCatalogAsync();
        await using var tenantDb = await CreateTenantDbAsync("someone-else", "ES");

        var document = await LoadAsync(catalog, tenantDb);

        Assert.Equal("Acme", document.Recipient.Name);
        Assert.Null(document.Recipient.TaxId);
    }

    [Fact]
    public async Task Load_ListsAddOnCharges_AndAddsNoSpanishVatAbroad()
    {
        await using var catalog = await CreateCatalogAsync();
        var invoice = await catalog.SubscriptionInvoices.SingleAsync();
        catalog.TenantAddOnCharges.Add(new TenantAddOnCharge
        {
            Id = Guid.NewGuid(),
            TenantId = invoice.TenantId,
            SubscriptionInvoiceId = invoice.Id,
            Description = "Online store",
            Amount = 9.99m,
            ReferenceKey = "store-1"
        });
        await catalog.SaveChangesAsync();
        await using var tenantDb = await CreateTenantDbAsync("acme", "PT");

        var document = await LoadAsync(catalog, tenantDb);

        Assert.Equal([new SubscriptionInvoiceLine("Online store", 9.99m)], document.Lines);
        Assert.Equal((0m, 9.99m, 0m), (document.VatRate, document.TaxableBase, document.VatAmount));
    }

    [Fact]
    public async Task Load_PrintsTheFiscalDataSavedByTheOperator_InsteadOfTheConfiguredOne()
    {
        await using var catalog = await CreateCatalogAsync();
        await using var tenantDb = await CreateTenantDbAsync("acme", "ES");
        var save = new SavePlatformFiscalSettingsCommandHandler(catalog);
        var input = new PlatformFiscalSettingsDto(
            " Opplat Software SL ", "b87654321", "Gran Via 1, 28013 Madrid", null,
            "billing@opplat.example", "+34 910 000 000", "https://opplat.example", 10m);

        await save.Handle(new SavePlatformFiscalSettingsCommand(input with { CompanyName = "Old name" }), default);
        await save.Handle(new SavePlatformFiscalSettingsCommand(input), default);
        var document = await LoadAsync(catalog, tenantDb);

        Assert.Single(catalog.PlatformFiscalSettings);
        Assert.Equal(
            ("Opplat Software SL", "B87654321", "Gran Via 1, 28013 Madrid", "ES"),
            (document.Issuer.CompanyName, document.Issuer.TaxId, document.Issuer.Address, document.Issuer.Country));
        Assert.Equal(
            ("billing@opplat.example", "+34 910 000 000", "https://opplat.example"),
            (document.Issuer.Email, document.Issuer.Phone, document.Issuer.Website));
        Assert.Equal((10m, 9.08m, 0.91m), (document.VatRate, document.TaxableBase, document.VatAmount));
    }

    [Theory]
    [InlineData("", "B87654321", "billing@opplat.example", 21)]
    [InlineData("Opplat", "", "billing@opplat.example", 21)]
    [InlineData("Opplat", "B87654321", "not-an-email", 21)]
    [InlineData("Opplat", "B87654321", "billing@opplat.example", 100)]
    public async Task Save_RejectsIncompleteOrInvalidFiscalData(string name, string taxId, string email, int vatRate)
    {
        await using var catalog = await CreateCatalogAsync();
        var input = new PlatformFiscalSettingsDto(name, taxId, "Gran Via 1", "ES", email, null, null, vatRate);

        await Assert.ThrowsAsync<ArgumentException>(
            () => new SavePlatformFiscalSettingsCommandHandler(catalog).Handle(new SavePlatformFiscalSettingsCommand(input), default));
        Assert.Empty(catalog.PlatformFiscalSettings);
    }

    private static async Task<SubscriptionInvoiceDocument> LoadAsync(AdminTenantCatalogDbContext catalog, OpplatDbContext tenantDb)
        => (await SubscriptionInvoiceDocument.LoadAsync(catalog, tenantDb, "inv_1", new OpplatLegalDataOptions()))!;

    private static async Task<AdminTenantCatalogDbContext> CreateCatalogAsync()
    {
        var catalog = new AdminTenantCatalogDbContext(
            new DbContextOptionsBuilder<AdminTenantCatalogDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var plan = new SubscriptionPlan { Id = Guid.NewGuid(), Name = "Starter", PricingMonthly = 9.99m, Currency = "EUR" };
        var tenant = new Tenant
        {
            Id = Guid.NewGuid(),
            Identifier = "acme",
            Name = "Acme",
            DatabaseSchema = "acme",
            DatabaseInstanceId = Guid.NewGuid(),
            SubscriptionPlanId = plan.Id
        };
        catalog.AddRange(plan, tenant, new SubscriptionInvoice
        {
            Id = Guid.NewGuid(),
            TenantId = tenant.Id,
            StripeInvoiceId = "inv_1",
            AmountDue = 9.99m,
            Currency = "EUR",
            PeriodStart = DateTime.UtcNow.AddDays(-30),
            PeriodEnd = DateTime.UtcNow
        });
        await catalog.SaveChangesAsync();
        return catalog;
    }

    private static async Task<OpplatDbContext> CreateTenantDbAsync(string tenantIdentifier, string country)
    {
        var info = new AppTenantInfo { Id = Guid.NewGuid().ToString(), Identifier = tenantIdentifier };
        var accessor = Mock.Of<IMultiTenantContextAccessor<AppTenantInfo>>(
            a => a.MultiTenantContext == new MultiTenantContext<AppTenantInfo>(info));
        var db = new OpplatDbContext(
            new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, accessor);
        db.TenantFiscalSettings.Add(new TenantFiscalSettings
        {
            LegalName = "Acme Servicios SL",
            TaxId = "B12345678",
            FiscalAddress = "Calle Mayor 1",
            Country = country,
            Email = "facturas@acme.example",
            DefaultSeries = "A"
        });
        await db.SaveChangesAsync();
        return db;
    }
}
