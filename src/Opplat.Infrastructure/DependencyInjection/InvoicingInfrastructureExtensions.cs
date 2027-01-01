using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Infrastructure.Services.Invoicing;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;

namespace Opplat.Infrastructure.DependencyInjection;

public static class InvoicingInfrastructureExtensions
{
    public static IServiceCollection AddInvoicingInfrastructure(
        this IServiceCollection services,
        IConfiguration? configuration = null)
    {
        services.AddScoped<IInvoiceCounterService, InvoiceCounterService>();
        services.AddScoped<IInvoiceTypeResolver, DefaultInvoiceTypeResolver>();
        services.AddScoped<IInvoicePdfRenderer, InvoicePdfRenderer>();
        services.AddScoped<IInvoiceSigningService, XadesInvoiceSigningService>();

        // The fiscalization provider is picked per call from TenantFiscalSettings.InvoicingMode.
        services.AddScoped<NullInvoiceFiscalizationProvider>();
        services.AddScoped<VerifactuFiscalizationProvider>();
        services.AddScoped<IInvoiceFiscalizationProvider, ModeAwareInvoiceFiscalizationProvider>();

        services.AddSingleton<IVerifactuTransport, MutualTlsVerifactuTransport>();
        services.AddSingleton<IVerifactuCertificateVault, VerifactuCertificateVault>();
        services.AddScoped<IVerifactuSystemInfoProvider, VerifactuSystemInfoProvider>();
        services.AddScoped<VerifactuSubmissionClient>();
        services.AddScoped<VerifactuSubmissionService>();

        // The key ring protects stored certificates: losing it means tenants must upload them again.
        var dataProtection = services.AddDataProtection().SetApplicationName("opplat");
        if (configuration?["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
        {
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        if (configuration is not null)
        {
            services.Configure<XadesSigningOptions>(
                configuration.GetSection(XadesSigningOptions.SectionName));
            services.Configure<VerifactuWorkerOptions>(
                configuration.GetSection(VerifactuWorkerOptions.SectionName));
            services.Configure<VerifactuSubmissionOptions>(
                configuration.GetSection(VerifactuSubmissionOptions.SectionName));
        }
        else
        {
            services.Configure<XadesSigningOptions>(_ => { });
            services.Configure<VerifactuWorkerOptions>(_ => { });
            services.Configure<VerifactuSubmissionOptions>(_ => { });
        }

        services.AddHostedService<VerifactuSubmissionWorker>();

        return services;
    }
}