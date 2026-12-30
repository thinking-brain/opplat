namespace Opplat.Application.Abstractions.Options;

/// <summary>Platform rules for card payments of online-store orders (merchant credentials are per tenant).</summary>
public sealed class StorePaymentOptions
{
    public const string SectionName = "StorePayments";

    /// <summary>Public base URL of the API that Redsys calls with the payment result, e.g. "https://api.opplat.com".</summary>
    public string NotificationBaseUrl { get; set; } = string.Empty;

    /// <summary>Lets stores use the simulated payment provider. Development and demos only.</summary>
    public bool AllowTestProvider { get; set; }

    /// <summary>Accepts localhost return URLs (the <c>/shop/&lt;tenant&gt;</c> development fallback).</summary>
    public bool AllowLocalReturnUrls { get; set; }
}
