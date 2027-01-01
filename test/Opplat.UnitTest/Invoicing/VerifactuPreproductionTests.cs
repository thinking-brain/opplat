using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using Opplat.Infrastructure.Services.Invoicing.Verifactu;
using static Opplat.UnitTest.Invoicing.VerifactuTestData;

namespace Opplat.UnitTest.Invoicing;

/// <summary>Runs only when a certificate for the AEAT pre-production environment is supplied.</summary>
public sealed class PreproductionFactAttribute : FactAttribute
{
    public PreproductionFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("VERIFACTU_PREPROD_PFX")))
        {
            Skip = "Set VERIFACTU_PREPROD_PFX, _PASSWORD, _NIF and _NAME to call AEAT pre-production.";
        }
    }
}

public class VerifactuPreproductionTests
{
    [PreproductionFact]
    public async Task AeatPreproduction_AnswersARealSubmission()
    {
        static string Required(string name)
            => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is not set.");

        var issuer = new VerifactuIssuer(Required("VERIFACTU_PREPROD_NAME"), Required("VERIFACTU_PREPROD_NIF"));
        using var certificate = X509CertificateLoader.LoadPkcs12FromFile(
            Required("VERIFACTU_PREPROD_PFX"), Required("VERIFACTU_PREPROD_PASSWORD"));

        var invoice = Invoice(1);
        invoice.FullNumber = $"TEST-{DateTime.UtcNow:yyMMddHHmmss}";
        invoice.IssueDate = DateTime.UtcNow;
        var settings = Settings();
        settings.TaxId = issuer.TaxId;
        var record = await new VerifactuFiscalizationProvider().GenerateRecordAsync(invoice, settings);
        record.Id = Guid.NewGuid();
        var software = Software with { ProducerName = issuer.Name, ProducerTaxId = issuer.TaxId };
        var element = VerifactuXmlBuilder.BuildRecord(new(record, invoice), issuer, software);

        var options = Options.Create(new VerifactuSubmissionOptions { Enabled = true });
        var response = await new VerifactuSubmissionClient(new MutualTlsVerifactuTransport(options), options)
            .SubmitAsync(VerifactuXmlBuilder.BuildMessage(issuer, [element]), certificate);

        var line = Assert.Single(response.Lines);
        Assert.True(line.Status != VerifactuLineStatus.Rejected, $"{line.ErrorCode}: {line.ErrorDescription}");
        Assert.False(string.IsNullOrEmpty(response.Csv));
    }
}
