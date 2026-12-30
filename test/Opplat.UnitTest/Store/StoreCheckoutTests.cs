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

public sealed class StoreCheckoutTests
{
    private readonly Guid _inventoryProductId = Guid.NewGuid();
    private readonly Guid _storageId = Guid.NewGuid();
    private readonly Guid _productForSaleId = Guid.NewGuid();
    private readonly Guid _storeProductId = Guid.NewGuid();

    private async Task<(OpplatDbContext Db, StoreAccess Access)> CreateAsync(decimal stock, bool entitled = true)
    {
        var options = new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new OpplatDbContext(options, tenantAccessor: null);

        db.Storages.Add(new Storage { Id = _storageId, Code = "W1", Description = "Main" });
        db.Products.Add(new Product { Id = _inventoryProductId, Name = "Mug", Description = "Mug", Unit = "u", Active = true, ItsInventoriable = true });
        db.Inventories.Add(new ProductInventory { ProductId = _inventoryProductId, StorageId = _storageId, Quantity = stock, User = "seed", UpdatedOn = DateTime.UtcNow });
        db.ProductsForSale.Add(new ProductForSale
        {
            Id = _productForSaleId, Name = "Mug", Code = "MUG", Description = "A mug", Price = 10m, Active = true,
            InventoryProductId = _inventoryProductId
        });
        db.StoreSettings.Add(new StoreSettings { Id = Guid.NewGuid(), StoreName = "Shop", IsOpen = true, StorageId = _storageId, ReservationHours = 48 });
        db.StoreProducts.Add(new StoreProduct { Id = _storeProductId, ProductForSaleId = _productForSaleId, IsPublished = true });
        await db.SaveChangesAsync();

        var tenantAccessor = new Mock<IMultiTenantContextAccessor<AppTenantInfo>>();
        tenantAccessor.SetupGet(a => a.MultiTenantContext).Returns(
            new MultiTenantContext<AppTenantInfo>(new AppTenantInfo { Id = Guid.NewGuid().ToString(), Identifier = "tenant-1" }));
        var entitlements = new Mock<IAddOnEntitlementService>();
        entitlements.Setup(e => e.GetStoreEntitlementAsync("tenant-1", It.IsAny<CancellationToken>())).ReturnsAsync(
            entitled
                ? new StoreEntitlement(Guid.NewGuid(), AddOnStatus.Active, new StoreLimits("starter", 20_000, 300, 5m, false, false))
                : StoreEntitlement.None(Guid.NewGuid()));
        return (db, new StoreAccess(tenantAccessor.Object, entitlements.Object));
    }

