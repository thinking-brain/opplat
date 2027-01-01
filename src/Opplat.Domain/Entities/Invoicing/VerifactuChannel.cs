namespace Opplat.Domain.Entities.Invoicing;

/// <summary>A business's connection to AEAT: its certificate and the flow-control state. One row per tenant.</summary>
public sealed class VerifactuChannel : BaseEntity
{
    /// <summary>Encrypted PKCS#12 bundle and password. Never stored in clear.</summary>
    public string? ProtectedCertificate { get; set; }

    public string? CertificateSubject { get; set; }

    public string? CertificateThumbprint { get; set; }

    public DateTime? CertificateExpiresAtUtc { get; set; }

    /// <summary>AEAT asks senders to wait between submissions.</summary>
    public DateTime? NextSubmissionAtUtc { get; set; }
}
