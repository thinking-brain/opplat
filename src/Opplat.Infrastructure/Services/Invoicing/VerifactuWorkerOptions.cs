namespace Opplat.Infrastructure.Services.Invoicing;

public sealed class VerifactuWorkerOptions
{
    public const string SectionName = "VerifactuWorker";

    /// <summary>How often the outbox polling loop runs.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Maximum records per AEAT message. AEAT accepts up to 1000.</summary>
    public int BatchSize { get; set; } = 1000;

    /// <summary>Base delay for exponential back-off: delay = BaseBackoffSeconds × 2^retryCount.</summary>
    public int BaseBackoffSeconds { get; set; } = 30;

    /// <summary>Maximum back-off ceiling; capped at one hour, which AEAT requires.</summary>
    public TimeSpan MaxBackoff { get; set; } = TimeSpan.FromHours(1);
}
