using Finbuckle.MultiTenant.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Application.Features.Admin.AddOns;

namespace Opplat.Api.Store.Payments;

/// <summary>Encrypts merchant secrets with the ASP.NET Data Protection key ring (persist and share the ring in production).</summary>
public sealed class StoreSecretProtector(IDataProtectionProvider provider) : IStoreSecretProtector
{
    private readonly IDataProtector _protector = provider.CreateProtector("Opplat.Store.MerchantSecrets.v1");

    public string Protect(string plainText) => _protector.Protect(plainText);

    public string? Unprotect(string protectedText)
    {
        try
        {
            return _protector.Unprotect(protectedText);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>Only storefronts that resolve to the tenant (or localhost in development) may receive the shopper after paying.</summary>
public sealed class StoreReturnUrlValidator(IMediator mediator, IOptions<StorePaymentOptions> options) : IStoreReturnUrlValidator
{
    public async Task<bool> IsAllowedAsync(Uri returnBase, string tenantIdentifier, CancellationToken cancellationToken = default)
    {
        if (options.Value.AllowLocalReturnUrls && returnBase.IsLoopback)
        {
            return true;
        }

        var resolved = await mediator.Send(new ResolveStoreHostQuery(returnBase.Host), cancellationToken);
        return resolved is not null && string.Equals(resolved.TenantIdentifier, tenantIdentifier, StringComparison.OrdinalIgnoreCase);
    }
}

public static class StorePaymentsExtensions
{
    public static IServiceCollection AddStorePayments(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<StorePaymentOptions>(configuration.GetSection(StorePaymentOptions.SectionName));
        services.AddDataProtection().SetApplicationName("opplat");
        services.TryAddSingleton<IStoreSecretProtector, StoreSecretProtector>();
        services.TryAddScoped<IStoreReturnUrlValidator, StoreReturnUrlValidator>();
        return services;
    }
}
