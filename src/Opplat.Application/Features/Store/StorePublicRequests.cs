using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Entities.Store;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Store;

public sealed record PublicStoreDto(
    string StoreName,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    string Currency,
    bool IsOpen,
    bool ShowPoweredByBadge,
    string? PickupInstructions,
    string? BankTransferInstructions,
    bool CardPaymentsEnabled = false);

public sealed record PublicImageDto(string Url, string? AltText);

public sealed record PublicProductDto(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    string Currency,
    bool InStock,
    int MaxQuantity,
    IReadOnlyList<PublicImageDto> Images);

public sealed record CheckoutLineRequest(Guid ProductId, int Quantity);

public sealed record CheckoutRequest(
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    string? Notes,
    OnlinePaymentMethod PaymentMethod,
    IReadOnlyList<CheckoutLineRequest> Lines,
    Guid? ShippingAddressId = null,
    Guid? BillingAddressId = null,
    bool RequestInvoice = false);

public sealed record OrderConfirmationDto(
    long Number,
    string Token,
    string Status,
    decimal Total,
    string Currency,
    DateTime? ReservedUntil,
    string? PaymentInstructions,
    string PaymentMethod = "",
    bool PaymentDeclined = false);

internal static class PublicStoreGate
{
    /// <summary>Maps a traffic-meter refusal to a result the storefront can show.</summary>
    public static StoreResult<T> Refuse<T>(StoreAccessDecision decision) => decision.Reason switch
    {
        StoreAccessDecision.TrafficLimitReached => StoreResult<T>.LimitReached("This store is temporarily unavailable. Please try again later."),
        StoreAccessDecision.OrderLimitReached => StoreResult<T>.LimitReached("This store cannot take more orders right now. Please contact the shop."),
        _ => StoreResult<T>.NotEntitled("This store is not available.")
    };
}

public sealed record GetPublicStoreQuery : IRequest<StoreResult<PublicStoreDto>>;

public sealed record ListPublicProductsQuery : IRequest<StoreResult<IReadOnlyList<PublicProductDto>>>;

public sealed record GetPublicProductQuery(Guid ProductId) : IRequest<StoreResult<PublicProductDto>>;

/// <param name="ShopCustomerId">The signed-in shopper, if any; enables saved addresses and invoice data.</param>
public sealed record PlaceOnlineOrderCommand(CheckoutRequest Request, Guid? ShopCustomerId = null) : IRequest<StoreResult<OrderConfirmationDto>>;

public sealed record GetPublicOrderQuery(string Token) : IRequest<StoreResult<OrderConfirmationDto>>;

internal static class PublicCatalog
{
    public const int DefaultMaxQuantity = 20;

    public static async Task<List<PublicProductDto>> BuildAsync(
        OpplatDbContext db, IStoreImageStorage images, StoreSettings settings, Guid? onlyStoreProductId, CancellationToken cancellationToken)
    {
        var query = db.StoreProducts.AsNoTracking().Include(s => s.Images).Where(s => s.IsPublished);
        if (onlyStoreProductId is { } id)
        {
            query = query.Where(s => s.Id == id);
        }

        var storeProducts = await query.OrderBy(s => s.SortOrder).ToListAsync(cancellationToken);
        var productIds = storeProducts.Select(s => s.ProductForSaleId).ToList();
        var products = await db.ProductsForSale.AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.Active)
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var inventoryIds = products.Values.Where(p => p.InventoryProductId != null).Select(p => p.InventoryProductId!.Value).Distinct().ToList();
        var stock = await StoreStock.AvailableAsync(db, inventoryIds, settings.StorageId, DateTime.UtcNow, null, cancellationToken);

        var result = new List<PublicProductDto>();
        foreach (var store in storeProducts)
        {
            if (!products.TryGetValue(store.ProductForSaleId, out var product))
            {
                continue;
            }

            var cap = store.MaxPerOrder ?? DefaultMaxQuantity;
            var maxQuantity = product.InventoryProductId is { } inventoryId
                ? (int)Math.Min(cap, Math.Floor(stock.GetValueOrDefault(inventoryId)))
                : cap;
            result.Add(new PublicProductDto(
                store.Id,
                store.Title ?? product.Name,
                store.PublicDescription ?? product.Description,
                product.Price,
                settings.Currency,
                maxQuantity > 0,
                Math.Max(0, maxQuantity),
                store.Images.OrderBy(i => i.SortOrder).Select(i => new PublicImageDto(images.GetPublicUrl(i.StorageKey), i.AltText)).ToList()));
        }

        return result;
    }
}

