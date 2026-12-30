using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Store;
using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Entities.Inventory;
using Opplat.Domain.Entities.Sales;
using Opplat.Domain.Entities.Store;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Services.Billing.Redsys;

namespace Opplat.UnitTest.Store;

public sealed class StoreCardPaymentTests
{
    private static readonly string Secret = Convert.ToBase64String(Enumerable.Range(1, 24).Select(i => (byte)i).ToArray());
    private static readonly Uri ReturnBase = new("https://company1.shop.opplat.local");
    private readonly Guid _storeProductId = Guid.NewGuid();
    private Guid _inventoryProductId;

    private sealed class FakeProtector : IStoreSecretProtector
    {
        public string Protect(string plainText) => "p:" + plainText;

        public string? Unprotect(string protectedText) => protectedText.StartsWith("p:") ? protectedText[2..] : null;
    }

    private async Task<OpplatDbContext> CreateAsync(StoreCardProvider provider, decimal stock = 5)
    {
        var db = new OpplatDbContext(
            new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, tenantAccessor: null);
        var storageId = Guid.NewGuid();
        _inventoryProductId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        db.Storages.Add(new Storage { Id = storageId, Code = "W1", Description = "Main" });
        db.Products.Add(new Product { Id = _inventoryProductId, Name = "Mug", Description = "Mug", Unit = "u", Active = true, ItsInventoriable = true });
        db.Inventories.Add(new ProductInventory { ProductId = _inventoryProductId, StorageId = storageId, Quantity = stock, User = "seed", UpdatedOn = DateTime.UtcNow });
        db.ProductsForSale.Add(new ProductForSale
        {
            Id = productId, Name = "Mug", Code = "MUG", Description = "A mug", Price = 12.5m, Active = true, InventoryProductId = _inventoryProductId
        });
        db.StoreSettings.Add(new StoreSettings
        {
            Id = Guid.NewGuid(), StoreName = "Shop", IsOpen = true, StorageId = storageId, ReservationHours = 48,
            CardProvider = provider,
            RedsysMerchantCode = "999008881",
            RedsysTerminal = "001",
            RedsysSecretProtected = new FakeProtector().Protect(Secret)
        });
        db.StoreProducts.Add(new StoreProduct { Id = _storeProductId, ProductForSaleId = productId, IsPublished = true });
        await db.SaveChangesAsync();
        return db;
    }

