using System.Net.Mail;
using Finbuckle.MultiTenant.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Store;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Store;

public sealed record StoreSettingsDto(
    string StoreName,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    string? PickupInstructions,
    string? BankTransferInstructions,
    string Currency,
    Guid? StorageId,
    int ReservationHours,
    bool IsOpen,
    string CardProvider = "None",
    string? RedsysMerchantCode = null,
    string? RedsysTerminal = null,
    bool RedsysProduction = false,
    bool HasRedsysSecret = false,
    string? RedsysSecret = null);

public sealed record StoreImageDto(Guid Id, string Url, string? AltText, int SortOrder);

public sealed record StoreCatalogItemDto(
    Guid ProductForSaleId,
    Guid? StoreProductId,
    string Name,
    string Code,
    decimal Price,
    decimal TaxRate,
    bool StockTracked,
    decimal? AvailableStock,
    bool Published,
    string? Title,
    string? PublicDescription,
    int SortOrder,
    int? MaxPerOrder,
    IReadOnlyList<StoreImageDto> Images);

public sealed record StoreOrderLineDto(string ProductName, int Quantity, decimal UnitPrice);

public sealed record StoreOrderDto(
    Guid Id,
    long Number,
    string Status,
    string PaymentMethod,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    string? Notes,
    decimal TotalAmount,
    string Currency,
    DateTime CreatedAt,
    DateTime? ReservedUntil,
    IReadOnlyList<StoreOrderLineDto> Lines,
    string? ShippingAddress = null,
    string? BillingName = null,
    string? BillingTaxId = null,
    string? BillingAddress = null,
    Guid? ShopCustomerId = null,
    DateTime? PaidAt = null,
    string? PaymentResponseCode = null);

/// <summary>Resolves the current tenant and whether it may use the online store.</summary>
public sealed class StoreAccess(IMultiTenantContextAccessor<AppTenantInfo> tenantAccessor, IAddOnEntitlementService entitlements)
{
    public string? TenantIdentifier => tenantAccessor.MultiTenantContext?.TenantInfo?.Identifier;

    public async Task<StoreEntitlement> GetEntitlementAsync(CancellationToken cancellationToken)
    {
        var identifier = TenantIdentifier;
        return identifier is null
            ? StoreEntitlement.None(Guid.Empty)
            : await entitlements.GetStoreEntitlementAsync(identifier, cancellationToken);
    }
}

internal static class StoreMapping
{
    public static StoreSettingsDto ToDto(StoreSettings s) => new(
        s.StoreName, s.Description, s.ContactEmail, s.ContactPhone, s.PickupInstructions, s.BankTransferInstructions,
        s.Currency, s.StorageId, s.ReservationHours, s.IsOpen,
        s.CardProvider.ToString(), s.RedsysMerchantCode, s.RedsysTerminal, s.RedsysProduction, !string.IsNullOrEmpty(s.RedsysSecretProtected));

    public static StoreSettingsDto DefaultSettings() => new(string.Empty, null, null, null, null, null, "EUR", null, 48, false);

    public static StoreOrderDto ToDto(OnlineOrder order) => new(
        order.Id, order.Number, order.Status.ToString(), order.PaymentMethod.ToString(), order.CustomerName, order.CustomerEmail,
        order.CustomerPhone, order.Notes, order.TotalAmount, order.Currency, order.CreatedAt, order.ReservedUntil,
        order.Lines.Select(l => new StoreOrderLineDto(l.ProductName, l.Quantity, l.UnitPrice)).ToList(),
        order.ShippingAddress, order.BillingName, order.BillingTaxId, order.BillingAddress, order.ShopCustomerId,
        order.PaidAt, order.PaymentResponseCode);

    public static bool IsValidEmail(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 256)
        {
            return false;
        }

        return MailAddress.TryCreate(value.Trim(), out var address) && address.Address == value.Trim();
    }
}

// ---------------------------------------------------------------- settings

public sealed record GetStoreSettingsQuery : IRequest<StoreResult<StoreSettingsDto>>;

public sealed record UpsertStoreSettingsCommand(StoreSettingsDto Settings, string? User) : IRequest<StoreResult<StoreSettingsDto>>;