public sealed class GetPublicStoreQueryHandler(OpplatDbContext db, StoreAccess access, IStoreTrafficMeter meter, IOptions<StorePaymentOptions> payments)
    : IRequestHandler<GetPublicStoreQuery, StoreResult<PublicStoreDto>>
{
    public async Task<StoreResult<PublicStoreDto>> Handle(GetPublicStoreQuery request, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<PublicStoreDto>.NotFound("Store not found.");
        }

        var decision = await meter.CheckAccessAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<PublicStoreDto>(decision);
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            return StoreResult<PublicStoreDto>.NotFound("Store not found.");
        }

        return StoreResult<PublicStoreDto>.Ok(new PublicStoreDto(
            settings.StoreName, settings.Description, settings.ContactEmail, settings.ContactPhone, settings.Currency,
            settings.IsOpen, decision.ShowPoweredByBadge, settings.PickupInstructions, settings.BankTransferInstructions,
            StoreCardPayments.IsEnabled(settings, payments.Value)));
    }
}

public sealed class ListPublicProductsQueryHandler(OpplatDbContext db, StoreAccess access, IStoreTrafficMeter meter, IStoreImageStorage images)
    : IRequestHandler<ListPublicProductsQuery, StoreResult<IReadOnlyList<PublicProductDto>>>
{
    public async Task<StoreResult<IReadOnlyList<PublicProductDto>>> Handle(ListPublicProductsQuery request, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<IReadOnlyList<PublicProductDto>>.NotFound("Store not found.");
        }

        var decision = await meter.RecordPageViewAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<IReadOnlyList<PublicProductDto>>(decision);
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is not { IsOpen: true })
        {
            return StoreResult<IReadOnlyList<PublicProductDto>>.Ok([]);
        }

        return StoreResult<IReadOnlyList<PublicProductDto>>.Ok(await PublicCatalog.BuildAsync(db, images, settings, null, cancellationToken));
    }
}

public sealed class GetPublicProductQueryHandler(OpplatDbContext db, StoreAccess access, IStoreTrafficMeter meter, IStoreImageStorage images)
    : IRequestHandler<GetPublicProductQuery, StoreResult<PublicProductDto>>
{
    public async Task<StoreResult<PublicProductDto>> Handle(GetPublicProductQuery request, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<PublicProductDto>.NotFound("Store not found.");
        }

        var decision = await meter.RecordPageViewAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<PublicProductDto>(decision);
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is not { IsOpen: true })
        {
            return StoreResult<PublicProductDto>.NotFound("Product not found.");
        }

        var product = (await PublicCatalog.BuildAsync(db, images, settings, request.ProductId, cancellationToken)).FirstOrDefault();
        return product is null ? StoreResult<PublicProductDto>.NotFound("Product not found.") : StoreResult<PublicProductDto>.Ok(product);
    }
}

