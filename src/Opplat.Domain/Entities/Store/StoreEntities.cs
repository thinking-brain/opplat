namespace Opplat.Domain.Entities.Store;

public enum OnlineOrderStatus
{
    /// <summary>Stock is reserved until <see cref="OnlineOrder.ReservedUntil"/>, waiting for payment.</summary>
    PendingPayment,
    Confirmed,
    Fulfilled,
    Cancelled,
    Expired
}

public enum OnlinePaymentMethod
{
    PayOnPickup,
    BankTransfer,
    Card
}

/// <summary>How a store takes card payments. Each tenant uses its own merchant account.</summary>
public enum StoreCardProvider
{
    None,
    Redsys,
    /// <summary>Simulated payment page for development and demos; only honoured when the platform allows it.</summary>
    Test
}

public enum StockReservationStatus
{
    Active,
    Consumed,
    Released
}

/// <summary>Single row of per-tenant store configuration.</summary>
public sealed class StoreSettings : BaseEntity
{
    public string StoreName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? ContactEmail { get; set; }

    public string? ContactPhone { get; set; }

    public string? PickupInstructions { get; set; }

    public string? BankTransferInstructions { get; set; }

    public string Currency { get; set; } = "EUR";

    /// <summary>Warehouse whose stock is sold online; null means stock of every warehouse is summed.</summary>
    public Guid? StorageId { get; set; }

    /// <summary>Hours a bank-transfer order keeps its stock reserved.</summary>
    public int ReservationHours { get; set; } = 48;

    /// <summary>Open for business; unpublished stores show a maintenance page.</summary>
    public bool IsOpen { get; set; }

    public StoreCardProvider CardProvider { get; set; } = StoreCardProvider.None;

    public string? RedsysMerchantCode { get; set; }

    public string? RedsysTerminal { get; set; }

    /// <summary>The merchant's Redsys secret key, encrypted with the platform key ring; never returned by the API.</summary>
    public string? RedsysSecretProtected { get; set; }

    /// <summary>Use the live Redsys endpoints instead of the sandbox.</summary>
    public bool RedsysProduction { get; set; }
}

/// <summary>A sellable product the tenant chose to publish in the store.</summary>
public sealed class StoreProduct : BaseEntity
{
    public Guid ProductForSaleId { get; set; }

    public string? Title { get; set; }

    public string? PublicDescription { get; set; }

    public bool IsPublished { get; set; }

    public int SortOrder { get; set; }

    public int? MaxPerOrder { get; set; }

    public ICollection<StoreProductImage> Images { get; set; } = [];
}

public sealed class StoreProductImage : BaseEntity
{
    public Guid StoreProductId { get; set; }

    public string StorageKey { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string? AltText { get; set; }

    public int SortOrder { get; set; }

    public StoreProduct? StoreProduct { get; set; }
}

public sealed class OnlineOrder : BaseEntity
{
    public long Number { get; set; }

    public string PublicToken { get; set; } = string.Empty;

    public OnlineOrderStatus Status { get; set; }

    public OnlinePaymentMethod PaymentMethod { get; set; }

    public string CustomerName { get; set; } = string.Empty;

    public string CustomerEmail { get; set; } = string.Empty;

    public string? CustomerPhone { get; set; }

    public string? Notes { get; set; }

    /// <summary>Set when a signed-in shopper placed the order; cleared if the shopper deletes the account.</summary>
    public Guid? ShopCustomerId { get; set; }

    /// <summary>Address, invoice and tax data as they were at checkout; later edits to the saved data do not alter them.</summary>
    public string? ShippingAddress { get; set; }

    public string? BillingName { get; set; }

    public string? BillingTaxId { get; set; }

    public string? BillingAddress { get; set; }

    /// <summary>Order id sent to the card gateway (Redsys Ds_Order); changes on every payment attempt.</summary>
    public string? PaymentReference { get; set; }

    public int PaymentAttempts { get; set; }

    /// <summary>Gateway response code of the last notification; null until the gateway answers.</summary>
    public string? PaymentResponseCode { get; set; }

    public DateTime? PaidAt { get; set; }

    /// <summary>The shopper asked to keep the card for next time (tokenised by the gateway during this payment).</summary>
    public bool SaveCardOnPayment { get; set; }

    public decimal TotalAmount { get; set; }

    public string Currency { get; set; } = "EUR";

    public DateTime? ReservedUntil { get; set; }

    public ICollection<OnlineOrderLine> Lines { get; set; } = [];

    public ICollection<StockReservation> Reservations { get; set; } = [];
}

public sealed class OnlineOrderLine : BaseEntity
{
    public Guid OnlineOrderId { get; set; }

    public Guid ProductForSaleId { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public decimal UnitPrice { get; set; }

    public decimal TaxRate { get; set; }

    public int Quantity { get; set; }

    public OnlineOrder? Order { get; set; }
}

/// <summary>Stock held for a pending order so it is not sold twice.</summary>
public sealed class StockReservation : BaseEntity
{
    public Guid OnlineOrderId { get; set; }

    public Guid InventoryProductId { get; set; }

    public decimal Quantity { get; set; }

    public DateTime ExpiresAt { get; set; }

    public StockReservationStatus Status { get; set; }

    public OnlineOrder? Order { get; set; }
}
