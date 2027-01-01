using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.Options;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>Posts a SOAP message to AEAT, authenticating with the given client certificate.</summary>
public interface IVerifactuTransport
{
    Task<string> PostAsync(Uri endpoint, string soapEnvelope, X509Certificate2 certificate, CancellationToken cancellationToken);
}

public sealed class MutualTlsVerifactuTransport(IOptions<VerifactuSubmissionOptions> options) : IVerifactuTransport
{
    public async Task<string> PostAsync(
        Uri endpoint,
        string soapEnvelope,
        X509Certificate2 certificate,
        CancellationToken cancellationToken)
    {
        // The certificate differs per tenant and AEAT throttles to about one call a minute, so no pooling.
        using var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            SslOptions = new SslClientAuthenticationOptions
            {
                ClientCertificates = [certificate]
            }
        };
        using var client = new HttpClient(handler) { Timeout = options.Value.Timeout };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(soapEnvelope, Encoding.UTF8, "text/xml")
        };
        request.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        // SOAP faults arrive as HTTP 500 with an XML body; let the parser read them.
        if (!response.IsSuccessStatusCode && !body.Contains("Envelope", StringComparison.Ordinal))
        {
            throw new HttpRequestException($"AEAT answered HTTP {(int)response.StatusCode}.");
        }

        return body;
    }
}
