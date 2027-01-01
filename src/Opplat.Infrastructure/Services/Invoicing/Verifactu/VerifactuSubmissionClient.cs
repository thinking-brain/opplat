using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using Microsoft.Extensions.Options;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>Wraps a <c>RegFactuSistemaFacturacion</c> message in SOAP, sends it to AEAT and reads the reply.</summary>
public sealed class VerifactuSubmissionClient(
    IVerifactuTransport transport,
    IOptions<VerifactuSubmissionOptions> options)
{
    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";

    public async Task<VerifactuResponse> SubmitAsync(
        XElement message,
        X509Certificate2 certificate,
        CancellationToken cancellationToken = default)
    {
        var envelope = new XElement(Soap + "Envelope",
            new XAttribute(XNamespace.Xmlns + "soapenv", Soap.NamespaceName),
            new XElement(Soap + "Header"),
            new XElement(Soap + "Body", message));

        var reply = await transport.PostAsync(
            options.Value.ResolveEndpoint(),
            envelope.ToString(SaveOptions.DisableFormatting),
            certificate,
            cancellationToken);

        return VerifactuResponseParser.Parse(reply);
    }
}
