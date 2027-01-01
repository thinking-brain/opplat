using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Application.Abstractions.Messaging;
using Opplat.Application.Features.Invoicing.Common;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Features.Invoicing.Verifactu;

public sealed record VerifactuCertificateDto(string Subject, string Thumbprint, DateTime ExpiresAtUtc);

public sealed record VerifactuStatusDto(
    VerifactuSystemInfo System,
    VerifactuCertificateDto? Certificate,
    int PendingCount,
    int RejectedCount);

public sealed record GetVerifactuStatusQuery : IQuery<VerifactuStatusDto>;

public sealed class GetVerifactuStatusQueryHandler(OpplatDbContext dbContext, IVerifactuSystemInfoProvider systemInfo)
    : IQueryHandler<GetVerifactuStatusQuery, VerifactuStatusDto>
{
    public async Task<VerifactuStatusDto> Handle(GetVerifactuStatusQuery request, CancellationToken cancellationToken)
    {
        var channel = await dbContext.VerifactuChannels.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var certificate = channel?.ProtectedCertificate is null
            ? null
            : new VerifactuCertificateDto(
                channel.CertificateSubject!,
                channel.CertificateThumbprint!,
                channel.CertificateExpiresAtUtc!.Value);

        return new VerifactuStatusDto(
            await systemInfo.GetAsync(cancellationToken),
            certificate,
            await dbContext.InvoiceFiscalRecords.CountAsync(
                r => r.SubmissionStatus == FiscalSubmissionStatus.Pending, cancellationToken),
            await dbContext.InvoiceFiscalRecords.CountAsync(
                r => r.SubmissionStatus == FiscalSubmissionStatus.Rejected, cancellationToken));
    }
}

public sealed record UploadVerifactuCertificateCommand(byte[] Content, string Password) : ICommand<InvoiceCommandResult>
{
    public const int MaxBytes = 64 * 1024;

    public const string SizeMessage = "The certificate file must be between 1 byte and 64 KB.";
}

public sealed class UploadVerifactuCertificateCommandHandler(
    OpplatDbContext dbContext,
    IVerifactuCertificateVault vault)
    : ICommandHandler<UploadVerifactuCertificateCommand, InvoiceCommandResult>
{
    public async Task<InvoiceCommandResult> Handle(UploadVerifactuCertificateCommand request, CancellationToken cancellationToken)
    {
        if (request.Content.Length is 0 or > UploadVerifactuCertificateCommand.MaxBytes)
        {
            return InvoiceCommandResult.From(false, UploadVerifactuCertificateCommand.SizeMessage);
        }

        var result = vault.Seal(request.Content, request.Password);
        if (result.Certificate is not { } sealedCertificate)
        {
            return InvoiceCommandResult.From(false, result.Error ?? "The certificate is not valid.");
        }

        var channel = await dbContext.VerifactuChannels.FirstOrDefaultAsync(cancellationToken);
        if (channel is null)
        {
            channel = new VerifactuChannel();
            dbContext.VerifactuChannels.Add(channel);
        }

        channel.ProtectedCertificate = sealedCertificate.ProtectedPayload;
        channel.CertificateSubject = sealedCertificate.Subject;
        channel.CertificateThumbprint = sealedCertificate.Thumbprint;
        channel.CertificateExpiresAtUtc = sealedCertificate.ExpiresAtUtc;

        // Records that were backing off (e.g. because of the old certificate) are retried right away.
        var waiting = await dbContext.InvoiceFiscalRecords
            .Where(r => r.SubmissionStatus == FiscalSubmissionStatus.Pending && r.NextRetryAtUtc != null)
            .ToListAsync(cancellationToken);
        waiting.ForEach(r => r.NextRetryAtUtc = null);

        await dbContext.SaveChangesAsync(cancellationToken);
        return InvoiceCommandResult.From(true, "Certificate saved.");
    }
}

public sealed record DeleteVerifactuCertificateCommand : ICommand<InvoiceCommandResult>;

public sealed class DeleteVerifactuCertificateCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<DeleteVerifactuCertificateCommand, InvoiceCommandResult>
{
    public async Task<InvoiceCommandResult> Handle(DeleteVerifactuCertificateCommand request, CancellationToken cancellationToken)
    {
        // The row stays: its id is the default installation number reported to AEAT.
        var channel = await dbContext.VerifactuChannels.FirstOrDefaultAsync(cancellationToken);
        if (channel?.ProtectedCertificate is null)
        {
            return InvoiceCommandResult.From(false, "There is no certificate to remove.");
        }

        channel.ProtectedCertificate = null;
        channel.CertificateSubject = null;
        channel.CertificateThumbprint = null;
        channel.CertificateExpiresAtUtc = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        return InvoiceCommandResult.From(true, "Certificate removed. Records stay pending until a new one is uploaded.");
    }
}

public sealed record ResubmitFiscalRecordCommand(string InvoiceId) : ICommand<InvoiceCommandResult>;

public sealed class ResubmitFiscalRecordCommandHandler(OpplatDbContext dbContext)
    : ICommandHandler<ResubmitFiscalRecordCommand, InvoiceCommandResult>
{
    public async Task<InvoiceCommandResult> Handle(ResubmitFiscalRecordCommand request, CancellationToken cancellationToken)
    {
        var invoiceId = Guid.Parse(request.InvoiceId);
        var record = await dbContext.InvoiceFiscalRecords
            .FirstOrDefaultAsync(r => r.InvoiceId == invoiceId, cancellationToken);
        if (record is null)
        {
            return InvoiceCommandResult.From(false, "Entity not found.");
        }

        if (record.SubmissionMode != FiscalSubmissionMode.Verifactu
            || record.SubmissionStatus is not (FiscalSubmissionStatus.Pending or FiscalSubmissionStatus.Rejected))
        {
            return InvoiceCommandResult.From(false, "Only pending or rejected records can be sent again.");
        }

        record.ResubmittedAfterRejection |=
            record.SubmissionStatus == FiscalSubmissionStatus.Rejected && record.AeatErrorCode is not null;
        record.SubmissionStatus = FiscalSubmissionStatus.Pending;
        record.RetryCount = 0;
        record.NextRetryAtUtc = null;
        record.LastErrorMessage = null;
        await dbContext.SaveChangesAsync(cancellationToken);

        return InvoiceCommandResult.From(true, "The record is queued and will be sent to AEAT.");
    }
}
