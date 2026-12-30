using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;

namespace Opplat.Api.Store.Auth;

public sealed class ShopCustomerTokenService(IOptions<ShopAuthOptions> options, TimeProvider clock) : IShopCustomerTokenService
{
    private readonly JsonWebTokenHandler _handler = new();

    public ShopAccessToken Issue(string tenantIdentifier, Guid customerId, string email, string? displayName)
    {
        var settings = options.Value;
        var key = ShopTokenKeys.For(settings.SigningSecret, tenantIdentifier);
        var now = clock.GetUtcNow().UtcDateTime;
        var expires = now.Add(settings.AccessTokenLifetime);

        var claims = new Dictionary<string, object>
        {
            ["sub"] = customerId.ToString(),
            ["email"] = email,
            [ShopTokenKeys.TenantClaim] = tenantIdentifier.Trim().ToLowerInvariant()
        };
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            claims["name"] = displayName;
        }

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = ShopTokenKeys.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            Claims = claims,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
        return new ShopAccessToken(token, expires);
    }
}
