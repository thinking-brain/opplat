using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>
/// Sends the pending fiscal records of the current tenant to AEAT as one message, in chain order,
/// respecting the wait AEAT requests. Records are only rejected when AEAT (or the schema) refuses them;
/// communication failures are retried for as long as it takes, as the regulation requires.
/// </summary>
public sealed class VerifactuSubmissionService(
    OpplatDbContext dbContext,
    VerifactuSubmissionClient client,
    IVerifactuCertificateVault vault,
    IVerifactuSystemInfoProvider systemInfo,
    IOptions<VerifactuSubmissionOptions> submissionOptions,
    IOptions<VerifactuWorkerOptions> workerOptions,
    ILogger<VerifactuSubmissionService> logger)
{
    /// <summary>AEAT's limit per message; a full batch may be sent without waiting.</summary>
    public const int MaxRecordsPerMessage = 1000;

    private static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(60);

    /// <summary>AEAT expects a retry at least every hour after a communication failure.</summary>
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromHours(1);

    public async Task SubmitPendingAsync(CancellationToken cancellationToken = default)
    {
        if (!submissionOptions.Value.Enabled)
        {
            return;
        }

        var isPostgres = dbContext.Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true;
        await using var transaction = isPostgres
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        // One sender per tenant schema, so replicas never send the same records or break the chain order.
        if (isPostgres && !await dbContext.Database
                .SqlQueryRaw<bool>("SELECT pg_try_advisory_xact_lock(hashtext('verifactu-submit:' || current_schema())) AS \"Value\"")
                .SingleAsync(cancellationToken))
        {
            return;
        }

        await SubmitLockedAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    private async Task SubmitLockedAsync(CancellationToken cancellationToken)
    {
        var channel = await dbContext.VerifactuChannels.FirstOrDefaultAsync(cancellationToken);
        if (channel?.ProtectedCertificate is null)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var batchSize = Math.Clamp(workerOptions.Value.BatchSize, 1, MaxRecordsPerMessage);
        var pending = await dbContext.InvoiceFiscalRecords
            .Where(r => r.SubmissionMode == FiscalSubmissionMode.Verifactu
                && r.SubmissionStatus == FiscalSubmissionStatus.Pending)
            .OrderBy(r => r.ChainSequence)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

        // While the oldest record is backing off, newer ones wait behind it to keep the chain order.
        if (pending.Count == 0
            || pending[0].NextRetryAtUtc > now
            || (channel.NextSubmissionAtUtc > now && pending.Count < MaxRecordsPerMessage))
        {
            return;
        }

        using var certificate = vault.Open(channel.ProtectedCertificate);
        var info = await systemInfo.GetAsync(cancellationToken);
        var settings = await dbContext.TenantFiscalSettings.FirstOrDefaultAsync(cancellationToken);
        var problem = certificate is null ? "The stored certificate cannot be decrypted. Upload it again."
            : certificate.NotAfter.ToUniversalTime() <= now ? "The certificate has expired. Upload a new one."
            : info.ProducerName is null || info.ProducerTaxId is null ? "The software producer's name and NIF are not configured."
            : settings is null ? "The business profile is missing."
            : null;
        if (problem is not null)
        {
            ScheduleRetry(pending, problem, now);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var issuer = new VerifactuIssuer(settings!.LegalName, pending[0].IssuerTaxId);
        var sent = new List<(InvoiceFiscalRecord Record, string InvoiceNumber)>();
        var elements = new List<System.Xml.Linq.XElement>();

        foreach (var record in pending.TakeWhile(r => r.IssuerTaxId == issuer.TaxId))
        {
            try
            {
                var source = await LoadSourceAsync(record, cancellationToken);
                var software = new VerifactuSoftware(
                    info.ProducerName!,
                    info.ProducerTaxId!,
                    info.SoftwareName,
                    submissionOptions.Value.SystemId,
                    record.SoftwareVersion,
                    string.IsNullOrWhiteSpace(record.SoftwareLicenseId) ? channel.Id.ToString("N") : record.SoftwareLicenseId);
                var element = VerifactuXmlBuilder.BuildRecord(source, issuer, software, settings.VatRegime);

                var errors = VerifactuSchema.Validate(VerifactuXmlBuilder.BuildMessage(issuer, [element]));
                if (errors.Count > 0)
                {
                    throw new VerifactuRecordException($"The record does not match the AEAT schema: {errors[0]}");
                }

                // BuildMessage attached the element to its own document; the constructor below clones it.
                elements.Add(element);
                sent.Add((record, source.Invoice.FullNumber.Trim()));
            }
            catch (VerifactuRecordException ex)
            {
                record.SubmissionStatus = FiscalSubmissionStatus.Rejected;
                record.LastErrorMessage = ex.Message;
                record.AeatErrorCode = null;
                logger.LogWarning("Fiscal record {Id} cannot be sent: {Error}", record.Id, ex.Message);
            }
        }

        if (sent.Count > 0)
        {
            var message = VerifactuXmlBuilder.BuildMessage(issuer, elements, delayed: sent.Any(s => s.Record.RetryCount > 0));
            await SendAsync(channel, sent, message, certificate!, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private async Task SendAsync(
        VerifactuChannel channel,
        List<(InvoiceFiscalRecord Record, string InvoiceNumber)> sent,
        System.Xml.Linq.XElement message,
        System.Security.Cryptography.X509Certificates.X509Certificate2 certificate,
        CancellationToken cancellationToken)
    {
        VerifactuResponse response;
        try
        {
            response = await client.SubmitAsync(message, certificate, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Verifactu submission of {Count} record(s) failed", sent.Count);
            ScheduleRetry(sent.Select(s => s.Record), ex.Message, DateTime.UtcNow);
            return;
        }

        var now = DateTime.UtcNow;
        channel.NextSubmissionAtUtc = now + (response.Wait ?? DefaultWait);

        foreach (var (record, invoiceNumber) in sent)
        {
            var reference = record.Id.ToString("N");
            var line = response.Lines.FirstOrDefault(l => l.ExternalReference == reference)
                ?? response.Lines.FirstOrDefault(l => l.ExternalReference is null && l.InvoiceNumber == invoiceNumber);
            if (line is null)
            {
                ScheduleRetry([record], "AEAT did not return a result for this record.", now);
                continue;
            }

            record.SubmissionStatus = line.Status switch
            {
                VerifactuLineStatus.Accepted => FiscalSubmissionStatus.Accepted,
                VerifactuLineStatus.AcceptedWithErrors => FiscalSubmissionStatus.AcceptedWithErrors,
                _ => FiscalSubmissionStatus.Rejected
            };
            record.AeatCsv = line.Status == VerifactuLineStatus.Rejected ? null : response.Csv;
            record.AeatSubmittedAtUtc = now;
            record.AeatResponseRaw = line.RawXml;
            record.AeatErrorCode = line.Status == VerifactuLineStatus.Accepted ? null : line.ErrorCode;
            record.LastErrorMessage = line.Status == VerifactuLineStatus.Accepted ? null : line.ErrorDescription;
            record.NextRetryAtUtc = null;
        }

        logger.LogInformation(
            "Verifactu submission of {Count} record(s) processed, CSV {Csv}", sent.Count, response.Csv);
    }

    private async Task<VerifactuRecordSource> LoadSourceAsync(InvoiceFiscalRecord record, CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .Include(i => i.Lines)
            .Include(i => i.TaxBreakdowns)
            .FirstOrDefaultAsync(i => i.Id == record.InvoiceId, cancellationToken)
            ?? throw new VerifactuRecordException("The invoice of this record was not found.");

        if (record.PreviousRecordHash is null)
        {
            return new VerifactuRecordSource(record, invoice);
        }

        var previous = await dbContext.InvoiceFiscalRecords
            .Include(r => r.Invoice)
            .FirstOrDefaultAsync(r => r.RecordHash == record.PreviousRecordHash, cancellationToken);

        return new VerifactuRecordSource(record, invoice, previous, previous?.Invoice);
    }

    private void ScheduleRetry(IEnumerable<InvoiceFiscalRecord> records, string error, DateTime now)
    {
        var options = workerOptions.Value;
        var ceiling = options.MaxBackoff < MaxRetryDelay ? options.MaxBackoff : MaxRetryDelay;

        foreach (var record in records)
        {
            record.RetryCount += 1;
            record.LastErrorMessage = error;
            record.NextRetryAtUtc = now.AddSeconds(Math.Min(
                options.BaseBackoffSeconds * Math.Pow(2, record.RetryCount),
                ceiling.TotalSeconds));
        }
    }
}
