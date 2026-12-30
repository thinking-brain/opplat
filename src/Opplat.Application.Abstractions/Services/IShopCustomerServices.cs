namespace Opplat.Application.Abstractions.Services;

/// <summary>A social provider shoppers can use; the storefront needs the client id to start the sign-in.</summary>
public sealed record ShopSocialProvider(string Name, string ClientId);

/// <summary>Verified identity extracted from a provider's ID token.</summary>
public sealed record ShopSocialIdentity(
    string Provider,
    string Subject,
    string? Email,
    bool EmailVerified,
    string? Name,
    string? PictureUrl);

public sealed record ShopSocialValidation(ShopSocialIdentity? Identity, string? Error)
{
    public static ShopSocialValidation Success(ShopSocialIdentity identity) => new(identity, null);

    public static ShopSocialValidation Failure(string error) => new(null, error);
}

public interface IShopSocialIdentityValidator
{
    IReadOnlyList<ShopSocialProvider> GetProviders();

    /// <summary>Validates signature, issuer, audience, lifetime and (when present) nonce of a provider ID token.</summary>
    Task<ShopSocialValidation> ValidateAsync(string provider, string idToken, string? nonce, CancellationToken cancellationToken = default);
}

public sealed record ShopAccessToken(string Token, DateTime ExpiresAt);

public interface IShopCustomerTokenService
{
    /// <summary>Issues a token that is only valid for <paramref name="tenantIdentifier"/>.</summary>
    ShopAccessToken Issue(string tenantIdentifier, Guid customerId, string email, string? displayName);
}

/// <summary>Encrypts merchant secrets stored in the tenant database.</summary>
public interface IStoreSecretProtector
{
    string Protect(string plainText);

    /// <summary>Returns null when the value cannot be decrypted (for example after a key-ring change).</summary>
    string? Unprotect(string protectedText);
}

/// <summary>Checks that a storefront URL really belongs to the tenant, so payment results cannot redirect elsewhere.</summary>
public interface IStoreReturnUrlValidator
{
    Task<bool> IsAllowedAsync(Uri returnBase, string tenantIdentifier, CancellationToken cancellationToken = default);
}
