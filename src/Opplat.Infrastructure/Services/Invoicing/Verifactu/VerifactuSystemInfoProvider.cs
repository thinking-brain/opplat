using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Infrastructure.Persistance.Data.Administration;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>
/// The producer comes from <c>VerifactuSubmission:Producer</c>, falling back to the platform fiscal data
/// entered in the admin portal.
/// </summary>
public sealed class VerifactuSystemInfoProvider(
    IOptions<VerifactuSubmissionOptions> options,
    AdminTenantCatalogDbContext? catalog = null) : IVerifactuSystemInfoProvider
{
    public const string SoftwareName = "Opplat";
    public const string SoftwareVersion = "1.0";

    public async Task<VerifactuSystemInfo> GetAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var name = settings.Producer.Name;
        var taxId = settings.Producer.TaxId;

        if ((string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(taxId)) && catalog is not null)
        {
            var platform = await catalog.PlatformFiscalSettings.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
            name = platform?.CompanyName;
            taxId = platform?.TaxId;
        }

        return new VerifactuSystemInfo(
            settings.Enabled,
            settings.Environment.ToString(),
            SoftwareName,
            SoftwareVersion,
            string.IsNullOrWhiteSpace(name) ? null : name,
            string.IsNullOrWhiteSpace(taxId) ? null : taxId);
    }
}
