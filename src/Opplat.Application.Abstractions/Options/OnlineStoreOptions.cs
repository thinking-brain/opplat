namespace Opplat.Application.Abstractions.Options;

/// <summary>Business rules and pricing knobs of the online-store add-on (see docs/ONLINE-STORE-PLAN-CHARGES.md).</summary>
public sealed class OnlineStoreOptions
{
    public const string SectionName = "OnlineStore";

    /// <summary>Parent domain for free store subdomains, e.g. "shop.opplat.com".</summary>
    public string SubdomainRoot { get; set; } = "shop.opplat.local";

    /// <summary>Host that client domains must resolve to (CNAME/A) to be verified.</summary>
    public string StorefrontTargetHost { get; set; } = "stores.opplat.local";

    /// <summary>Skips the DNS lookup; for local development only.</summary>
    public bool SkipDomainVerification { get; set; }

    /// <summary>Monthly fee for serving the store on a custom domain (owned or purchased).</summary>
    public decimal CustomDomainMonthlyFee { get; set; } = 5m;

    /// <summary>Percentage added on top of the registrar's yearly price when Opplat buys the domain.</summary>
    public decimal DomainMarkupPercent { get; set; } = 20m;

    /// <summary>Flat handling fee added to each domain registration or renewal.</summary>
    public decimal DomainHandlingFee { get; set; } = 2m;

    /// <summary>Consecutive failed collections before the store is suspended.</summary>
    public int MaxChargeRetries { get; set; } = 3;

    public int MaxImagesPerProduct { get; set; } = 6;

    public long MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Folder used by the local image storage (development).</summary>
    public string LocalImageRoot { get; set; } = "store-images";

    public TimeSpan BillingInterval { get; set; } = TimeSpan.FromHours(1);

    public TimeSpan TrafficFlushInterval { get; set; } = TimeSpan.FromSeconds(30);
}
