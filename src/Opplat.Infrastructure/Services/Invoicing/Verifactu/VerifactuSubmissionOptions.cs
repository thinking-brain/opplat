namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

public enum VerifactuEnvironment
{
    Test,
    Production
}

public sealed class VerifactuProducerOptions
{
    public string? Name { get; set; }

    public string? TaxId { get; set; }
}

/// <summary>
/// Configuration for the AEAT Verifactu SOAP submission client.
/// Bind from the <c>VerifactuSubmission</c> appsettings section.
/// </summary>
public sealed class VerifactuSubmissionOptions
{
    public const string SectionName = "VerifactuSubmission";

    public const string TestEndpoint =
        "https://prewww1.aeat.es/wlpl/TIKE-CONT/ws/SistemaFacturacion/VerifactuSOAP";

    public const string ProductionEndpoint =
        "https://www1.agenciatributaria.gob.es/wlpl/TIKE-CONT/ws/SistemaFacturacion/VerifactuSOAP";

    /// <summary>
    /// When <c>false</c> (default) no network calls are made to AEAT and records stay pending.
    /// Enable only after validating against the AEAT pre-production environment.
    /// </summary>
    public bool Enabled { get; set; }

    public VerifactuEnvironment Environment { get; set; } = VerifactuEnvironment.Test;

    /// <summary>
    /// Overrides the endpoint of <see cref="Environment"/>. Seal certificates (certificado de sello)
    /// use the <c>www10</c> / <c>prewww10</c> hosts.
    /// </summary>
    public string? EndpointUrl { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>Company that develops the software; defaults to the platform fiscal data.</summary>
    public VerifactuProducerOptions Producer { get; set; } = new();

    /// <summary>Two-character code the producer gives this system.</summary>
    public string SystemId { get; set; } = "OP";

    public Uri ResolveEndpoint()
        => new(!string.IsNullOrWhiteSpace(EndpointUrl)
            ? EndpointUrl
            : Environment == VerifactuEnvironment.Production ? ProductionEndpoint : TestEndpoint);
}
