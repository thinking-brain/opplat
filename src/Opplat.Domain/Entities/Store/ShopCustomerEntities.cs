namespace Opplat.Domain.Entities.Store;

public enum ShopAddressKind
{
    Shipping,
    Billing
}

/// <summary>
/// A shopper of one tenant's online store. Lives in the tenant's own database and is unrelated to Opplat users
/// (who are managed by the identity provider), so the same person has an independent account in every store.
/// </summary>
public sealed class ShopCustomer : BaseEntity
{
    /// <summary>Lower-cased; unique inside the tenant database.</summary>
    public string Email { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string? Phone { get; set; }

    public string? PictureUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime? LastLoginAt { get; set; }

    public ICollection<ShopCustomerIdentity> Identities { get; set; } = [];

    public ICollection<ShopCustomerAddress> Addresses { get; set; } = [];

    public ICollection<ShopCustomerPaymentMethod> PaymentMethods { get; set; } = [];

    public ShopCustomerTaxProfile? TaxProfile { get; set; }
}

/// <summary>A social login (provider + subject) linked to a shop customer.</summary>
public sealed class ShopCustomerIdentity : BaseEntity
{
    public Guid ShopCustomerId { get; set; }

    /// <summary>Lower-cased provider name, e.g. "google".</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Stable user id issued by the provider (the "sub" claim).</summary>
    public string Subject { get; set; } = string.Empty;

    public string? Email { get; set; }

    public ShopCustomer? ShopCustomer { get; set; }
}

/// <summary>Invoicing data of a customer; at most one per customer.</summary>
public sealed class ShopCustomerTaxProfile : BaseEntity
{
    public Guid ShopCustomerId { get; set; }

    public string LegalName { get; set; } = string.Empty;

    /// <summary>Normalised tax number (NIF/CIF/VAT id): upper case, no separators.</summary>
    public string TaxId { get; set; } = string.Empty;

    public string CountryCode { get; set; } = string.Empty;

    public bool IsBusiness { get; set; }

    public ShopCustomer? ShopCustomer { get; set; }
}

/// <summary>Saved shipping or invoice (billing) address.</summary>
public sealed class ShopCustomerAddress : BaseEntity
{
    public Guid ShopCustomerId { get; set; }

    public ShopAddressKind Kind { get; set; }

    public string? Label { get; set; }

    public string RecipientName { get; set; } = string.Empty;

    public string? Company { get; set; }

    public string Line1 { get; set; } = string.Empty;

    public string? Line2 { get; set; }

    public string PostalCode { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public string? Region { get; set; }

    public string CountryCode { get; set; } = string.Empty;

    public string? Phone { get; set; }

    /// <summary>Default of its <see cref="Kind"/>; at most one per customer and kind.</summary>
    public bool IsDefault { get; set; }

    public ShopCustomer? ShopCustomer { get; set; }
}

/// <summary>
/// Reference to a card tokenised by the payment gateway. The card number and CVC are never stored,
/// only the gateway's opaque token and the display data (brand, last four digits, expiry).
/// </summary>
public sealed class ShopCustomerPaymentMethod : BaseEntity
{
    public Guid ShopCustomerId { get; set; }

    public string Provider { get; set; } = string.Empty;

    public string ProviderToken { get; set; } = string.Empty;

    public string? Brand { get; set; }

    public string Last4 { get; set; } = string.Empty;

    public int ExpMonth { get; set; }

    public int ExpYear { get; set; }

    public string? HolderName { get; set; }

    public bool IsDefault { get; set; }

    public ShopCustomer? ShopCustomer { get; set; }
}
