using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Opplat.Application.Abstractions.Options;
using Opplat.Application.Abstractions.Services;
using Opplat.Infrastructure.Services.Store;

namespace Opplat.Infrastructure.DependencyInjection;

public static class OnlineStoreInfrastructureExtensions
{
    /// <summary>Registers add-on billing, store traffic metering and the store provider abstractions.</summary>
    public static IServiceCollection AddOnlineStoreInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<OnlineStoreOptions>(configuration.GetSection(OnlineStoreOptions.SectionName));

        services.AddScoped<IAddOnEntitlementService, AddOnEntitlementService>();
        services.AddScoped<IAddOnChargeLedger, AddOnChargeLedger>();
        services.AddScoped<IAddOnChargeCollector, AddOnChargeCollector>();
        services.AddScoped<IDomainRegistrarService, MockDomainRegistrarService>();
        services.AddScoped<IDomainOwnershipVerifier, DnsDomainOwnershipVerifier>();
        services.AddSingleton<IStoreImageStorage, LocalStoreImageStorage>();
        services.AddSingleton<IStoreTrafficMeter, StoreTrafficMeter>();

        services.AddHostedService<AddOnBillingWorker>();
        services.AddHostedService<StoreTrafficFlushWorker>();
        return services;
    }
}
