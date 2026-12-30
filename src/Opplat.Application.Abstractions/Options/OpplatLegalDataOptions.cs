namespace Opplat.Application.Abstractions.Options;

public sealed class OpplatLegalDataOptions
{
    public const string SectionName = "OpplatLegal";

    public string CompanyName { get; set; } = "Opplat";

    public string TaxId { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string Country { get; set; } = string.Empty;

    public string Website { get; set; } = string.Empty;

    /// <summary>VAT included in the prices charged to businesses in Spain; 0 prints no VAT.</summary>
    public decimal VatRate { get; set; } = 21m;
}
