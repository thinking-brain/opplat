using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Opplat.Application.Abstractions.Invoicing;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>Encrypts certificates with the ASP.NET Data Protection key ring, which must be persisted in production.</summary>
public sealed class VerifactuCertificateVault(IDataProtectionProvider provider) : IVerifactuCertificateVault
{
    private readonly IDataProtector _protector = provider.CreateProtector("Opplat.Verifactu.Certificates.v1");

    private sealed record Payload(byte[] Pkcs12, string Password);

    public SealCertificateResult Seal(byte[] pkcs12, string password)
    {
        X509Certificate2 certificate;
        try
        {
            certificate = Load(pkcs12, password);
        }
        catch (CryptographicException)
        {
            return new SealCertificateResult(null, "The file is not a valid .pfx/.p12 certificate or the password is wrong.");
        }

        using (certificate)
        {
            if (!certificate.HasPrivateKey)
            {
                return new SealCertificateResult(null, "The certificate file does not contain the private key.");
            }

            if (certificate.NotAfter.ToUniversalTime() <= DateTime.UtcNow)
            {
                return new SealCertificateResult(null, "The certificate has expired.");
            }

            var json = JsonSerializer.SerializeToUtf8Bytes(new Payload(pkcs12, password));
            return new SealCertificateResult(
                new SealedCertificate(
                    Convert.ToBase64String(_protector.Protect(json)),
                    certificate.Subject,
                    certificate.Thumbprint,
                    certificate.NotAfter.ToUniversalTime()),
                null);
        }
    }

    public X509Certificate2? Open(string protectedPayload)
    {
        try
        {
            var json = _protector.Unprotect(Convert.FromBase64String(protectedPayload));
            var payload = JsonSerializer.Deserialize<Payload>(json)!;
            return Load(payload.Pkcs12, payload.Password);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException)
        {
            return null;
        }
    }

    private static X509Certificate2 Load(byte[] pkcs12, string password)
        => X509CertificateLoader.LoadPkcs12(pkcs12, password);
}
