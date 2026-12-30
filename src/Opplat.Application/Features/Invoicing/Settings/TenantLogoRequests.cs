using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Features.Invoicing.Common;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Invoicing.Settings;

public sealed record TenantLogoFile(byte[] Content, string ContentType);

public static class TenantLogoQueries
{
    public const int MaxBytes = 1024 * 1024;

    public const string TooLargeMessage = "The logo must be 1 MB or smaller.";

    public static async Task<byte[]?> GetLogoContentAsync(
        this OpplatDbContext dbContext, TenantFiscalSettings? settings, CancellationToken cancellationToken)
        => settings?.LogoFileId is { } logoId
            ? await dbContext.TenantLogos
                .Where(logo => logo.Id == logoId)
                .Select(logo => logo.Content)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
}

public sealed record GetTenantLogoQuery() : IQuery<TenantLogoFile?>;

public sealed class GetTenantLogoQueryHandler(OpplatDbContext dbContext)
    : IQueryHandler<GetTenantLogoQuery, TenantLogoFile?>
{
    public async Task<TenantLogoFile?> Handle(GetTenantLogoQuery request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings?.LogoFileId is not { } logoId)
        {
            return null;
        }

        return await dbContext.TenantLogos
            .Where(logo => logo.Id == logoId)
            .Select(logo => new TenantLogoFile(logo.Content, logo.ContentType))
            .FirstOrDefaultAsync(cancellationToken);
    }
}

public sealed record UploadTenantLogoCommand(byte[] Content) : ICommand<InvoiceCommandResult>;

public sealed class UploadTenantLogoCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<UploadTenantLogoCommand, InvoiceCommandResult>
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    public async Task<InvoiceCommandResult> Handle(UploadTenantLogoCommand request, CancellationToken cancellationToken)
    {
        if (request.Content.Length > TenantLogoQueries.MaxBytes)
        {
            return InvoiceCommandResult.From(false, TenantLogoQueries.TooLargeMessage);
        }

        // The type comes from the file itself; the one declared by the client is not trusted.
        var contentType = request.Content.AsSpan() switch
        {
            var bytes when bytes.StartsWith(PngSignature) => "image/png",
            var bytes when bytes.StartsWith(JpegSignature) => "image/jpeg",
            _ => null
        };
        if (contentType is null)
        {
            return InvoiceCommandResult.From(false, "The logo must be a PNG or JPEG image.");
        }

        var settings = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is null)
        {
            settings = TenantFiscalSettings.CreateEmpty();
            dbContext.TenantFiscalSettings.Add(settings);
        }

        dbContext.TenantLogos.RemoveRange(await dbContext.TenantLogos.ToListAsync(cancellationToken));
        var logo = new TenantLogo { Id = Guid.NewGuid(), Content = request.Content, ContentType = contentType };
        dbContext.TenantLogos.Add(logo);
        settings.LogoFileId = logo.Id;

        await dbContext.SaveChangesAsync(cancellationToken);
        return InvoiceCommandResult.From(true, "Logo saved.");
    }
}

public sealed record DeleteTenantLogoCommand() : ICommand<InvoiceCommandResult>;

public sealed class DeleteTenantLogoCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<DeleteTenantLogoCommand, InvoiceCommandResult>
{
    public async Task<InvoiceCommandResult> Handle(DeleteTenantLogoCommand request, CancellationToken cancellationToken)
    {
        var settings = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            settings.LogoFileId = null;
        }

        dbContext.TenantLogos.RemoveRange(await dbContext.TenantLogos.ToListAsync(cancellationToken));
        await dbContext.SaveChangesAsync(cancellationToken);
        return InvoiceCommandResult.From(true, "Logo removed.");
    }
}
