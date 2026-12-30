using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Moq;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Store;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Entities.Inventory;
using Opplat.Domain.Entities.Sales;
using Opplat.Domain.Entities.Store;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.UnitTest.Store;

public sealed class ShopCustomerTests
{
    private readonly Guid _storeProductId = Guid.NewGuid();

    private static OpplatDbContext NewDb() =>
        new(new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, tenantAccessor: null);

    private static StoreAccess NewAccess(bool entitled = true)
    {
        var tenantAccessor = new Mock<IMultiTenantContextAccessor<AppTenantInfo>>();
        tenantAccessor.SetupGet(a => a.MultiTenantContext).Returns(
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo { Id = Guid.NewGuid().ToString(), Identifier = "tenant-1" }));
        var entitlements = new Mock<IAddOnEntitlementService>();
        entitlements.Setup(e => e.GetStoreEntitlementAsync("tenant-1", It.IsAny<CancellationToken>())).ReturnsAsync(
            entitled
                ? new StoreEntitlement(Guid.NewGuid(), AddOnStatus.Active, new StoreLimits("starter", 20_000, 300, 5m, false, false))
                : StoreEntitlement.None(Guid.NewGuid()));
        return new StoreAccess(tenantAccessor.Object, entitlements.Object);
    }

    private static IStoreTrafficMeter Meter()
    {
        var meter = new Mock<IStoreTrafficMeter>();
        meter.Setup(m => m.CheckAccessAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StoreAccessDecision(true));
        meter.Setup(m => m.RecordOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StoreAccessDecision(true));
        return meter.Object;
    }

    private static Mock<IShopSocialIdentityValidator> Validator(ShopSocialIdentity identity)
    {
        var validator = new Mock<IShopSocialIdentityValidator>();
        validator.Setup(v => v.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ShopSocialValidation.Success(identity));
        return validator;
    }

    private static IShopCustomerTokenService Tokens()
    {
        var tokens = new Mock<IShopCustomerTokenService>();
        tokens.Setup(t => t.Issue(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>()))
            .Returns(new ShopAccessToken("token", DateTime.UtcNow.AddHours(1)));
        return tokens.Object;
    }

    private static async Task<StoreResult<ShopSessionDto>> SignInAsync(
        OpplatDbContext db, ShopSocialIdentity identity, bool seedStore = true)
    {
        if (seedStore && !db.StoreSettings.Any())
        {
            db.StoreSettings.Add(new StoreSettings { Id = Guid.NewGuid(), StoreName = "Shop", IsOpen = true });
            await db.SaveChangesAsync();
        }

        var handler = new ShopSocialSignInCommandHandler(db, NewAccess(), Meter(), Validator(identity).Object, Tokens());
        return await handler.Handle(new ShopSocialSignInCommand(identity.Provider, "id-token", null), CancellationToken.None);
    }

    private static ShopSocialIdentity Google(string subject = "g-1", string email = "ana@example.com", bool verified = true) =>
        new("google", subject, email, verified, "Ana", null);

    private static ShopAddressInput Address(string kind = "Shipping", bool isDefault = false, string city = "Madrid") =>
        new(kind, null, "Ana Perez", null, "Calle Mayor 1", null, "28001", city, null, "es", null, isDefault);

    // ---------------------------------------------------------------- sign in

    [Fact]
    public async Task FirstSignIn_CreatesTheCustomerAndIssuesAToken()
    {
        using var db = NewDb();

        var result = await SignInAsync(db, Google());

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("token", result.Data!.AccessToken);
        Assert.Equal("ana@example.com", result.Data.Customer.Email);
        Assert.Single(db.ShopCustomers);
        Assert.Single(db.ShopCustomerIdentities);
    }

    [Fact]
    public async Task SecondSignIn_ReusesTheSameCustomer()
    {
        using var db = NewDb();
        var first = await SignInAsync(db, Google());

        var second = await SignInAsync(db, Google());

        Assert.Equal(first.Data!.Customer.Id, second.Data!.Customer.Id);
        Assert.Single(db.ShopCustomers);
    }

    [Fact]
    public async Task AnotherProviderWithTheSameVerifiedEmail_LinksToTheExistingCustomer()
    {
        using var db = NewDb();
        var first = await SignInAsync(db, Google());

        var second = await SignInAsync(db, new ShopSocialIdentity("apple", "a-1", "Ana@Example.com", true, null, null));

        Assert.Equal(first.Data!.Customer.Id, second.Data!.Customer.Id);
        Assert.Equal(2, db.ShopCustomerIdentities.Count());
    }

    [Fact]
    public async Task UnverifiedEmail_NeverLinksToAnExistingCustomer()
    {
        using var db = NewDb();
        await SignInAsync(db, Google());

        var attacker = await SignInAsync(db, new ShopSocialIdentity("microsoft", "m-1", "ana@example.com", false, null, null));

        Assert.Equal(StoreErrorKind.Conflict, attacker.Error);
        Assert.Single(db.ShopCustomerIdentities);
    }

    [Fact]
    public async Task InvalidIdToken_IsUnauthorized()
    {
        using var db = NewDb();
        db.StoreSettings.Add(new StoreSettings { Id = Guid.NewGuid(), StoreName = "Shop", IsOpen = true });
        await db.SaveChangesAsync();
        var validator = new Mock<IShopSocialIdentityValidator>();
        validator.Setup(v => v.ValidateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ShopSocialValidation.Failure("bad token"));

        var result = await new ShopSocialSignInCommandHandler(db, NewAccess(), Meter(), validator.Object, Tokens())
            .Handle(new ShopSocialSignInCommand("google", "x", null), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Unauthorized, result.Error);
        Assert.Empty(db.ShopCustomers);
    }

    [Fact]
    public async Task DisabledCustomer_CannotSignIn()
    {
        using var db = NewDb();
        var created = await SignInAsync(db, Google());
        db.ShopCustomers.Single(c => c.Id == created.Data!.Customer.Id).IsActive = false;
        await db.SaveChangesAsync();

        var result = await SignInAsync(db, Google());

        Assert.Equal(StoreErrorKind.Unauthorized, result.Error);
    }

    // ---------------------------------------------------------------- saved data

    [Fact]
    public async Task Addresses_KeepASingleDefaultPerKind()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var save = new SaveMyAddressCommandHandler(db);

        var first = await save.Handle(new SaveMyAddressCommand(customerId, null, Address()), CancellationToken.None);
        var second = await save.Handle(new SaveMyAddressCommand(customerId, null, Address(isDefault: true, city: "Valencia")), CancellationToken.None);
        var billing = await save.Handle(new SaveMyAddressCommand(customerId, null, Address("Billing")), CancellationToken.None);

        Assert.True(first.Data!.IsDefault); // the first of a kind is the default
        Assert.True(second.Data!.IsDefault);
        Assert.True(billing.Data!.IsDefault); // defaults are per kind
        Assert.Equal(second.Data.Id, db.ShopCustomerAddresses.Single(a => a.Kind == ShopAddressKind.Shipping && a.IsDefault).Id);
        Assert.Equal("ES", second.Data.CountryCode);
    }

    [Fact]
    public async Task DeletingTheDefaultAddress_PromotesAnother()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var save = new SaveMyAddressCommandHandler(db);
        var first = await save.Handle(new SaveMyAddressCommand(customerId, null, Address()), CancellationToken.None);
        await save.Handle(new SaveMyAddressCommand(customerId, null, Address(city: "Valencia")), CancellationToken.None);

        var deleted = await new DeleteMyAddressCommandHandler(db)
            .Handle(new DeleteMyAddressCommand(customerId, first.Data!.Id), CancellationToken.None);

        Assert.True(deleted.Succeeded);
        Assert.True(db.ShopCustomerAddresses.Single().IsDefault);
    }

    [Fact]
    public async Task Customers_CannotTouchEachOthersAddresses()
    {
        using var db = NewDb();
        var ana = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var bob = (await SignInAsync(db, Google("g-2", "bob@example.com"))).Data!.Customer.Id;
        var address = await new SaveMyAddressCommandHandler(db).Handle(new SaveMyAddressCommand(ana, null, Address()), CancellationToken.None);

        var edit = await new SaveMyAddressCommandHandler(db).Handle(new SaveMyAddressCommand(bob, address.Data!.Id, Address()), CancellationToken.None);
        var delete = await new DeleteMyAddressCommandHandler(db).Handle(new DeleteMyAddressCommand(bob, address.Data.Id), CancellationToken.None);

        Assert.Equal(StoreErrorKind.NotFound, edit.Error);
        Assert.Equal(StoreErrorKind.NotFound, delete.Error);
        Assert.Single(db.ShopCustomerAddresses);
    }

    [Fact]
    public async Task TaxProfile_IsNormalisedAndReplaced()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var save = new SaveMyTaxProfileCommandHandler(db);

        await save.Handle(new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme SL", "b-12.345.678", "es", true)), CancellationToken.None);
        var result = await save.Handle(new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme SL", "B 87654321", "ES", true)), CancellationToken.None);

        Assert.Equal("B87654321", result.Data!.TaxProfile!.TaxId);
        Assert.Single(db.ShopCustomerTaxProfiles);
    }

    [Fact]
    public async Task TaxProfile_RejectsAnInvalidCountryOrTaxId()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var save = new SaveMyTaxProfileCommandHandler(db);

        var country = await save.Handle(new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme", "B12345678", "ESP", true)), CancellationToken.None);
        var taxId = await save.Handle(new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme", "123", "ES", true)), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, country.Error);
        Assert.Equal(StoreErrorKind.Validation, taxId.Error);
    }

    [Fact]
    public async Task PaymentMethod_StoresOnlyTheGatewayReference()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var year = DateTime.UtcNow.Year + 2;

        var result = await new AddMyPaymentMethodCommandHandler(db).Handle(
            new AddMyPaymentMethodCommand(customerId, new ShopPaymentMethodInput("redsys", "tok_abc123", "visa", "4242", 12, year, "Ana Perez", false)),
            CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.True(result.Data!.IsDefault);
        Assert.Equal("4242", result.Data.Last4);
        Assert.False(result.Data.Expired);
        Assert.Equal("tok_abc123", db.ShopCustomerPaymentMethods.Single().ProviderToken);
    }

    [Theory]
    [InlineData("4242424242424242")]
    [InlineData("4242 4242 4242 4242")]
    public async Task PaymentMethod_RefusesRawCardNumbers(string token)
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;

        var result = await new AddMyPaymentMethodCommandHandler(db).Handle(
            new AddMyPaymentMethodCommand(customerId, new ShopPaymentMethodInput("redsys", token, "visa", "4242", 12, DateTime.UtcNow.Year + 2, null, false)),
            CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
        Assert.Empty(db.ShopCustomerPaymentMethods);
    }

    [Fact]
    public async Task PaymentMethod_RefusesExpiredCardsAndDuplicates()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var handler = new AddMyPaymentMethodCommandHandler(db);
        var year = DateTime.UtcNow.Year + 1;

        var expired = await handler.Handle(
            new AddMyPaymentMethodCommand(customerId, new ShopPaymentMethodInput("redsys", "tok_1", null, "1111", 1, DateTime.UtcNow.Year - 1, null, false)),
            CancellationToken.None);
        await handler.Handle(new AddMyPaymentMethodCommand(customerId, new ShopPaymentMethodInput("redsys", "tok_2", null, "1111", 1, year, null, false)), CancellationToken.None);
        var duplicate = await handler.Handle(
            new AddMyPaymentMethodCommand(customerId, new ShopPaymentMethodInput("redsys", "tok_2", null, "1111", 1, year, null, false)),
            CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, expired.Error);
        Assert.Equal(StoreErrorKind.Conflict, duplicate.Error);
    }

    [Fact]
    public async Task DeletingTheAccount_RemovesSavedDataButKeepsOrders()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        await new SaveMyAddressCommandHandler(db).Handle(new SaveMyAddressCommand(customerId, null, Address()), CancellationToken.None);
        await new SaveMyTaxProfileCommandHandler(db).Handle(
            new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme SL", "B12345678", "ES", true)), CancellationToken.None);
        db.OnlineOrders.Add(new OnlineOrder
        {
            Id = Guid.NewGuid(), PublicToken = "t", CustomerName = "Ana", CustomerEmail = "ana@example.com", ShopCustomerId = customerId,
            CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();

        var result = await new DeleteMyShopAccountCommandHandler(db).Handle(new DeleteMyShopAccountCommand(customerId), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Empty(db.ShopCustomers);
        Assert.Empty(db.ShopCustomerIdentities);
        Assert.Empty(db.ShopCustomerAddresses);
        Assert.Empty(db.ShopCustomerTaxProfiles);
        Assert.Null(db.OnlineOrders.Single().ShopCustomerId);
    }

    // ---------------------------------------------------------------- checkout

    private async Task SeedCatalogAsync(OpplatDbContext db)
    {
        var storageId = Guid.NewGuid();
        var inventoryId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        db.Storages.Add(new Storage { Id = storageId, Code = "W1", Description = "Main" });
        db.Products.Add(new Product { Id = inventoryId, Name = "Mug", Description = "Mug", Unit = "u", Active = true, ItsInventoriable = true });
        db.Inventories.Add(new ProductInventory { ProductId = inventoryId, StorageId = storageId, Quantity = 10, User = "seed", UpdatedOn = DateTime.UtcNow });
        db.ProductsForSale.Add(new ProductForSale
        {
            Id = productId, Name = "Mug", Code = "MUG", Description = "A mug", Price = 10m, Active = true, InventoryProductId = inventoryId
        });
        db.StoreSettings.RemoveRange(db.StoreSettings);
        db.StoreSettings.Add(new StoreSettings { Id = Guid.NewGuid(), StoreName = "Shop", IsOpen = true, StorageId = storageId, ReservationHours = 48 });
        db.StoreProducts.Add(new StoreProduct { Id = _storeProductId, ProductForSaleId = productId, IsPublished = true });
        await db.SaveChangesAsync();
    }

    private CheckoutRequest Checkout(Guid? shipping = null, Guid? billing = null, bool invoice = false) =>
        new("Ana", "ana@example.com", null, null, OnlinePaymentMethod.PayOnPickup, [new CheckoutLineRequest(_storeProductId, 1)], shipping, billing, invoice);

    [Fact]
    public async Task Checkout_SnapshotsTheSavedAddressesAndInvoiceData()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        await SeedCatalogAsync(db);
        var save = new SaveMyAddressCommandHandler(db);
        var shipping = (await save.Handle(new SaveMyAddressCommand(customerId, null, Address()), CancellationToken.None)).Data!;
        var billing = (await save.Handle(new SaveMyAddressCommand(customerId, null, Address("Billing", city: "Bilbao")), CancellationToken.None)).Data!;
        await new SaveMyTaxProfileCommandHandler(db).Handle(
            new SaveMyTaxProfileCommand(customerId, new ShopTaxProfileDto("Acme SL", "B12345678", "ES", true)), CancellationToken.None);

        var result = await new PlaceOnlineOrderCommandHandler(db, NewAccess(), Meter()).Handle(
            new PlaceOnlineOrderCommand(Checkout(shipping.Id, billing.Id, invoice: true), customerId), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        var order = db.OnlineOrders.Single();
        Assert.Equal(customerId, order.ShopCustomerId);
        Assert.Contains("Madrid", order.ShippingAddress);
        Assert.Contains("Bilbao", order.BillingAddress);
        Assert.Equal("Acme SL", order.BillingName);
        Assert.Equal("B12345678", order.BillingTaxId);

        var mine = await new ListMyShopOrdersQueryHandler(db).Handle(new ListMyShopOrdersQuery(customerId), CancellationToken.None);
        Assert.Single(mine.Data!);
    }

    [Fact]
    public async Task Checkout_RejectsAddressesOfAnotherCustomer()
    {
        using var db = NewDb();
        var ana = (await SignInAsync(db, Google())).Data!.Customer.Id;
        var bob = (await SignInAsync(db, Google("g-2", "bob@example.com"))).Data!.Customer.Id;
        await SeedCatalogAsync(db);
        var bobsAddress = (await new SaveMyAddressCommandHandler(db)
            .Handle(new SaveMyAddressCommand(bob, null, Address()), CancellationToken.None)).Data!;

        var result = await new PlaceOnlineOrderCommandHandler(db, NewAccess(), Meter())
            .Handle(new PlaceOnlineOrderCommand(Checkout(shipping: bobsAddress.Id), ana), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
        Assert.Empty(db.OnlineOrders);
    }

    [Fact]
    public async Task Checkout_AsGuest_CannotUseSavedData()
    {
        using var db = NewDb();
        await SeedCatalogAsync(db);

        var result = await new PlaceOnlineOrderCommandHandler(db, NewAccess(), Meter())
            .Handle(new PlaceOnlineOrderCommand(Checkout(shipping: Guid.NewGuid())), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
    }

    [Fact]
    public async Task Checkout_InvoiceNeedsTaxDataAndAnInvoiceAddress()
    {
        using var db = NewDb();
        var customerId = (await SignInAsync(db, Google())).Data!.Customer.Id;
        await SeedCatalogAsync(db);

        var result = await new PlaceOnlineOrderCommandHandler(db, NewAccess(), Meter())
            .Handle(new PlaceOnlineOrderCommand(Checkout(invoice: true), customerId), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
    }
}