public sealed class GetStoreSettingsQueryHandler(OpplatDbContext db, StoreAccess access)
    : IRequestHandler<GetStoreSettingsQuery, StoreResult<StoreSettingsDto>>
{
    public async Task<StoreResult<StoreSettingsDto>> Handle(GetStoreSettingsQuery request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<StoreSettingsDto>.NotEntitled();
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        return StoreResult<StoreSettingsDto>.Ok(settings is null ? StoreMapping.DefaultSettings() : StoreMapping.ToDto(settings));
    }
}

public sealed class UpsertStoreSettingsCommandHandler(
    OpplatDbContext db,
    StoreAccess access,
    IStoreSecretProtector protector,
    IOptions<StorePaymentOptions> paymentOptions)
    : IRequestHandler<UpsertStoreSettingsCommand, StoreResult<StoreSettingsDto>>
{
    public async Task<StoreResult<StoreSettingsDto>> Handle(UpsertStoreSettingsCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<StoreSettingsDto>.NotEntitled();
        }

        var input = request.Settings;
        if (string.IsNullOrWhiteSpace(input.StoreName) || input.StoreName.Trim().Length > 120)
        {
            return StoreResult<StoreSettingsDto>.Invalid("The store name is required (maximum 120 characters).");
        }

        if (!string.IsNullOrWhiteSpace(input.ContactEmail) && !StoreMapping.IsValidEmail(input.ContactEmail))
        {
            return StoreResult<StoreSettingsDto>.Invalid("The contact email is not valid.");
        }

        if (input.ReservationHours is < 1 or > 168)
        {
            return StoreResult<StoreSettingsDto>.Invalid("Reservation hours must be between 1 and 168.");
        }

        if (input.StorageId is { } storageId && !await db.Storages.AnyAsync(s => s.Id == storageId, cancellationToken))
        {
            return StoreResult<StoreSettingsDto>.Invalid("The selected warehouse does not exist.");
        }

        var now = DateTime.UtcNow;
        var settings = await db.StoreSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = new StoreSettings { Id = Guid.NewGuid(), CreatedAt = now, CreatedBy = request.User };
            db.StoreSettings.Add(settings);
        }

        if (!Enum.TryParse<StoreCardProvider>(input.CardProvider, ignoreCase: true, out var provider) || !Enum.IsDefined(provider))
        {
            return StoreResult<StoreSettingsDto>.Invalid("The card payment provider is not supported.");
        }

        if (provider == StoreCardProvider.Test && !paymentOptions.Value.AllowTestProvider)
        {
            return StoreResult<StoreSettingsDto>.Invalid("The test payment provider is not available on this platform.");
        }

        var newSecret = string.IsNullOrWhiteSpace(input.RedsysSecret) ? null : input.RedsysSecret.Trim();
        if (provider == StoreCardProvider.Redsys)
        {
            var merchantCode = input.RedsysMerchantCode?.Trim();
            var terminal = input.RedsysTerminal?.Trim();
            if (string.IsNullOrEmpty(merchantCode) || merchantCode.Length > 20 || !merchantCode.All(char.IsAsciiDigit))
            {
                return StoreResult<StoreSettingsDto>.Invalid("The Redsys merchant code (FUC) is required and must be numeric.");
            }

            if (string.IsNullOrEmpty(terminal) || terminal.Length > 5 || !terminal.All(char.IsAsciiDigit))
            {
                return StoreResult<StoreSettingsDto>.Invalid("The Redsys terminal is required and must be numeric.");
            }

            if (newSecret is null && string.IsNullOrEmpty(settings.RedsysSecretProtected))
            {
                return StoreResult<StoreSettingsDto>.Invalid("The Redsys secret key is required.");
            }

            if (newSecret is not null && !Convert.TryFromBase64String(newSecret, new byte[newSecret.Length], out var length))
            {
                return StoreResult<StoreSettingsDto>.Invalid("The Redsys secret key must be the base64 key of the Redsys back-office.");
            }
        }

        settings.StoreName = input.StoreName.Trim();
        settings.Description = input.Description?.Trim();
        settings.ContactEmail = input.ContactEmail?.Trim();
        settings.ContactPhone = input.ContactPhone?.Trim();
        settings.PickupInstructions = input.PickupInstructions?.Trim();
        settings.BankTransferInstructions = input.BankTransferInstructions?.Trim();
        settings.Currency = "EUR";
        settings.StorageId = input.StorageId;
        settings.ReservationHours = input.ReservationHours;
        settings.IsOpen = input.IsOpen;
        settings.CardProvider = provider;
        settings.RedsysMerchantCode = input.RedsysMerchantCode?.Trim();
        settings.RedsysTerminal = input.RedsysTerminal?.Trim();
        settings.RedsysProduction = input.RedsysProduction;
        if (newSecret is not null)
        {
            settings.RedsysSecretProtected = protector.Protect(newSecret);
        }

        settings.ModifiedAt = now;
        settings.ModifiedBy = request.User;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreSettingsDto>.Ok(StoreMapping.ToDto(settings));
    }
}

