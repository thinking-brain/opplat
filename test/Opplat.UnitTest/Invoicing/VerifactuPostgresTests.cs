using Microsoft.EntityFrameworkCore;
using Npgsql;
using Opplat.Application.Services;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Services.Invoicing;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;
using static Opplat.UnitTest.Invoicing.VerifactuTestData;

namespace Opplat.UnitTest.Invoicing;

/// <summary>Runs only against a real PostgreSQL server, which the in-memory provider cannot stand in for.</summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public const string Variable = "OPPLAT_TEST_POSTGRES";

    public PostgresFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Set {Variable} to a server connection string; a temporary database is created and dropped.";
        }
    }
}

public class VerifactuPostgresTests
{
    [PostgresFact]
    public async Task IssuedInvoices_AreNumberedChainedAndSubmitted()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(PostgresFactAttribute.Variable))
        {
            Database = $"opplat_test_{Guid.NewGuid():N}"
        };
        var options = new DbContextOptionsBuilder<OpplatDbContext>().UseNpgsql(connection.ConnectionString).Options;
        using var harness = new VerifactuHarness(options);

        try
        {
            await harness.Db.Database.MigrateAsync();
            await harness.SeedAsync(0);

            var issuing = new InvoiceIssuingService(
                harness.Db,
                new InvoiceCounterService(harness.Db),
                new VerifactuFiscalizationProvider(),
                new DefaultInvoiceTypeResolver());
            var invoices = new[] { Invoice(1), Invoice(2) };
            foreach (var invoice in invoices)
            {
                invoice.Status = InvoiceStatus.Draft;
                invoice.FullNumber = string.Empty;
                harness.Db.Invoices.Add(invoice);
                Assert.True((await issuing.IssueAsync(invoice, Settings())).Succeeded);
            }

            var records = invoices.Select(i => i.FiscalRecord!).ToArray();
            harness.Transport.Reply = () => Reply(0, (records[0], "Correcto", null, null), (records[1], "Correcto", null, null));
            await harness.Service.SubmitPendingAsync();

            Assert.Equal(["A-000001", "A-000002"], invoices.Select(i => i.FullNumber));
            Assert.Equal(records[0].RecordHash, records[1].PreviousRecordHash);
            Assert.All(records, r => Assert.Equal(FiscalSubmissionStatus.Accepted, r.SubmissionStatus));
        }
        finally
        {
            await harness.Db.Database.EnsureDeletedAsync();
        }
    }
}
