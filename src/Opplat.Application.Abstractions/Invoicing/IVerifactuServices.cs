using System.Security.Cryptography.X509Certificates;

namespace Opplat.Application.Abstractions.Invoicing;

/// <summary>An encrypted certificate and the public details shown to the user.</summary>
public sealed record SealedCertificate(string ProtectedPayload, string Subject, string Thumbprint, DateTime ExpiresAtUtc);

public sealed record SealCertificateResult(SealedCertificate? Certificate, string? Error);

/// <summary>Encrypts the tenant's AEAT certificate at rest.</summary>
public interface IVerifactuCertificateVault
{
    /// <summary>Validates a PKCS#12 file and encrypts it together with its password.</summary>
    SealCertificateResult Seal(byte[] pkcs12, string password);

    /// <summary>Returns null when the payload cannot be decrypted, e.g. after losing the key ring.</summary>
    X509Certificate2? Open(string protectedPayload);
}

public sealed record VerifactuSystemInfo(
    bool SubmissionEnabled,
    string Environment,
    string SoftwareName,
    string SoftwareVersion,
    string? ProducerName,
    string? ProducerTaxId);

/// <summary>Identifies the invoicing system and its producer, as AEAT requires to be visible in the software.</summary>
public interface IVerifactuSystemInfoProvider
{
    Task<VerifactuSystemInfo> GetAsync(CancellationToken cancellationToken = default);
}