    private static IStoreTrafficMeter Meter(bool allow = true)
    {
        var meter = new Mock<IStoreTrafficMeter>();
        var decision = allow ? new StoreAccessDecision(true) : new StoreAccessDecision(false, StoreAccessDecision.OrderLimitReached);
        meter.Setup(m => m.CheckAccessAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StoreAccessDecision(true));
        meter.Setup(m => m.RecordOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(decision);
        return meter.Object;
    }

    private CheckoutRequest Request(int quantity, OnlinePaymentMethod method = OnlinePaymentMethod.PayOnPickup) =>
        new("Ana", "ana@example.com", null, null, method, [new CheckoutLineRequest(_storeProductId, quantity)]);

    private static decimal OnHand(OpplatDbContext db) => db.Inventories.Sum(i => i.Quantity);

    [Fact]
    public async Task PayOnPickup_ConfirmsOrderAndTakesStock()
    {
        var (db, access) = await CreateAsync(stock: 5);
        var handler = new PlaceOnlineOrderCommandHandler(db, access, Meter());

        var result = await handler.Handle(new PlaceOnlineOrderCommand(Request(2)), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal("Confirmed", result.Data!.Status);
        Assert.Equal(20m, result.Data.Total);
        Assert.Equal(3m, OnHand(db));
        Assert.Single(db.ProductMovements, m => m.Type == MovementType.IndependentSale);
    }

    [Fact]
    public async Task Checkout_RejectsMoreThanTheAvailableStock()
    {
        var (db, access) = await CreateAsync(stock: 1);
        var handler = new PlaceOnlineOrderCommandHandler(db, access, Meter());

        var result = await handler.Handle(new PlaceOnlineOrderCommand(Request(2)), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Conflict, result.Error);
        Assert.Empty(db.OnlineOrders);
        Assert.Equal(1m, OnHand(db));
    }

    [Fact]
    public async Task BankTransfer_ReservesStockSoItCannotBeSoldTwice()
    {
        var (db, access) = await CreateAsync(stock: 1);
        var handler = new PlaceOnlineOrderCommandHandler(db, access, Meter());

        var first = await handler.Handle(new PlaceOnlineOrderCommand(Request(1, OnlinePaymentMethod.BankTransfer)), CancellationToken.None);
        var second = await handler.Handle(new PlaceOnlineOrderCommand(Request(1)), CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.Equal("PendingPayment", first.Data!.Status);
        Assert.Equal(1m, OnHand(db)); // reserved, not yet taken
        Assert.Equal(StoreErrorKind.Conflict, second.Error);
    }

    [Fact]
    public async Task ExpiredReservation_ReleasesTheStock()
    {
        var (db, access) = await CreateAsync(stock: 1);
        var handler = new PlaceOnlineOrderCommandHandler(db, access, Meter());
        await handler.Handle(new PlaceOnlineOrderCommand(Request(1, OnlinePaymentMethod.BankTransfer)), CancellationToken.None);
        foreach (var reservation in db.StockReservations)
        {
            reservation.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        }

        await db.SaveChangesAsync();

        var again = await handler.Handle(new PlaceOnlineOrderCommand(Request(1)), CancellationToken.None);

        Assert.True(again.Succeeded, again.Message);
    }

    [Fact]
    public async Task ConfirmPayment_TakesReservedStock()
    {
        var (db, access) = await CreateAsync(stock: 3);
        var place = new PlaceOnlineOrderCommandHandler(db, access, Meter());
        await place.Handle(new PlaceOnlineOrderCommand(Request(2, OnlinePaymentMethod.BankTransfer)), CancellationToken.None);
        var orderId = db.OnlineOrders.Single().Id;

        var result = await new ConfirmStoreOrderPaymentCommandHandler(db, access)
            .Handle(new ConfirmStoreOrderPaymentCommand(orderId, "admin"), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(1m, OnHand(db));
        Assert.All(db.StockReservations, r => Assert.Equal(StockReservationStatus.Consumed, r.Status));
    }

    [Fact]
    public async Task CancelConfirmedOrder_RestocksInventory()
    {
        var (db, access) = await CreateAsync(stock: 3);
        await new PlaceOnlineOrderCommandHandler(db, access, Meter())
            .Handle(new PlaceOnlineOrderCommand(Request(2)), CancellationToken.None);
        var orderId = db.OnlineOrders.Single().Id;
        Assert.Equal(1m, OnHand(db));

        var result = await new CancelStoreOrderCommandHandler(db, access)
            .Handle(new CancelStoreOrderCommand(orderId, "admin"), CancellationToken.None);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(3m, OnHand(db));
    }

    [Fact]
    public async Task Checkout_IsRefusedWhenTheOrderLimitIsReached()
    {
        var (db, access) = await CreateAsync(stock: 5);
        var handler = new PlaceOnlineOrderCommandHandler(db, access, Meter(allow: false));

        var result = await handler.Handle(new PlaceOnlineOrderCommand(Request(1)), CancellationToken.None);

        Assert.Equal(StoreErrorKind.LimitReached, result.Error);
        Assert.Empty(db.OnlineOrders);
    }

    [Fact]
    public async Task PublishingRequiresAtLeastOnePicture()
    {
        var (db, access) = await CreateAsync(stock: 5);
        var handler = new SetStoreProductCommandHandler(db, access, Mock.Of<IStoreImageStorage>());

        var result = await handler.Handle(
            new SetStoreProductCommand(_productForSaleId, Published: true, null, null, 0, null, "admin"), CancellationToken.None);

        Assert.Equal(StoreErrorKind.Validation, result.Error);
    }

    [Fact]
    public async Task StoreAdministration_RequiresTheAddOn()
    {
        var (db, access) = await CreateAsync(stock: 5, entitled: false);

        var result = await new ListStoreCatalogQueryHandler(db, access, Mock.Of<IStoreImageStorage>())
            .Handle(new ListStoreCatalogQuery(), CancellationToken.None);

        Assert.Equal(StoreErrorKind.NotEntitled, result.Error);
    }
}