// ---------------------------------------------------------------- catalog

public sealed record ListStoreCatalogQuery : IRequest<StoreResult<IReadOnlyList<StoreCatalogItemDto>>>;

public sealed record SetStoreProductCommand(
    Guid ProductForSaleId,
    bool Published,
    string? Title,
    string? PublicDescription,
    int SortOrder,
    int? MaxPerOrder,
    string? User) : IRequest<StoreResult<StoreCatalogItemDto>>;

public sealed record UploadStoreProductImageCommand(
    Guid ProductForSaleId,
    byte[] Content,
    string ContentType,
    string? AltText,
    string? User) : IRequest<StoreResult<StoreImageDto>>;

public sealed record DeleteStoreProductImageCommand(Guid ImageId) : IRequest<StoreResult<Empty>>;

internal static class StoreCatalogMapping
{
    public static async Task<List<StoreCatalogItemDto>> BuildAsync(
        OpplatDbContext db, IStoreImageStorage images, Guid? storageId, Guid? onlyProductForSaleId, CancellationToken cancellationToken)
    {
        var products = db.ProductsForSale.AsNoTracking().Where(p => p.Active);
        if (onlyProductForSaleId is { } id)
        {
            products = products.Where(p => p.Id == id);
        }

        var productList = await products.OrderBy(p => p.Name).ToListAsync(cancellationToken);
        var ids = productList.Select(p => p.Id).ToList();
        var storeProducts = await db.StoreProducts.AsNoTracking()
            .Include(s => s.Images)
            .Where(s => ids.Contains(s.ProductForSaleId))
            .ToDictionaryAsync(s => s.ProductForSaleId, cancellationToken);

        var inventoryIds = productList.Where(p => p.InventoryProductId != null).Select(p => p.InventoryProductId!.Value).Distinct().ToList();
        var stock = await StoreStock.AvailableAsync(db, inventoryIds, storageId, DateTime.UtcNow, null, cancellationToken);

        return productList.Select(p =>
        {
            storeProducts.TryGetValue(p.Id, out var store);
            decimal? available = p.InventoryProductId is { } inventoryId ? stock.GetValueOrDefault(inventoryId) : null;
            var storeImages = (store?.Images ?? [])
                .OrderBy(i => i.SortOrder)
                .Select(i => new StoreImageDto(i.Id, images.GetPublicUrl(i.StorageKey), i.AltText, i.SortOrder))
                .ToList();
            return new StoreCatalogItemDto(
                p.Id, store?.Id, p.Name, p.Code, p.Price, p.TaxRate, p.InventoryProductId is not null, available,
                store?.IsPublished ?? false, store?.Title, store?.PublicDescription, store?.SortOrder ?? 0, store?.MaxPerOrder, storeImages);
        }).ToList();
    }
}

public sealed class ListStoreCatalogQueryHandler(OpplatDbContext db, StoreAccess access, IStoreImageStorage images)
    : IRequestHandler<ListStoreCatalogQuery, StoreResult<IReadOnlyList<StoreCatalogItemDto>>>
{
    public async Task<StoreResult<IReadOnlyList<StoreCatalogItemDto>>> Handle(ListStoreCatalogQuery request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<IReadOnlyList<StoreCatalogItemDto>>.NotEntitled();
        }

        var storageId = await db.StoreSettings.AsNoTracking().Select(s => s.StorageId).FirstOrDefaultAsync(cancellationToken);
        return StoreResult<IReadOnlyList<StoreCatalogItemDto>>.Ok(
            await StoreCatalogMapping.BuildAsync(db, images, storageId, null, cancellationToken));
    }
}

