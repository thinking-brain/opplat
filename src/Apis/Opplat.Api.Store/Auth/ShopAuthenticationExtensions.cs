using Finbuckle.MultiTenant.Abstractions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Domain.Models;

namespace Opplat.Api.Store.Auth;

public static class ShopAuthenticationExtensions
{
    /// <summary>
    /// Registers storefront shopper authentication: social ID-token exchange plus a dedicated bearer scheme
    /// that is independent from the Opplat (back-office) scheme and bound to the tenant of the request.
    /// </summary>
    public static IServiceCollection AddShopCustomerAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ShopAuthOptions>(configuration.GetSection(ShopAuthOptions.SectionName));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IShopCustomerTokenService, ShopCustomerTokenService>();
        services.AddSingleton<IShopSocialIdentityValidator, ShopSocialIdentityValidator>();

        services.AddAuthentication().AddJwtBearer(ShopTokenKeys.Scheme, _ => { });
        services.AddOptions<JwtBearerOptions>(ShopTokenKeys.Scheme).Configure<IOptions<ShopAuthOptions>>((options, shop) =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = shop.Value.Issuer,
                ValidateAudience = true,
                ValidAudience = ShopTokenKeys.Audience,
                ValidateLifetime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ClockSkew = TimeSpan.FromSeconds(30),
                NameClaimType = "name",
                // The key id is the tenant; a forged kid only selects a key the forger cannot sign with.
                IssuerSigningKeyResolver = (_, _, kid, _) =>
                    string.IsNullOrWhiteSpace(kid) ? [] : [ShopTokenKeys.For(shop.Value.SigningSecret, kid)]
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var tenant = context.HttpContext.RequestServices
                        .GetService<IMultiTenantContextAccessor<AppTenantInfo>>()?.MultiTenantContext?.TenantInfo?.Identifier;
                    var tokenTenant = context.Principal?.FindFirst(ShopTokenKeys.TenantClaim)?.Value;
                    if (tenant is null || !string.Equals(tenant, tokenTenant, StringComparison.OrdinalIgnoreCase))
                    {
                        context.Fail("The token is not valid for this store.");
                    }

                    return Task.CompletedTask;
                }
            };
        });

        services.AddAuthorizationBuilder().AddPolicy(ShopTokenKeys.Policy, policy =>
            policy.AddAuthenticationSchemes(ShopTokenKeys.Scheme).RequireAuthenticatedUser().RequireClaim(ShopTokenKeys.TenantClaim));
        return services;
    }
}
