namespace Opplat.Application.Abstractions.Options;

/// <summary>
/// Sign-in of online-store shoppers. Shoppers are independent from Opplat users: they authenticate with a social
/// identity provider and then receive a short-lived storefront token that is only valid for one tenant.
/// </summary>
public sealed class ShopAuthOptions
{
    public const string SectionName = "ShopAuth";

    /// <summary>Platform secret (at least 32 characters). A different signing key is derived from it for every tenant.</summary>
    public string SigningSecret { get; set; } = string.Empty;

    public string Issuer { get; set; } = "opplat-storefront";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromHours(8);

    /// <summary>
    /// Adds a "dev" provider that signs in any email without a password. It only works in the Development
    /// environment, whatever this value says.
    /// </summary>
    public bool AllowDevSignIn { get; set; }

    /// <summary>Social providers keyed by name ("Google", "Microsoft", "Apple" or any OpenID Connect provider with an Authority).</summary>
    public Dictionary<string, ShopSocialProviderOptions> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ShopSocialProviderOptions
{
    /// <summary>OAuth client id; it is the audience the provider puts in the ID token. The provider is disabled while empty.</summary>
    public string? ClientId { get; set; }

    /// <summary>OpenID Connect authority. Defaults are built in for Google, Microsoft and Apple.</summary>
    public string? Authority { get; set; }

    /// <summary>
    /// Whether the email of the ID token is verified by the provider, so it may be used to link the login to an existing
    /// customer. Defaults to true for Google and Apple and false otherwise.
    /// </summary>
    public bool? TrustEmail { get; set; }
}
