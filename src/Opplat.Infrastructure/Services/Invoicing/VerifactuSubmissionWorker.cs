using Finbuckle.MultiTenant.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Services;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;

namespace Opplat.Infrastructure.Services.Invoicing;

/// <summary>
/// Outbox loop: every tick runs <see cref="VerifactuSubmissionService"/> for each active tenant.
/// </summary>
public sealed class VerifactuSubmissionWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<VerifactuWorkerOptions> options,
    ILogger<VerifactuSubmissionWorker> logger)
    : BackgroundService
{
    private readonly VerifactuWorkerOptions _opts = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation(
            "VerifactuSubmissionWorker started (interval={Interval}, batch={Batch})",
            _opts.Interval, _opts.BatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessTenantsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in VerifactuSubmissionWorker tick");
            }

            await Task.Delay(_opts.Interval, stoppingToken);
        }

        logger.LogInformation("VerifactuSubmissionWorker stopped");
    }

    internal async Task ProcessTenantsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();

        // Without submission enabled there is nothing to do, so tenants are not touched at all.
        if (!scope.ServiceProvider.GetRequiredService<IOptions<VerifactuSubmissionOptions>>().Value.Enabled)
        {
            return;
        }

        var tenantStore = scope.ServiceProvider.GetService<IMultiTenantStore<AppTenantInfo>>();
        if (tenantStore is null)
        {
            await ProcessTenantAsync(null, cancellationToken);
            return;
        }

        var provisioningService = scope.ServiceProvider.GetService<TenantProvisioningService>();
        var tenants = (await tenantStore.GetAllAsync())
            .Where(tenant => tenant.IsActive)
            .ToList();

        foreach (var tenant in tenants)
        {
            try
            {
                if (provisioningService is not null)
                {
                    await provisioningService.ProvisionTenantAsync(tenant);
                }

                await ProcessTenantAsync(tenant, cancellationToken);
            }
            catch (PostgresException ex) when (ex.SqlState == "42P01")
            {
                logger.LogInformation(
                    ex,
                    "Invoicing tables of tenant {Tenant} are not available yet; skipping until the schema is initialized.",
                    tenant.Identifier);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Failed to process Verifactu outbox for tenant {Tenant}", tenant.Identifier);
            }
        }
    }

    private async Task ProcessTenantAsync(AppTenantInfo? tenantInfo, CancellationToken cancellationToken)
    {
        await using var tenantScope = scopeFactory.CreateAsyncScope();
        var tenantAccessor = tenantScope.ServiceProvider.GetService<IMultiTenantContextAccessor<AppTenantInfo>>();
        if (tenantInfo is not null && tenantAccessor is IMultiTenantContextSetter setter)
        {
            // Must be set before the DbContext is resolved: its connection depends on the tenant.
            setter.MultiTenantContext = new MultiTenantContext<AppTenantInfo>(tenantInfo);
        }

        await tenantScope.ServiceProvider
            .GetRequiredService<VerifactuSubmissionService>()
            .SubmitPendingAsync(cancellationToken);
    }
}
