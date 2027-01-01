using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Persistance.Data;
using Opplat.Infrastructure.Services.Invoicing;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;

namespace Opplat.UnitTest.Invoicing;

internal static class VerifactuTestData
{
    public const string IssuerNif = "B12345678";

    public static readonly VerifactuIssuer Issuer = new("Comercio de Pruebas SL", IssuerNif);

    public static readonly VerifactuSoftware Software =
        new("Productor SL", "B87654321", "Opplat", "OP", "1.0", "INSTALL-1");

    public static TenantFiscalSettings Settings() => new()
    {
        LegalName = Issuer.Name,
        TaxId = IssuerNif,
        FiscalAddress = "Calle Mayor 1",
        DefaultSeries = "A",
        InvoicingMode = InvoicingMode.Verifactu
    };

    public static Invoice Invoice(int number, InvoiceType type = InvoiceType.Simplified, CustomerSnapshot? customer = null)
    {
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            Series = "A",
            Number = number,
            FullNumber = $"A-{number:D6}",
            IssueDate = new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc),
            InvoiceType = type,
            Status = InvoiceStatus.Issued,
            Subtotal = 110m,
            TotalAmount = 133.10m,
            CustomerSnapshot = customer ?? new CustomerSnapshot { Name = "Cliente final", IsFinalConsumer = true }
        };
        invoice.Lines.Add(new InvoiceLine { Description = "Café & tostada <especial>", Quantity = 1 });
        invoice.TaxBreakdowns.Add(new InvoiceTaxBreakdown { TaxType = TaxType.IVA, Rate = 21m, TaxableBase = 110m, TaxAmount = 23.10m });
        return invoice;
    }

    public static async Task<InvoiceFiscalRecord> RecordAsync(Invoice invoice, InvoiceFiscalRecord? previous = null)
    {
        var record = await new VerifactuFiscalizationProvider().GenerateRecordAsync(invoice, Settings(), previous);
        record.Id = Guid.NewGuid();
        return record;
    }

    public static byte[] CreatePfx(string password, DateTimeOffset? notAfter = null)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Verifactu Test, SERIALNUMBER=IDCES-B12345678", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddYears(-2), notAfter ?? DateTimeOffset.UtcNow.AddYears(1));
        return certificate.Export(X509ContentType.Pfx, password);
    }

    public static string Reply(int waitSeconds, params (InvoiceFiscalRecord Record, string State, int? Code, string? Duplicate)[] lines)
    {
        XNamespace soap = "http://schemas.xmlsoap.org/soap/envelope/";
        XNamespace r = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/RespuestaSuministro.xsd";
        XNamespace sf = VerifactuXmlBuilder.Sf;

        return new XElement(soap + "Envelope",
            new XElement(soap + "Body",
                new XElement(r + "RespuestaRegFactuSistemaFacturacion",
                    new XElement(r + "CSV", "A-CSV123"),
                    new XElement(r + "TiempoEsperaEnvio", waitSeconds),
                    new XElement(r + "EstadoEnvio", "ParcialmenteCorrecto"),
                    lines.Select(line => new XElement(r + "RespuestaLinea",
                        new XElement(r + "Operacion", new XElement(sf + "TipoOperacion", "Alta")),
                        new XElement(r + "RefExterna", line.Record.Id.ToString("N")),
                        new XElement(r + "EstadoRegistro", line.State),
                        line.Code is null ? null : new XElement(r + "CodigoErrorRegistro", line.Code),
                        line.Code is null ? null : new XElement(r + "DescripcionErrorRegistro", $"Error {line.Code}"),
                        line.Duplicate is null
                            ? null
                            : new XElement(r + "RegistroDuplicado", new XElement(sf + "EstadoRegistroDuplicado", line.Duplicate))))))).ToString();
    }
}

internal sealed class FakeTransport : IVerifactuTransport
{
    public List<string> Sent { get; } = [];

    public Func<string> Reply { get; set; } = () => throw new HttpRequestException("AEAT unreachable");

    public Task<string> PostAsync(Uri endpoint, string soapEnvelope, X509Certificate2 certificate, CancellationToken cancellationToken)
    {
        Sent.Add(soapEnvelope);
        return Task.FromResult(Reply());
    }
}

/// <summary>A tenant database with a certificate, plus the submission service wired to a fake AEAT.</summary>
internal sealed class VerifactuHarness(DbContextOptions<OpplatDbContext>? database = null) : IDisposable
{
    private readonly VerifactuCertificateVault _vault = new(new EphemeralDataProtectionProvider());

    public OpplatDbContext Db { get; } = new(
        database ?? new DbContextOptionsBuilder<OpplatDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
        tenantAccessor: null);

    public FakeTransport Transport { get; } = new();

    public VerifactuSubmissionOptions Options { get; } = new()
    {
        Enabled = true,
        Producer = new() { Name = "Productor SL", TaxId = "B87654321" }
    };

    public VerifactuSubmissionService Service
    {
        get
        {
            var options = Microsoft.Extensions.Options.Options.Create(Options);
            return new VerifactuSubmissionService(
                Db,
                new VerifactuSubmissionClient(Transport, options),
                _vault,
                new VerifactuSystemInfoProvider(options),
                options,
                Microsoft.Extensions.Options.Options.Create(new VerifactuWorkerOptions()),
                NullLogger<VerifactuSubmissionService>.Instance);
        }
    }

    public VerifactuChannel Channel => Db.VerifactuChannels.Single();

    /// <summary>Seeds a certificate and <paramref name="count"/> chained simplified invoices.</summary>
    public async Task<List<InvoiceFiscalRecord>> SeedAsync(int count, params Action<Invoice>[] customise)
    {
        var sealedCertificate = _vault.Seal(VerifactuTestData.CreatePfx("secret"), "secret").Certificate!;
        Db.VerifactuChannels.Add(new VerifactuChannel { ProtectedCertificate = sealedCertificate.ProtectedPayload });
        Db.TenantFiscalSettings.Add(VerifactuTestData.Settings());

        var records = new List<InvoiceFiscalRecord>();
        for (var i = 1; i <= count; i++)
        {
            var invoice = VerifactuTestData.Invoice(i);
            if (i <= customise.Length)
            {
                customise[i - 1](invoice);
            }

            var record = await VerifactuTestData.RecordAsync(invoice, records.LastOrDefault());
            Db.Invoices.Add(invoice);
            Db.InvoiceFiscalRecords.Add(record);
            records.Add(record);
        }

        await Db.SaveChangesAsync();
        return records;
    }

    public void Dispose() => Db.Dispose();
}