public sealed class SetStoreProductCommandHandler(OpplatDbContext db, StoreAccess access, IStoreImageStorage images)
    : IRequestHandler<SetStoreProductCommand, StoreResult<StoreCatalogItemDto>>
{
    public async Task<StoreResult<StoreCatalogItemDto>> Handle(SetStoreProductCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<StoreCatalogItemDto>.NotEntitled();
        }

        if (request.MaxPerOrder is < 1 or > 999)
        {
            return StoreResult<StoreCatalogItemDto>.Invalid("The maximum per order must be between 1 and 999.");
        }

        if (!await db.ProductsForSale.AnyAsync(p => p.Id == request.ProductForSaleId && p.Active, cancellationToken))
        {
            return StoreResult<StoreCatalogItemDto>.NotFound("The product was not found or is not active.");
        }

        var now = DateTime.UtcNow;
        var store = await db.StoreProducts.Include(s => s.Images)
            .FirstOrDefaultAsync(s => s.ProductForSaleId == request.ProductForSaleId, cancellationToken);
        if (store is null)
        {
            store = new StoreProduct { Id = Guid.NewGuid(), ProductForSaleId = request.ProductForSaleId, CreatedAt = now, CreatedBy = request.User };
            db.StoreProducts.Add(store);
        }

        if (request.Published && store.Images.Count == 0)
        {
            return StoreResult<StoreCatalogItemDto>.Invalid("Attach at least one picture before publishing the product.");
        }

        store.IsPublished = request.Published;
        store.Title = request.Title?.Trim();
        store.PublicDescription = request.PublicDescription?.Trim();
        store.SortOrder = request.SortOrder;
        store.MaxPerOrder = request.MaxPerOrder;
        store.ModifiedAt = now;
        store.ModifiedBy = request.User;
        await db.SaveChangesAsync(cancellationToken);

        var storageId = await db.StoreSettings.AsNoTracking().Select(s => s.StorageId).FirstOrDefaultAsync(cancellationToken);
        var item = (await StoreCatalogMapping.BuildAsync(db, images, storageId, request.ProductForSaleId, cancellationToken)).Single();
        return StoreResult<StoreCatalogItemDto>.Ok(item);
    }
}

