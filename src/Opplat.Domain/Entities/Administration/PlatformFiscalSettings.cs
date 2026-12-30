namespace Opplat.Domain.Entities.Administration;

/// <summary>
/// Fiscal data of the company that operates Opplat, printed as the issuer of subscription invoices.
/// There is a single row, identified by <see cref="SingletonId"/>.
/// </summary>
public sealed class PlatformFiscalSettings : BaseEntity
{
    public static readonly Guid SingletonId = new("0b9f6d3e-6a2c-4f55-9d0b-0d9a4f6c1e01");

    public required string CompanyName { get; set; }

    public required string TaxId { get; set; }

    public required string Address { get; set; }

    public string Country { get; set; } = "ES";

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Website { get; set; }

    /// <summary>VAT included in the prices charged to businesses in Spain.</summary>
    public decimal VatRate { get; set; } = 21m;
}