public sealed class PlaceOnlineOrderCommandHandler(OpplatDbContext db, StoreAccess access, IStoreTrafficMeter meter)
    : IRequestHandler<PlaceOnlineOrderCommand, StoreResult<OrderConfirmationDto>>
{
    private const int MaxLines = 50;

    public async Task<StoreResult<OrderConfirmationDto>> Handle(PlaceOnlineOrderCommand command, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<OrderConfirmationDto>.NotFound("Store not found.");
        }

        var request = command.Request;
        if (string.IsNullOrWhiteSpace(request.CustomerName) || request.CustomerName.Trim().Length > 200)
        {
            return StoreResult<OrderConfirmationDto>.Invalid("Your name is required.");
        }

        if (!StoreMapping.IsValidEmail(request.CustomerEmail))
        {
            return StoreResult<OrderConfirmationDto>.Invalid("A valid email is required.");
        }

        if (!Enum.IsDefined(request.PaymentMethod))
        {
            return StoreResult<OrderConfirmationDto>.Invalid("The payment method is not supported.");
        }

        if (request.Lines is null || request.Lines.Count is 0 or > MaxLines || request.Lines.Any(l => l.Quantity < 1 || l.Quantity > 999))
        {
            return StoreResult<OrderConfirmationDto>.Invalid("The order must contain between 1 and 50 products with valid quantities.");
        }

        var decision = await meter.CheckAccessAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<OrderConfirmationDto>(decision);
        }

        var checkoutData = await ResolveCustomerDataAsync(command, cancellationToken);
        if (checkoutData.Error is not null)
        {
            return checkoutData.Error;
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        if (settings is not { IsOpen: true })
        {
            return StoreResult<OrderConfirmationDto>.Conflict("The store is closed right now.");
        }

        if (request.PaymentMethod == OnlinePaymentMethod.Card && settings.CardProvider == StoreCardProvider.None)
        {
            return StoreResult<OrderConfirmationDto>.Conflict("Card payments are not available in this store.");
        }

        var wanted = request.Lines.GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        return await StoreStock.WithStockLockAsync(db, tenant, async () =>
        {
            var storeProducts = await db.StoreProducts.Where(s => s.IsPublished && wanted.Keys.Contains(s.Id)).ToListAsync(cancellationToken);
            if (storeProducts.Count != wanted.Count)
            {
                return StoreResult<OrderConfirmationDto>.Conflict("One of the products is no longer available.");
            }

            var productIds = storeProducts.Select(s => s.ProductForSaleId).ToList();
            var products = await db.ProductsForSale.Where(p => productIds.Contains(p.Id) && p.Active).ToDictionaryAsync(p => p.Id, cancellationToken);
            if (products.Count != productIds.Count)
            {
                return StoreResult<OrderConfirmationDto>.Conflict("One of the products is no longer available.");
            }

            foreach (var store in storeProducts)
            {
                if (wanted[store.Id] > (store.MaxPerOrder ?? PublicCatalog.DefaultMaxQuantity))
                {
                    return StoreResult<OrderConfirmationDto>.Invalid($"The quantity of '{products[store.ProductForSaleId].Name}' exceeds the limit per order.");
                }
            }

            var now = DateTime.UtcNow;
            var neededStock = storeProducts
                .Where(s => products[s.ProductForSaleId].InventoryProductId is not null)
                .GroupBy(s => products[s.ProductForSaleId].InventoryProductId!.Value)
                .ToDictionary(g => g.Key, g => (decimal)g.Sum(s => wanted[s.Id]));
            var available = await StoreStock.AvailableAsync(db, neededStock.Keys.ToList(), settings.StorageId, now, null, cancellationToken);
            foreach (var (inventoryId, quantity) in neededStock)
            {
                if (available.GetValueOrDefault(inventoryId) < quantity)
                {
                    var name = products.Values.First(p => p.InventoryProductId == inventoryId).Name;
                    return StoreResult<OrderConfirmationDto>.Conflict($"Not enough stock for '{name}'.");
                }
            }

            var orderDecision = await meter.RecordOrderAsync(tenant, cancellationToken);
            if (!orderDecision.Allowed)
            {
                return PublicStoreGate.Refuse<OrderConfirmationDto>(orderDecision);
            }

            var order = new OnlineOrder
            {
                Id = Guid.NewGuid(),
                PublicToken = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant(),
                PaymentMethod = request.PaymentMethod,
                CustomerName = request.CustomerName.Trim(),
                CustomerEmail = request.CustomerEmail.Trim(),
                CustomerPhone = request.CustomerPhone?.Trim(),
                Notes = request.Notes?.Trim(),
                ShopCustomerId = checkoutData.CustomerId,
                ShippingAddress = checkoutData.ShippingAddress,
                BillingName = checkoutData.BillingName,
                BillingTaxId = checkoutData.BillingTaxId,
                BillingAddress = checkoutData.BillingAddress,
                Currency = settings.Currency,
                CreatedAt = now,
                ModifiedAt = now
            };

            foreach (var store in storeProducts)
            {
                var product = products[store.ProductForSaleId];
                order.Lines.Add(new OnlineOrderLine
                {
                    Id = Guid.NewGuid(),
                    ProductForSaleId = product.Id,
                    ProductName = store.Title ?? product.Name,
                    UnitPrice = product.Price,
                    TaxRate = product.TaxRate,
                    Quantity = wanted[store.Id],
                    CreatedAt = now,
                    ModifiedAt = now
                });
            }

            order.TotalAmount = order.Lines.Sum(l => l.UnitPrice * l.Quantity);
            string? instructions;
            if (request.PaymentMethod == OnlinePaymentMethod.PayOnPickup)
            {
                // Cash on pickup: the stock is taken right away so it cannot be sold twice.
                order.Status = OnlineOrderStatus.Confirmed;
                instructions = settings.PickupInstructions;
                var note = StoreStock.OrderNote(order.Id);
                foreach (var (inventoryId, quantity) in neededStock)
                {
                    await StoreStock.TakeAsync(db, inventoryId, quantity, settings.StorageId, note, "online-store", cancellationToken);
                }
            }
            else
            {
                order.Status = OnlineOrderStatus.PendingPayment;
                var isCard = request.PaymentMethod == OnlinePaymentMethod.Card;
                order.ReservedUntil = isCard
                    ? now.AddMinutes(StoreCardPayments.PaymentWindowMinutes)
                    : now.AddHours(settings.ReservationHours);
                instructions = isCard ? null : settings.BankTransferInstructions;
                foreach (var (inventoryId, quantity) in neededStock)
                {
                    order.Reservations.Add(new StockReservation
                    {
                        Id = Guid.NewGuid(),
                        InventoryProductId = inventoryId,
                        Quantity = quantity,
                        ExpiresAt = order.ReservedUntil.Value,
                        Status = StockReservationStatus.Active,
                        CreatedAt = now,
                        ModifiedAt = now
                    });
                }
            }

            db.OnlineOrders.Add(order);
            await db.SaveChangesAsync(cancellationToken);
            return StoreResult<OrderConfirmationDto>.Ok(ToConfirmation(order, instructions));
        }, cancellationToken);
    }

    internal static OrderConfirmationDto ToConfirmation(OnlineOrder order, string? instructions) =>
        new(order.Number, order.PublicToken, order.Status.ToString(), order.TotalAmount, order.Currency, order.ReservedUntil, instructions,
            order.PaymentMethod.ToString(), order.PaymentResponseCode is not null && !StoreCardPayments.IsAuthorized(order.PaymentResponseCode));

    private sealed record CheckoutCustomerData(
        StoreResult<OrderConfirmationDto>? Error,
        Guid? CustomerId = null,
        string? ShippingAddress = null,
        string? BillingName = null,
        string? BillingTaxId = null,
        string? BillingAddress = null);

    /// <summary>Validates the saved addresses and invoice data picked at checkout and snapshots them for the order.</summary>
    private async Task<CheckoutCustomerData> ResolveCustomerDataAsync(PlaceOnlineOrderCommand command, CancellationToken cancellationToken)
    {
        var request = command.Request;
        if (command.ShopCustomerId is not { } customerId)
        {
            return request.ShippingAddressId is not null || request.BillingAddressId is not null || request.RequestInvoice
                ? new CheckoutCustomerData(StoreResult<OrderConfirmationDto>.Invalid("Sign in to use saved addresses and invoice data."))
                : new CheckoutCustomerData(null);
        }

        var customer = await ShopCustomerRules.LoadAsync(db, customerId, track: false, cancellationToken);
        if (customer is null)
        {
            return new CheckoutCustomerData(StoreResult<OrderConfirmationDto>.Unauthorized());
        }

        ShopCustomerAddress? shipping = null;
        if (request.ShippingAddressId is { } shippingId)
        {
            shipping = customer.Addresses.FirstOrDefault(a => a.Id == shippingId && a.Kind == ShopAddressKind.Shipping);
            if (shipping is null)
            {
                return new CheckoutCustomerData(StoreResult<OrderConfirmationDto>.Invalid("The shipping address was not found."));
            }
        }

        ShopCustomerAddress? billing = null;
        if (request.BillingAddressId is { } billingId)
        {
            billing = customer.Addresses.FirstOrDefault(a => a.Id == billingId && a.Kind == ShopAddressKind.Billing);
            if (billing is null)
            {
                return new CheckoutCustomerData(StoreResult<OrderConfirmationDto>.Invalid("The invoice address was not found."));
            }
        }

        var tax = request.RequestInvoice ? customer.TaxProfile : null;
        if (request.RequestInvoice && (tax is null || billing is null))
        {
            return new CheckoutCustomerData(StoreResult<OrderConfirmationDto>.Invalid("Add your tax data and pick an invoice address to request an invoice."));
        }

        return new CheckoutCustomerData(
            null,
            customer.Id,
            shipping is null ? null : ShopCustomerRules.FormatAddress(shipping),
            tax?.LegalName,
            tax?.TaxId,
            billing is null ? null : ShopCustomerRules.FormatAddress(billing));
    }
}

