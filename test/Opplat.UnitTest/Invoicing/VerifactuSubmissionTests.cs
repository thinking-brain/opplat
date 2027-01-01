using System.Text.Json;
using System.Xml.Linq;
using Finbuckle.MultiTenant.Abstractions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Application.Features.Invoicing.Invoices;
using Opplat.Application.Features.Invoicing.Verifactu;
using Opplat.Application.Services;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Domain.Models;
using Opplat.Infrastructure.Services.Invoicing;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;
using static Opplat.UnitTest.Invoicing.VerifactuTestData;

namespace Opplat.UnitTest.Invoicing;

public class VerifactuSubmissionTests
{
    private static readonly XNamespace Sf = VerifactuXmlBuilder.Sf;

    [Fact]
    public async Task PendingRecords_AreSentTogetherInChainOrder_AndTakeTheAeatResult()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(3);
        harness.Transport.Reply = () => Reply(
            120,
            (records[0], "Correcto", null, null),
            (records[1], "AceptadoConErrores", 2000, null),
            (records[2], "Incorrecto", 1100, null));

        await harness.Service.SubmitPendingAsync();

        var sent = XDocument.Parse(Assert.Single(harness.Transport.Sent));
        Assert.Equal(
            ["A-000001", "A-000002", "A-000003"],
            sent.Descendants(Sf + "IDFactura").Select(e => e.Element(Sf + "NumSerieFactura")!.Value));
        Assert.Equal(
            [FiscalSubmissionStatus.Accepted, FiscalSubmissionStatus.AcceptedWithErrors, FiscalSubmissionStatus.Rejected],
            records.Select(r => r.SubmissionStatus));
        Assert.Equal(["A-CSV123", "A-CSV123", null], records.Select(r => r.AeatCsv));
        Assert.Equal([null, 2000, 1100], records.Select(r => r.AeatErrorCode));
        Assert.True(harness.Channel.NextSubmissionAtUtc > DateTime.UtcNow.AddSeconds(100));
    }

    [Fact]
    public async Task NothingIsSent_WhileAeatAsksToWait()
    {
        using var harness = new VerifactuHarness();
        await harness.SeedAsync(1);
        harness.Channel.NextSubmissionAtUtc = DateTime.UtcNow.AddMinutes(1);
        await harness.Db.SaveChangesAsync();

        await harness.Service.SubmitPendingAsync();

        Assert.Empty(harness.Transport.Sent);
    }

    [Fact]
    public async Task NothingIsSent_WhenSubmissionIsDisabled()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(1);
        harness.Options.Enabled = false;

        await harness.Service.SubmitPendingAsync();

        Assert.Empty(harness.Transport.Sent);
        Assert.Equal(0, records[0].RetryCount);
    }

    [Fact]
    public async Task CommunicationFailures_AreRetriedForever_AndNeverReject()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(1);
        records[0].RetryCount = 500;
        await harness.Db.SaveChangesAsync();

        await harness.Service.SubmitPendingAsync();

        Assert.Equal(FiscalSubmissionStatus.Pending, records[0].SubmissionStatus);
        Assert.Equal(501, records[0].RetryCount);
        Assert.Equal("AEAT unreachable", records[0].LastErrorMessage);
        Assert.InRange(records[0].NextRetryAtUtc!.Value, DateTime.UtcNow.AddMinutes(59), DateTime.UtcNow.AddMinutes(61));
    }

    [Fact]
    public async Task NewerRecords_WaitBehindTheOneBackingOff_AndTheResendIsFlaggedAsDelayed()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(2);
        records[0].RetryCount = 1;
        records[0].NextRetryAtUtc = DateTime.UtcNow.AddMinutes(5);
        await harness.Db.SaveChangesAsync();

        await harness.Service.SubmitPendingAsync();
        Assert.Empty(harness.Transport.Sent);

        records[0].NextRetryAtUtc = DateTime.UtcNow.AddSeconds(-1);
        await harness.Db.SaveChangesAsync();
        await harness.Service.SubmitPendingAsync();

        var sent = XDocument.Parse(Assert.Single(harness.Transport.Sent));
        Assert.Equal("S", sent.Descendants(Sf + "Incidencia").Single().Value);
        Assert.Equal(2, sent.Descendants(Sf + "RegistroAlta").Count());
    }

    [Fact]
    public async Task InvalidRecord_IsRejectedAlone_SoItDoesNotBlockTheOthers()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(2, invoice =>
        {
            invoice.InvoiceType = InvoiceType.Full;
            invoice.CustomerSnapshot = new CustomerSnapshot { Name = "Cliente SA", TaxId = "123" };
        });
        harness.Transport.Reply = () => Reply(60, (records[1], "Correcto", null, null));

        await harness.Service.SubmitPendingAsync();

        Assert.Equal(FiscalSubmissionStatus.Rejected, records[0].SubmissionStatus);
        Assert.Contains("schema", records[0].LastErrorMessage);
        Assert.Equal(FiscalSubmissionStatus.Accepted, records[1].SubmissionStatus);
    }

    [Fact]
    public async Task Worker_SetsTheTenant_BeforeResolvingTheSubmissionService()
    {
        using var harness = new VerifactuHarness();
        var tenant = new AppTenantInfo { Id = "1", Identifier = "demo", Name = "Demo", IsActive = true };
        AsyncLocalMultiTenantContextAccessor<AppTenantInfo> accessor = new();
        AppTenantInfo? tenantAtResolution = null;

        var store = new Mock<IMultiTenantStore<AppTenantInfo>>();
        store.Setup(s => s.GetAllAsync()).ReturnsAsync([tenant]);

        await using var provider = new ServiceCollection()
            .AddSingleton<IMultiTenantContextAccessor<AppTenantInfo>>(accessor)
            .AddSingleton(store.Object)
            .AddSingleton(Microsoft.Extensions.Options.Options.Create(harness.Options))
            .AddScoped(_ =>
            {
                tenantAtResolution = accessor.MultiTenantContext?.TenantInfo;
                return harness.Service;
            })
            .BuildServiceProvider();

        var worker = new VerifactuSubmissionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Microsoft.Extensions.Options.Options.Create(new VerifactuWorkerOptions()),
            NullLogger<VerifactuSubmissionWorker>.Instance);
        await worker.ProcessTenantsAsync(CancellationToken.None);

        Assert.Same(tenant, tenantAtResolution);
    }

    [Fact]
    public async Task InvoiceList_SerializesDespiteTheBackReferences()
    {
        using var harness = new VerifactuHarness();
        await harness.SeedAsync(1);

        var invoices = await new ListInvoicesQueryHandler(harness.Db).Handle(new(), CancellationToken.None);
        var json = JsonSerializer.Serialize(invoices, JsonSerializerOptions.Web);

        Assert.Contains("A-000001", json);
    }

    [Fact]
    public async Task Resubmit_MarksAnAeatRejectionAsCorrection()
    {
        using var harness = new VerifactuHarness();
        var records = await harness.SeedAsync(1);
        harness.Transport.Reply = () => Reply(0, (records[0], "Incorrecto", 1100, null));
        await harness.Service.SubmitPendingAsync();

        var handler = new ResubmitFiscalRecordCommandHandler(harness.Db);
        var result = await handler.Handle(new(records[0].InvoiceId.ToString()), CancellationToken.None);
        harness.Transport.Reply = () => Reply(0, (records[0], "Correcto", null, null));
        await harness.Service.SubmitPendingAsync();

        Assert.True(result.Succeeded);
        var resent = XDocument.Parse(harness.Transport.Sent[^1]);
        Assert.Equal("S", resent.Descendants(Sf + "Subsanacion").Single().Value);
        Assert.Equal("X", resent.Descendants(Sf + "RechazoPrevio").Single().Value);
        Assert.Equal(FiscalSubmissionStatus.Accepted, records[0].SubmissionStatus);
        Assert.False((await handler.Handle(new(records[0].InvoiceId.ToString()), CancellationToken.None)).Succeeded);
    }

    [Fact]
    public void Vault_EncryptsTheCertificate_AndRejectsUnusableFiles()
    {
        var vault = new VerifactuCertificateVault(new EphemeralDataProtectionProvider());
        var pfx = CreatePfx("secret");

        var sealedCertificate = vault.Seal(pfx, "secret").Certificate!;

        Assert.DoesNotContain(Convert.ToBase64String(pfx), sealedCertificate.ProtectedPayload);
        using var opened = vault.Open(sealedCertificate.ProtectedPayload);
        Assert.True(opened!.HasPrivateKey);
        Assert.Null(vault.Seal(pfx, "wrong").Certificate);
        Assert.Null(vault.Seal(CreatePfx("secret", DateTimeOffset.UtcNow.AddDays(-1)), "secret").Certificate);
        Assert.Null(new VerifactuCertificateVault(new EphemeralDataProtectionProvider()).Open(sealedCertificate.ProtectedPayload));
    }

    [Fact]
    public async Task Issuing_RefusesAFullInvoiceWithoutNif_AndChainsOnlyToVerifactuRecords()
    {
        using var harness = new VerifactuHarness();
        var earlier = await harness.SeedAsync(1);
        var other = await new NullInvoiceFiscalizationProvider().GenerateRecordAsync(Invoice(2), Settings(), earlier[0]);
        harness.Db.InvoiceFiscalRecords.Add(other);
        await harness.Db.SaveChangesAsync();

        var counter = new Mock<IInvoiceCounterService>();
        counter.Setup(c => c.GetNextAsync("A", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new InvoiceCounter { Series = "A", LastNumber = 3 });
        var issuing = new InvoiceIssuingService(
            harness.Db, counter.Object, new VerifactuFiscalizationProvider(), new DefaultInvoiceTypeResolver());

        var tooBig = Invoice(3);
        tooBig.Status = InvoiceStatus.Draft;
        tooBig.TotalAmount = 1000m;
        var refused = await issuing.IssueAsync(tooBig, Settings());

        var invoice = Invoice(3);
        invoice.Status = InvoiceStatus.Draft;
        harness.Db.Invoices.Add(invoice);
        var issued = await issuing.IssueAsync(invoice, Settings());

        Assert.False(refused.Succeeded);
        Assert.True(issued.Succeeded);
        Assert.Equal(earlier[0].RecordHash, invoice.FiscalRecord!.PreviousRecordHash);
        Assert.Equal(3, invoice.FiscalRecord.ChainSequence);
    }
}