    private static StoreAccess Access()
    {
        var tenantAccessor = new Mock<IMultiTenantContextAccessor<AppTenantInfo>>();
        tenantAccessor.SetupGet(a => a.MultiTenantContext).Returns(
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo { Id = Guid.NewGuid().ToString(), Identifier = "tenant-1" }));
        var entitlements = new Mock<IAddOnEntitlementService>();
        entitlements.Setup(e => e.GetStoreEntitlementAsync("tenant-1", It.IsAny<CancellationToken>())).ReturnsAsync(
            new StoreEntitlement(Guid.NewGuid(), AddOnStatus.Active, new StoreLimits("starter", 20_000, 300, 5m, false, false)));
        return new StoreAccess(tenantAccessor.Object, entitlements.Object);
    }

    private static IStoreTrafficMeter Meter()
    {
        var meter = new Mock<IStoreTrafficMeter>();
        meter.Setup(m => m.CheckAccessAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StoreAccessDecision(true));
        meter.Setup(m => m.RecordOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StoreAccessDecision(true));
        return meter.Object;
    }

    private static IOptions<StorePaymentOptions> Options(bool allowTest = true) =>
        Microsoft.Extensions.Options.Options.Create(new StorePaymentOptions { NotificationBaseUrl = "https://api.example.com", AllowTestProvider = allowTest });

    private static IStoreReturnUrlValidator Urls(bool allowed = true)
    {
        var validator = new Mock<IStoreReturnUrlValidator>();
        validator.Setup(v => v.IsAllowedAsync(It.IsAny<Uri>(), "tenant-1", It.IsAny<CancellationToken>())).ReturnsAsync(allowed);
        return validator.Object;
    }

    private PayOnlineOrderCommandHandler PayHandler(OpplatDbContext db, bool urlsAllowed = true) =>
        new(db, Access(), Meter(), new FakeProtector(), Urls(urlsAllowed), Options());

    private async Task<string> PlaceCardOrderAsync(OpplatDbContext db, int quantity = 2, Guid? customerId = null)
    {
        var request = new CheckoutRequest(
            "Ana", "ana@example.com", null, null, OnlinePaymentMethod.Card, [new CheckoutLineRequest(_storeProductId, quantity)]);
        var result = await new PlaceOnlineOrderCommandHandler(db, Access(), Meter()).Handle(new PlaceOnlineOrderCommand(request, customerId), CancellationToken.None);
        Assert.True(result.Succeeded, result.Message);
        return result.Data!.Token;
    }

    private static Dictionary<string, string> Notification(string order, string amount, string response, IDictionary<string, string>? extra = null, string? secret = null)
    {
        var fields = new Dictionary<string, string> { ["Ds_Order"] = order, ["Ds_Amount"] = amount, ["Ds_Response"] = response };
        foreach (var (key, value) in extra ?? new Dictionary<string, string>())
        {
            fields[key] = value;
        }

        var parameters = new RedsysMerchantParametersBuilder().Build(fields);
        return new Dictionary<string, string>
        {
            ["Ds_SignatureVersion"] = "HMAC_SHA256_V1",
            ["Ds_MerchantParameters"] = parameters,
            ["Ds_Signature"] = new RedsysSignatureService().ComputeSignature(secret ?? Secret, order, parameters)
        };
    }

    private static decimal OnHand(OpplatDbContext db) => db.Inventories.Sum(i => i.Quantity);

    [Fact]
    public async Task CardOrder_ReservesStockForTheShortPaymentWindow()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);

        await PlaceCardOrderAsync(db);

        var order = db.OnlineOrders.Single();
        Assert.Equal(OnlineOrderStatus.PendingPayment, order.Status);
        Assert.True(order.ReservedUntil < DateTime.UtcNow.AddMinutes(31));
        Assert.Equal(5m, OnHand(db)); // reserved, not taken until the payment is confirmed
        Assert.Single(db.StockReservations);
    }

    [Fact]
    public async Task CardOrder_IsRefusedWhenTheStoreHasNoCardProvider()
    {
        using var db = await CreateAsync(StoreCardProvider.None);
        var request = new CheckoutRequest("Ana", "ana@example.com", null, null, OnlinePaymentMethod.Card, [new CheckoutLineRequest(_storeProductId, 1)]);

        var result = await new PlaceOnlineOrderCommandHandler(db, Access(), Meter()).Handle(new PlaceOnlineOrderCommand(request), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Conflict, result.Error);
    }

    [Fact]
    public async Task Pay_BuildsASignedRedsysFormForTheMerchantAndTheOrderTotal()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db);

        var result = await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("redirect", result.Data!.Kind);
        Assert.StartsWith("https://sis-t.redsys.es", result.Data.ActionUrl);
        var fields = result.Data.Fields;
        var parameters = new RedsysMerchantParametersBuilder().Decode(fields["Ds_MerchantParameters"]);
        var order = db.OnlineOrders.Single();
        Assert.Equal("999008881", parameters["Ds_Merchant_MerchantCode"]);
        Assert.Equal("2500", parameters["Ds_Merchant_Amount"]);
        Assert.Equal(order.PaymentReference, parameters["Ds_Merchant_Order"]);
        Assert.Equal("https://api.example.com/public/store/webhooks/redsys/tenant-1", parameters["Ds_Merchant_MerchantURL"]);
        Assert.Equal($"https://company1.shop.opplat.local/order/{token}", parameters["Ds_Merchant_UrlOK"]);
        Assert.False(parameters.ContainsKey("Ds_Merchant_Identifier"));
        Assert.True(new RedsysSignatureService().VerifySignature(Secret, order.PaymentReference!, fields["Ds_MerchantParameters"], fields["Ds_Signature"]));
        Assert.Matches("^[0-9]{4}[0-9A-Za-z]{0,8}$", order.PaymentReference!);
    }

    [Fact]
    public async Task SavedCard_IsRequestedFromRedsysAndKeptOnlyWhenTheShopperOptsIn()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var customerId = Guid.NewGuid();
        db.ShopCustomers.Add(new ShopCustomer { Id = customerId, Email = "ana@example.com", DisplayName = "Ana", CreatedAt = DateTime.UtcNow, ModifiedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var token = await PlaceCardOrderAsync(db, quantity: 1, customerId);

        var start = await PayHandler(db).Handle(
            new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString(), SaveCard: true), customerId), CancellationToken.None);

        var parameters = new RedsysMerchantParametersBuilder().Decode(start.Data!.Fields["Ds_MerchantParameters"]);
        Assert.Equal("REQUIRED", parameters["Ds_Merchant_Identifier"]);
        Assert.Equal("S", parameters["Ds_Merchant_Cof_Ini"]);

        var year = (DateTime.UtcNow.Year + 2) % 100;
        await new RedsysNotificationCommandHandler(db, Access(), new FakeProtector()).Handle(
            new RedsysNotificationCommand(Notification(db.OnlineOrders.Single().PaymentReference!, "1250", "0000", new Dictionary<string, string>
            {
                ["Ds_Merchant_Identifier"] = "tok-123", ["Ds_Card_Brand"] = "1", ["Ds_Card_Number"] = "454881******0004", ["Ds_ExpiryDate"] = $"{year:D2}12"
            })), CancellationToken.None);

        var saved = Assert.Single(db.ShopCustomerPaymentMethods);
        Assert.Equal("tok-123", saved.ProviderToken);
        Assert.Equal("visa", saved.Brand);
        Assert.Equal("0004", saved.Last4);
        Assert.Equal(12, saved.ExpMonth);
        Assert.True(saved.IsDefault);
    }

    [Fact]
    public async Task GuestsCannotSaveCardsOrUseSavedOnes()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db, quantity: 1);

        var save = await PayHandler(db).Handle(
            new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString(), SaveCard: true), null), CancellationToken.None);
        var saved = await PayHandler(db).Handle(
            new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString(), SavedPaymentMethodId: Guid.NewGuid()), null), CancellationToken.None);

        Assert.False(new RedsysMerchantParametersBuilder().Decode(save.Data!.Fields["Ds_MerchantParameters"]).ContainsKey("Ds_Merchant_Identifier"));
        Assert.False(db.OnlineOrders.Single().SaveCardOnPayment);
        Assert.Equal(StoreErrorKind.Unauthorized, saved.Error);
    }

    [Fact]
    public async Task Pay_RefusesReturnAddressesThatDoNotBelongToTheStore()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db);

        var elsewhere = await PayHandler(db, urlsAllowed: false).Handle(
            new PayOnlineOrderCommand(token, new PayOrderRequest("https://evil.example.com"), null), CancellationToken.None);
        var malformed = await PayHandler(db).Handle(
            new PayOnlineOrderCommand(token, new PayOrderRequest("javascript:alert(1)"), null), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, elsewhere.Error);
        Assert.Equal(StoreErrorKind.Validation, malformed.Error);
    }

    [Fact]
    public async Task Pay_AcceptsOnlyPendingCardOrders()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var request = new CheckoutRequest("Ana", "ana@example.com", null, null, OnlinePaymentMethod.PayOnPickup, [new CheckoutLineRequest(_storeProductId, 1)]);
        var pickup = (await new PlaceOnlineOrderCommandHandler(db, Access(), Meter()).Handle(new PlaceOnlineOrderCommand(request), CancellationToken.None)).Data!;

        var result = await PayHandler(db).Handle(new PayOnlineOrderCommand(pickup.Token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
    }

    [Fact]
    public async Task ApprovedNotification_ConfirmsTheOrderAndTakesTheStock()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db, quantity: 2);
        await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);
        var reference = db.OnlineOrders.Single().PaymentReference!;

        var result = await new RedsysNotificationCommandHandler(db, Access(), new FakeProtector())
            .Handle(new RedsysNotificationCommand(Notification(reference, "2500", "0000")), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        var order = db.OnlineOrders.Single();
        Assert.Equal(OnlineOrderStatus.Confirmed, order.Status);
        Assert.NotNull(order.PaidAt);
        Assert.Equal(3m, OnHand(db));
        Assert.All(db.StockReservations, r => Assert.Equal(StockReservationStatus.Consumed, r.Status));
    }

    [Fact]
    public async Task Notification_IsIdempotent()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db, quantity: 2);
        await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);
        var reference = db.OnlineOrders.Single().PaymentReference!;
        var handler = new RedsysNotificationCommandHandler(db, Access(), new FakeProtector());

        await handler.Handle(new RedsysNotificationCommand(Notification(reference, "2500", "0000")), CancellationToken.None);
        var again = await handler.Handle(new RedsysNotificationCommand(Notification(reference, "2500", "0000")), CancellationToken.None);

        Assert.True(again.Succeeded);
        Assert.Equal(3m, OnHand(db)); // stock taken once
    }

    [Fact]
    public async Task Notification_WithAWrongSignatureOrAmountIsRejected()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db);
        await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);
        var reference = db.OnlineOrders.Single().PaymentReference!;
        var handler = new RedsysNotificationCommandHandler(db, Access(), new FakeProtector());
        var otherKey = Convert.ToBase64String(Enumerable.Range(50, 24).Select(i => (byte)i).ToArray());

        var forged = await handler.Handle(new RedsysNotificationCommand(Notification(reference, "2500", "0000", secret: otherKey)), CancellationToken.None);
        var cheaper = await handler.Handle(new RedsysNotificationCommand(Notification(reference, "100", "0000")), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, forged.Error);
        Assert.Equal(StoreErrorKind.Validation, cheaper.Error);
        Assert.Equal(OnlineOrderStatus.PendingPayment, db.OnlineOrders.Single().Status);
        Assert.Equal(5m, OnHand(db));
    }

    [Fact]
    public async Task DeclinedNotification_KeepsTheOrderPayableAndFlagsTheDecline()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db);
        await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);
        var first = db.OnlineOrders.Single().PaymentReference!;

        await new RedsysNotificationCommandHandler(db, Access(), new FakeProtector())
            .Handle(new RedsysNotificationCommand(Notification(first, "2500", "0190")), CancellationToken.None);
        var view = await new GetPublicOrderQueryHandler(db, Access(), Meter()).Handle(new GetPublicOrderQuery(token), CancellationToken.None);
        var retry = await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);

        Assert.Equal("PendingPayment", view.Data!.Status);
        Assert.True(view.Data.PaymentDeclined);
        Assert.True(retry.Succeeded, retry.Message);
        Assert.NotEqual(first, db.OnlineOrders.Single().PaymentReference); // every attempt has its own Redsys order id
    }

    [Fact]
    public async Task PaymentForACancelledOrder_IsFlaggedForRefund()
    {
        using var db = await CreateAsync(StoreCardProvider.Redsys);
        var token = await PlaceCardOrderAsync(db);
        await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);
        var order = db.OnlineOrders.Single();
        order.Status = OnlineOrderStatus.Cancelled;
        await db.SaveChangesAsync();

        var result = await new RedsysNotificationCommandHandler(db, Access(), new FakeProtector())
            .Handle(new RedsysNotificationCommand(Notification(order.PaymentReference!, "2500", "0000")), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Conflict, result.Error);
        Assert.NotNull(db.OnlineOrders.Single().PaidAt);
        Assert.Equal(OnlineOrderStatus.Cancelled, db.OnlineOrders.Single().Status);
        Assert.Equal(5m, OnHand(db));
    }

    [Fact]
    public async Task TestProvider_ApprovesAndConfirms_OnlyWhenThePlatformAllowsIt()
    {
        using var db = await CreateAsync(StoreCardProvider.Test);
        var token = await PlaceCardOrderAsync(db, quantity: 1);
        var start = await PayHandler(db).Handle(new PayOnlineOrderCommand(token, new PayOrderRequest(ReturnBase.ToString()), null), CancellationToken.None);

        var blocked = await new SimulateCardPaymentCommandHandler(db, Access(), Options(allowTest: false))
            .Handle(new SimulateCardPaymentCommand(token, true), CancellationToken.None);
        var approved = await new SimulateCardPaymentCommandHandler(db, Access(), Options())
            .Handle(new SimulateCardPaymentCommand(token, true), CancellationToken.None);

        Assert.Equal("test", start.Data!.Kind);
        Assert.Equal($"https://company1.shop.opplat.local/pay/test/{token}", start.Data.ActionUrl);
        Assert.Equal(StoreErrorKind.Conflict, blocked.Error);
        Assert.Equal("Confirmed", approved.Data!.Status);
        Assert.Equal(4m, OnHand(db));
    }

    [Fact]
    public async Task Settings_RequireMerchantDataForRedsysAndHideTheSecret()
    {
        using var db = await CreateAsync(StoreCardProvider.None);
        var handler = new UpsertStoreSettingsCommandHandler(db, Access(), new FakeProtector(), Options(allowTest: false));
        StoreSettingsDto Dto(string provider, string? code, string? secret) => new(
            "Shop", null, null, null, null, null, "EUR", null, 48, true, provider, code, "001", false, false, secret);
        var user = "admin";
        db.StoreSettings.Single().RedsysSecretProtected = null;
        await db.SaveChangesAsync();

        var missingSecret = await handler.Handle(new UpsertStoreSettingsCommand(Dto("Redsys", "999008881", null), user), CancellationToken.None);
        var test = await handler.Handle(new UpsertStoreSettingsCommand(Dto("Test", null, null), user), CancellationToken.None);
        var ok = await handler.Handle(new UpsertStoreSettingsCommand(Dto("Redsys", "999008881", Secret), user), CancellationToken.None);
        var keepsSecret = await handler.Handle(new UpsertStoreSettingsCommand(Dto("Redsys", "999008881", null), user), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, missingSecret.Error);
        Assert.Equal(StoreErrorKind.Validation, test.Error);
        Assert.True(ok.Succeeded, ok.Message);
        Assert.True(ok.Data!.HasRedsysSecret);
        Assert.Null(ok.Data.RedsysSecret);
        Assert.True(keepsSecret.Succeeded, keepsSecret.Message);
        Assert.Equal(Secret, new FakeProtector().Unprotect(db.StoreSettings.Single().RedsysSecretProtected!));
    }
}
