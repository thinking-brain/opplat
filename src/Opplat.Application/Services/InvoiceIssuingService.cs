using System.Data;
using Microsoft.EntityFrameworkCore;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;

namespace Opplat.Application.Services;

public sealed class InvoiceIssuingService(
    OpplatDbContext dbContext,
    IInvoiceCounterService invoiceCounterService,
    IInvoiceFiscalizationProvider fiscalizationProvider,
    IInvoiceTypeResolver invoiceTypeResolver,
    IInvoiceSigningService? invoiceSigningService = null)
    : IInvoiceIssuingService
{
    public async Task<InvoiceIssueResult> IssueAsync(
        Invoice invoice,
        TenantFiscalSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (invoice.Status is InvoiceStatus.Issued or InvoiceStatus.Sent)
        {
            return new InvoiceIssueResult(false, "Invoice already issued.");
        }

        if (invoice.Status == InvoiceStatus.Cancelled)
        {
            return new InvoiceIssueResult(false, "Invoice is cancelled.");
        }

        if (!settings.HasRequiredIssuerData())
        {
            return new InvoiceIssueResult(false, "Complete the legal name, NIF and fiscal address in the business profile before issuing invoices.");
        }

        var relational = dbContext.Database.IsRelational();
        var ownsTransaction = relational && dbContext.Database.CurrentTransaction is null;
        var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            : null;

        try
        {
            // The hash chain is per issuer, so concurrent issuing must be serialised for the whole transaction.
            if (relational && dbContext.Database.ProviderName!.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
            {
                await dbContext.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock(hashtext({0}))",
                    [$"fiscal-chain:{settings.TaxId.Trim()}"],
                    cancellationToken);
            }

            var issueDate = invoice.IssueDate == default ? DateTime.UtcNow : invoice.IssueDate;
            invoice.IssueDate = issueDate;
            var fiscalYear = FiscalTime.ToFiscalDate(issueDate).Year;
            var invoiceType = invoiceTypeResolver.Resolve(settings, invoice);

            // AEAT rejects a full invoice without a recipient, and an issued invoice cannot be fixed afterwards.
            if (settings.InvoicingMode == InvoicingMode.Verifactu
                && invoiceType == InvoiceType.Full
                && string.IsNullOrWhiteSpace(invoice.CustomerSnapshot.TaxId))
            {
                return new InvoiceIssueResult(false, "A full invoice needs the customer's name and NIF.");
            }

            var counter = await invoiceCounterService.GetNextAsync(invoice.Series, fiscalYear, cancellationToken);
            invoice.Number = counter.LastNumber;
            invoice.FiscalYear = fiscalYear;
            invoice.FullNumber = $"{invoice.Series}-{counter.LastNumber:D6}";
            invoice.InvoiceType = invoiceType;

            var records = dbContext.InvoiceFiscalRecords
                .OrderByDescending(item => item.ChainSequence)
                .ThenByDescending(item => item.GeneratedAtUtc);
            var latestRecord = await records.FirstOrDefaultAsync(cancellationToken);

            // AEAT only knows VERI*FACTU records, so their hashes must not chain to other kinds.
            var previousRecord = settings.InvoicingMode == InvoicingMode.Verifactu
                    && latestRecord is not null
                    && latestRecord.SubmissionMode != FiscalSubmissionMode.Verifactu
                ? await records.FirstOrDefaultAsync(item => item.SubmissionMode == FiscalSubmissionMode.Verifactu, cancellationToken)
                : latestRecord;

            var record = await fiscalizationProvider.GenerateRecordAsync(invoice, settings, previousRecord, cancellationToken);
            record.ChainSequence = (latestRecord?.ChainSequence ?? 0) + 1;
            if (record.SubmissionMode == FiscalSubmissionMode.NonVerifactuSigned)
            {
                if (invoiceSigningService is null)
                {
                    return new InvoiceIssueResult(false, "An XAdES signing service is required for signed fiscal records.");
                }

                await invoiceSigningService.SignAsync(record, cancellationToken);
            }

            invoice.FiscalRecord = record;
            invoice.Status = InvoiceStatus.Issued;
            dbContext.InvoiceFiscalRecords.Add(record);

            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return new InvoiceIssueResult(true, "Invoice issued.");
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }
}
