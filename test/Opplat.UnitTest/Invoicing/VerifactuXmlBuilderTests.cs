using System.Xml.Linq;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;
using static Opplat.UnitTest.Invoicing.VerifactuTestData;

namespace Opplat.UnitTest.Invoicing;

public class VerifactuXmlBuilderTests
{
    private static readonly XNamespace Sf = VerifactuXmlBuilder.Sf;

    [Fact]
    public async Task SimplifiedInvoice_IsSchemaValid_AndRepeatsTheHashedValues()
    {
        var invoice = Invoice(1);
        var record = await RecordAsync(invoice);

        var element = Build(new VerifactuRecordSource(record, invoice));

        AssertSchemaValid(element);
        Assert.Equal("F2", element.Element(Sf + "TipoFactura")!.Value);
        Assert.Equal("23.10", element.Element(Sf + "CuotaTotal")!.Value);
        Assert.Equal("133.10", element.Element(Sf + "ImporteTotal")!.Value);
        Assert.Equal(record.RecordHash, element.Element(Sf + "Huella")!.Value);
        Assert.Contains(element.Element(Sf + "FechaHoraHusoGenRegistro")!.Value, record.HashInput);
        Assert.Equal("S", element.Element(Sf + "Encadenamiento")!.Element(Sf + "PrimerRegistro")!.Value);
        Assert.Null(element.Element(Sf + "Destinatarios"));
    }

    [Theory]
    [InlineData(null, "b-99999999", "NIF", "B99999999")]
    [InlineData("ES", "ESB99999999", "NIF", "B99999999")]
    [InlineData("FR", "12345678901", "ID", "FR12345678901")]
    [InlineData("US", "123456789", "ID", "123456789")]
    public async Task FullInvoice_IdentifiesTheRecipient(string? country, string taxId, string field, string expected)
    {
        var invoice = Invoice(1, InvoiceType.Full, new CustomerSnapshot { Name = "Cliente SA", TaxId = taxId, Country = country });

        var element = Build(new VerifactuRecordSource(await RecordAsync(invoice), invoice));

        AssertSchemaValid(element);
        Assert.Equal(expected, element.Element(Sf + "Destinatarios")!.Descendants(Sf + field).Single().Value);
    }

    [Fact]
    public async Task ChainedRecord_PointsToThePreviousInvoice()
    {
        var first = Invoice(1);
        var firstRecord = await RecordAsync(first);
        var second = Invoice(2);

        var element = Build(new VerifactuRecordSource(await RecordAsync(second, firstRecord), second, firstRecord, first));

        AssertSchemaValid(element);
        var previous = element.Element(Sf + "Encadenamiento")!.Element(Sf + "RegistroAnterior")!;
        Assert.Equal("A-000001", previous.Element(Sf + "NumSerieFactura")!.Value);
        Assert.Equal(firstRecord.RecordHash, previous.Element(Sf + "Huella")!.Value);
    }

    [Fact]
    public async Task Cancellation_IsSchemaValid()
    {
        var invoice = Invoice(1);
        var record = await RecordAsync(invoice);
        record.RecordType = FiscalRecordType.Anulacion;
        (record.HashInput, record.RecordHash) = VerifactuHashCalculator.ComputeAnulacion(
            record.IssuerTaxId, invoice.FullNumber, new DateOnly(2026, 12, 30), null,
            Opplat.Application.Abstractions.Invoicing.FiscalTime.ToFiscalTime(record.GeneratedAtUtc));

        var element = Build(new VerifactuRecordSource(record, invoice));

        AssertSchemaValid(element);
        Assert.Equal("RegistroAnulacion", element.Name.LocalName);
    }

    [Fact]
    public async Task InvoiceChangedAfterIssuing_IsNotSent()
    {
        var invoice = Invoice(1);
        var record = await RecordAsync(invoice);
        invoice.TotalAmount += 1;

        var error = Assert.Throws<VerifactuRecordException>(() => Build(new VerifactuRecordSource(record, invoice)));

        Assert.Contains("hash", error.Message);
    }

    [Theory]
    [InlineData("Correcto", null, null, VerifactuLineStatus.Accepted)]
    [InlineData("AceptadoConErrores", 2000, null, VerifactuLineStatus.AcceptedWithErrors)]
    [InlineData("Incorrecto", 1100, null, VerifactuLineStatus.Rejected)]
    [InlineData("Incorrecto", 3000, "Correcta", VerifactuLineStatus.Accepted)]
    [InlineData("Incorrecto", 3000, "AceptadaConErrores", VerifactuLineStatus.AcceptedWithErrors)]
    [InlineData("Incorrecto", 3000, "Anulada", VerifactuLineStatus.Rejected)]
    public async Task ResponseLine_IsMappedToAStatus(string state, int? code, string? duplicate, VerifactuLineStatus expected)
    {
        var record = await RecordAsync(Invoice(1));

        var response = VerifactuResponseParser.Parse(Reply(90, (record, state, code, duplicate)));

        var line = Assert.Single(response.Lines);
        Assert.Equal(expected, line.Status);
        Assert.Equal(code, line.ErrorCode);
        Assert.Equal(TimeSpan.FromSeconds(90), response.Wait);
        Assert.Equal("A-CSV123", response.Csv);
    }

    [Theory]
    [InlineData("<html>Certificado no admitido</html><br>")]
    [InlineData("<e:Envelope xmlns:e=\"http://schemas.xmlsoap.org/soap/envelope/\"><e:Body><e:Fault><faultstring>Codigo[4102]</faultstring></e:Fault></e:Body></e:Envelope>")]
    public void UnusableReply_FailsTheWholeSubmission(string reply)
        => Assert.Throws<VerifactuSubmissionException>(() => VerifactuResponseParser.Parse(reply));

    private static XElement Build(VerifactuRecordSource source)
        => VerifactuXmlBuilder.BuildRecord(source, Issuer, Software);

    private static void AssertSchemaValid(XElement record)
        => Assert.Empty(VerifactuSchema.Validate(VerifactuXmlBuilder.BuildMessage(Issuer, [new XElement(record)], delayed: true)));
}