public sealed class GetPublicOrderQueryHandler(OpplatDbContext db, StoreAccess access, IStoreTrafficMeter meter)
    : IRequestHandler<GetPublicOrderQuery, StoreResult<OrderConfirmationDto>>
{
    public async Task<StoreResult<OrderConfirmationDto>> Handle(GetPublicOrderQuery request, CancellationToken cancellationToken)
    {
        if (access.TenantIdentifier is not { } tenant)
        {
            return StoreResult<OrderConfirmationDto>.NotFound("Store not found.");
        }

        var decision = await meter.CheckAccessAsync(tenant, cancellationToken);
        if (!decision.Allowed)
        {
            return PublicStoreGate.Refuse<OrderConfirmationDto>(decision);
        }

        var order = await db.OnlineOrders.AsNoTracking().FirstOrDefaultAsync(o => o.PublicToken == request.Token, cancellationToken);
        if (order is null)
        {
            return StoreResult<OrderConfirmationDto>.NotFound("Order not found.");
        }

        var settings = await db.StoreSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var instructions = order.PaymentMethod switch
        {
            OnlinePaymentMethod.PayOnPickup => settings?.PickupInstructions,
            OnlinePaymentMethod.BankTransfer => settings?.BankTransferInstructions,
            _ => null
        };
        var status = order.Status == OnlineOrderStatus.PendingPayment && order.ReservedUntil <= DateTime.UtcNow
            ? OnlineOrderStatus.Expired.ToString()
            : order.Status.ToString();
        return StoreResult<OrderConfirmationDto>.Ok(PlaceOnlineOrderCommandHandler.ToConfirmation(order, instructions) with { Status = status });
    }
}
