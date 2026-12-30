using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Opplat.Api.Store.Auth;

public static class ShopTokenKeys
{
    public const string Scheme = "ShopCustomer";
    public const string Policy = "ShopCustomer";
    public const string TenantClaim = "shop_tenant";
    public const string Audience = "opplat-storefront";
    public const int MinSecretLength = 32;

    /// <summary>
    /// Signing key of one tenant, derived from the platform secret. A token signed for tenant A can never validate
    /// for tenant B, even before the tenant claim is compared with the tenant resolved for the request.
    /// </summary>
    public static SymmetricSecurityKey For(string secret, string tenantIdentifier)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length < MinSecretLength)
        {
            throw new InvalidOperationException($"ShopAuth:SigningSecret must be configured with at least {MinSecretLength} characters.");
        }

        var tenant = tenantIdentifier.Trim().ToLowerInvariant();
        var key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("opplat-shop-customer:" + tenant));
        return new SymmetricSecurityKey(key) { KeyId = tenant };
    }
}