public sealed class UploadStoreProductImageCommandHandler(
    OpplatDbContext db,
    StoreAccess access,
    IStoreImageStorage images,
    IOptions<OnlineStoreOptions> options) : IRequestHandler<UploadStoreProductImageCommand, StoreResult<StoreImageDto>>
{
    public async Task<StoreResult<StoreImageDto>> Handle(UploadStoreProductImageCommand request, CancellationToken cancellationToken)
    {
        var entitlement = await access.GetEntitlementAsync(cancellationToken);
        if (!entitlement.IsActive || access.TenantIdentifier is not { } tenantIdentifier)
        {
            return StoreResult<StoreImageDto>.NotEntitled();
        }

        var settings = options.Value;
        if (request.Content.Length == 0 || request.Content.Length > settings.MaxImageBytes)
        {
            return StoreResult<StoreImageDto>.Invalid($"The image must be smaller than {settings.MaxImageBytes / (1024 * 1024)} MB.");
        }

        if (!ImageSignature.Matches(request.Content, request.ContentType))
        {
            return StoreResult<StoreImageDto>.Invalid("Only JPEG, PNG and WebP images are supported.");
        }

        if (!await db.ProductsForSale.AnyAsync(p => p.Id == request.ProductForSaleId && p.Active, cancellationToken))
        {
            return StoreResult<StoreImageDto>.NotFound("The product was not found or is not active.");
        }

        var now = DateTime.UtcNow;
        var store = await db.StoreProducts.Include(s => s.Images)
            .FirstOrDefaultAsync(s => s.ProductForSaleId == request.ProductForSaleId, cancellationToken);
        if (store is null)
        {
            store = new StoreProduct { Id = Guid.NewGuid(), ProductForSaleId = request.ProductForSaleId, CreatedAt = now, CreatedBy = request.User };
            db.StoreProducts.Add(store);
        }

        if (store.Images.Count >= settings.MaxImagesPerProduct)
        {
            return StoreResult<StoreImageDto>.LimitReached($"A product can have at most {settings.MaxImagesPerProduct} pictures.");
        }

        var usedBytes = await db.StoreProductImages.SumAsync(i => (long?)i.SizeBytes, cancellationToken) ?? 0L;
        var quotaBytes = (long)(entitlement.Limits!.MaxImageStorageGb * 1024m * 1024m * 1024m);
        if (usedBytes + request.Content.Length > quotaBytes)
        {
            return StoreResult<StoreImageDto>.LimitReached("The picture storage of your traffic plan is full. Upgrade the plan or delete pictures.");
        }

        string key;
        await using (var stream = new MemoryStream(request.Content))
        {
            key = await images.SaveAsync(tenantIdentifier, stream, request.ContentType, cancellationToken);
        }

        var image = new StoreProductImage
        {
            Id = Guid.NewGuid(),
            StoreProductId = store.Id,
            StorageKey = key,
            ContentType = request.ContentType,
            SizeBytes = request.Content.Length,
            AltText = request.AltText?.Trim(),
            SortOrder = store.Images.Count == 0 ? 0 : store.Images.Max(i => i.SortOrder) + 1,
            CreatedAt = now,
            ModifiedAt = now,
            CreatedBy = request.User
        };
        db.StoreProductImages.Add(image);
        store.ModifiedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreImageDto>.Ok(new StoreImageDto(image.Id, images.GetPublicUrl(key), image.AltText, image.SortOrder));
    }
}

public sealed class DeleteStoreProductImageCommandHandler(OpplatDbContext db, StoreAccess access, IStoreImageStorage images)
    : IRequestHandler<DeleteStoreProductImageCommand, StoreResult<Empty>>
{
    public async Task<StoreResult<Empty>> Handle(DeleteStoreProductImageCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<Empty>.NotEntitled();
        }

        var image = await db.StoreProductImages.Include(i => i.StoreProduct).ThenInclude(p => p!.Images)
            .FirstOrDefaultAsync(i => i.Id == request.ImageId, cancellationToken);
        if (image is null)
        {
            return StoreResult<Empty>.NotFound("The picture was not found.");
        }

        // A published product must keep at least one picture.
        if (image.StoreProduct is { IsPublished: true } product && product.Images.Count <= 1)
        {
            product.IsPublished = false;
        }

        db.StoreProductImages.Remove(image);
        await db.SaveChangesAsync(cancellationToken);
        await images.DeleteAsync(image.StorageKey, cancellationToken);
        return StoreResult<Empty>.Ok(Empty.Value);
    }
}

internal static class ImageSignature
{
    /// <summary>Checks the file's magic bytes so the declared content type cannot be spoofed.</summary>
    public static bool Matches(byte[] content, string contentType) => contentType.ToLowerInvariant() switch
    {
        "image/jpeg" => content.Length > 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF,
        "image/png" => content.Length > 8 && content[0] == 0x89 && content[1] == 0x50 && content[2] == 0x4E && content[3] == 0x47,
        "image/webp" => content.Length > 12
            && content[0] == 'R' && content[1] == 'I' && content[2] == 'F' && content[3] == 'F'
            && content[8] == 'W' && content[9] == 'E' && content[10] == 'B' && content[11] == 'P',
        _ => false
    };
}

// ---------------------------------------------------------------- orders

public sealed record ListStoreOrdersQuery(string? Status) : IRequest<StoreResult<IReadOnlyList<StoreOrderDto>>>;

public sealed record ConfirmStoreOrderPaymentCommand(Guid OrderId, string? User) : IRequest<StoreResult<StoreOrderDto>>;

public sealed record FulfillStoreOrderCommand(Guid OrderId, string? User) : IRequest<StoreResult<StoreOrderDto>>;

public sealed record CancelStoreOrderCommand(Guid OrderId, string? User) : IRequest<StoreResult<StoreOrderDto>>;

