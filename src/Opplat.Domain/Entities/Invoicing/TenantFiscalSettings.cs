namespace Opplat.Domain.Entities.Invoicing;

public enum InvoicingMode
{
    None,
    Verifactu,
    NonVerifactuSigned
}

public enum CompanyType
{
    Autonomo,
    SociedadLimitada
}

public enum VatRegime
{
    General,
    Simplified,
    RecargoEquivalencia,
    Exempt
}

public enum IrpfMethod
{
    Direct,
    Objective
}

public enum TaxPeriodicity
{
    Quarterly,
    Monthly
}

/// <summary>The business profile: the single source of issuer data for invoices, PDFs and tax estimates.</summary>
public sealed class TenantFiscalSettings : BaseEntity
{
    public required string LegalName { get; set; }

    public required string TaxId { get; set; }

    public required string FiscalAddress { get; set; }

    public string? Country { get; set; }

    public string? BusinessSector { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    public string? Website { get; set; }

    public required string DefaultSeries { get; set; }

    public InvoicingMode InvoicingMode { get; set; } = InvoicingMode.None;

    public decimal SimplifiedInvoiceThreshold { get; set; } = 400m;

    public string? SoftwareLicenseId { get; set; }

    public CompanyType? CompanyType { get; set; }

    public VatRegime VatRegime { get; set; } = VatRegime.General;

    /// <summary>Only applies to autónomos; null for companies.</summary>
    public IrpfMethod? IrpfMethod { get; set; }

    public TaxPeriodicity TaxPeriodicity { get; set; } = TaxPeriodicity.Quarterly;

    public string? Iban { get; set; }

    /// <summary>Set only through the logo upload, never by the settings upsert.</summary>
    public Guid? LogoFileId { get; set; }

    public bool HasRequiredIssuerData()
        => !string.IsNullOrWhiteSpace(LegalName)
            && !string.IsNullOrWhiteSpace(TaxId)
            && !string.IsNullOrWhiteSpace(FiscalAddress);

    public static TenantFiscalSettings CreateEmpty() => new()
    {
        LegalName = string.Empty,
        TaxId = string.Empty,
        FiscalAddress = string.Empty,
        DefaultSeries = string.Empty
    };
}