internal static class StoreOrderLifecycle
{
    /// <summary>
    /// Takes the stock of an order waiting for payment and confirms it. Used by the tenant ("payment received") and
    /// by the card gateway notification. <paramref name="paidOnline"/> stamps the payment time.
    /// </summary>
    public static Task<StoreResult<StoreOrderDto>> ConfirmAsync(
        OpplatDbContext db,
        string tenant,
        System.Linq.Expressions.Expression<Func<OnlineOrder, bool>> match,
        string? user,
        CancellationToken cancellationToken,
        bool paidOnline = false) =>
        StoreStock.WithStockLockAsync(db, tenant, async () =>
        {
            var order = await db.OnlineOrders.Include(o => o.Lines).Include(o => o.Reservations)
                .FirstOrDefaultAsync(match, cancellationToken);
            if (order is null)
            {
                return StoreResult<StoreOrderDto>.NotFound("The order was not found.");
            }

            if (order.Status is not (OnlineOrderStatus.PendingPayment or OnlineOrderStatus.Expired))
            {
                return StoreResult<StoreOrderDto>.Conflict("Only orders waiting for payment can be confirmed.");
            }

            var storageId = await db.StoreSettings.AsNoTracking().Select(s => s.StorageId).FirstOrDefaultAsync(cancellationToken);
            var productIds = order.Lines.Select(l => l.ProductForSaleId).ToList();
            var products = await db.ProductsForSale.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
            var tracked = order.Lines
                .Where(l => products.TryGetValue(l.ProductForSaleId, out var p) && p.InventoryProductId is not null)
                .Select(l => (InventoryId: products[l.ProductForSaleId].InventoryProductId!.Value, l.Quantity))
                .GroupBy(l => l.InventoryId)
                .ToDictionary(g => g.Key, g => (decimal)g.Sum(l => l.Quantity));

            // This order's own reservation must not count against itself.
            var available = await StoreStock.AvailableAsync(db, tracked.Keys.ToList(), storageId, DateTime.UtcNow, order.Id, cancellationToken);
            var short_ = tracked.FirstOrDefault(t => available.GetValueOrDefault(t.Key) < t.Value);
            if (short_.Key != Guid.Empty)
            {
                return StoreResult<StoreOrderDto>.Conflict("There is not enough stock left to confirm this order.");
            }

            var note = StoreStock.OrderNote(order.Id);
            foreach (var (inventoryId, quantity) in tracked)
            {
                await StoreStock.TakeAsync(db, inventoryId, quantity, storageId, note, user ?? "store", cancellationToken);
            }

            foreach (var reservation in order.Reservations)
            {
                reservation.Status = StockReservationStatus.Consumed;
            }

            var now = DateTime.UtcNow;
            order.Status = OnlineOrderStatus.Confirmed;
            order.ReservedUntil = null;
            order.ModifiedAt = now;
            order.ModifiedBy = user;
            if (paidOnline)
            {
                order.PaidAt = now;
            }

            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<StoreOrderDto>.Ok(StoreMapping.ToDto(order));
        }, cancellationToken);

    /// <summary>Marks unpaid orders whose reservation ran out as expired. Their stock is free again through the reservation expiry.</summary>
    public static async Task ExpireStaleAsync(OpplatDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var stale = await db.OnlineOrders.Include(o => o.Reservations)
            .Where(o => o.Status == OnlineOrderStatus.PendingPayment && o.ReservedUntil != null && o.ReservedUntil <= now)
            .ToListAsync(cancellationToken);
        foreach (var order in stale)
        {
            order.Status = OnlineOrderStatus.Expired;
            order.ModifiedAt = now;
            foreach (var reservation in order.Reservations.Where(r => r.Status == StockReservationStatus.Active))
            {
                reservation.Status = StockReservationStatus.Released;
            }
        }

        if (stale.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

public sealed class ListStoreOrdersQueryHandler(OpplatDbContext db, StoreAccess access)
    : IRequestHandler<ListStoreOrdersQuery, StoreResult<IReadOnlyList<StoreOrderDto>>>
{
    public async Task<StoreResult<IReadOnlyList<StoreOrderDto>>> Handle(ListStoreOrdersQuery request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<IReadOnlyList<StoreOrderDto>>.NotEntitled();
        }

        await StoreOrderLifecycle.ExpireStaleAsync(db, cancellationToken);

        var query = db.OnlineOrders.AsNoTracking().Include(o => o.Lines).AsQueryable();
        if (Enum.TryParse<OnlineOrderStatus>(request.Status, ignoreCase: true, out var status))
        {
            query = query.Where(o => o.Status == status);
        }

        var orders = await query.OrderByDescending(o => o.CreatedAt).Take(200).ToListAsync(cancellationToken);
        return StoreResult<IReadOnlyList<StoreOrderDto>>.Ok(orders.Select(StoreMapping.ToDto).ToList());
    }
}

public sealed class ConfirmStoreOrderPaymentCommandHandler(OpplatDbContext db, StoreAccess access)
    : IRequestHandler<ConfirmStoreOrderPaymentCommand, StoreResult<StoreOrderDto>>
{
    public async Task<StoreResult<StoreOrderDto>> Handle(ConfirmStoreOrderPaymentCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive || access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<StoreOrderDto>.NotEntitled();
        }

        return await StoreOrderLifecycle.ConfirmAsync(db, tenant, o => o.Id == request.OrderId, request.User, cancellationToken);
    }
}

public sealed class FulfillStoreOrderCommandHandler(OpplatDbContext db, StoreAccess access)
    : IRequestHandler<FulfillStoreOrderCommand, StoreResult<StoreOrderDto>>
{
    public async Task<StoreResult<StoreOrderDto>> Handle(FulfillStoreOrderCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive)
        {
            return StoreResult<StoreOrderDto>.NotEntitled();
        }

        var order = await db.OnlineOrders.Include(o => o.Lines).FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
        if (order is null)
        {
            return StoreResult<StoreOrderDto>.NotFound("The order was not found.");
        }

        if (order.Status != OnlineOrderStatus.Confirmed)
        {
            return StoreResult<StoreOrderDto>.Conflict("Only confirmed orders can be fulfilled.");
        }

        order.Status = OnlineOrderStatus.Fulfilled;
        order.ModifiedAt = DateTime.UtcNow;
        order.ModifiedBy = request.User;
        await db.SaveChangesAsync(cancellationToken);
        return StoreResult<StoreOrderDto>.Ok(StoreMapping.ToDto(order));
    }
}

public sealed class CancelStoreOrderCommandHandler(OpplatDbContext db, StoreAccess access)
    : IRequestHandler<CancelStoreOrderCommand, StoreResult<StoreOrderDto>>
{
    public async Task<StoreResult<StoreOrderDto>> Handle(CancelStoreOrderCommand request, CancellationToken cancellationToken)
    {
        if (!(await access.GetEntitlementAsync(cancellationToken)).IsActive || access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<StoreOrderDto>.NotEntitled();
        }

        return await StoreStock.WithStockLockAsync(db, tenant, async () =>
        {
            var order = await db.OnlineOrders.Include(o => o.Lines).Include(o => o.Reservations)
                .FirstOrDefaultAsync(o => o.Id == request.OrderId, cancellationToken);
            if (order is null)
            {
                return StoreResult<StoreOrderDto>.NotFound("The order was not found.");
            }

            if (order.Status is OnlineOrderStatus.Cancelled or OnlineOrderStatus.Fulfilled)
            {
                return StoreResult<StoreOrderDto>.Conflict("This order can no longer be cancelled.");
            }

            if (order.Status == OnlineOrderStatus.Confirmed)
            {
                await StoreStock.RestockAsync(db, StoreStock.OrderNote(order.Id), request.User ?? "store", cancellationToken);
            }

            foreach (var reservation in order.Reservations.Where(r => r.Status == StockReservationStatus.Active))
            {
                reservation.Status = StockReservationStatus.Released;
            }

            order.Status = OnlineOrderStatus.Cancelled;
            order.ReservedUntil = null;
            order.ModifiedAt = DateTime.UtcNow;
            order.ModifiedBy = request.User;
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<StoreOrderDto>.Ok(StoreMapping.ToDto(order));
        }, cancellationToken);
    }
}
