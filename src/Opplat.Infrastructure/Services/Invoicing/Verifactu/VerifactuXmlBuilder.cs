using System.Text;
using System.Xml;
using System.Xml.Linq;
using Opplat.Application.Abstractions.Invoicing;
using Opplat.Domain.Entities.Invoicing;
using Opplat.Domain.Services;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>The business that issued the invoices (ObligadoEmision).</summary>
public sealed record VerifactuIssuer(string Name, string TaxId);

/// <summary>The invoicing system and its producer (SistemaInformatico).</summary>
public sealed record VerifactuSoftware(
    string ProducerName,
    string ProducerTaxId,
    string SystemName,
    string SystemId,
    string Version,
    string InstallationNumber);

/// <summary>A fiscal record with what is needed to serialise it. <paramref name="Previous"/> is the record it is chained to.</summary>
public sealed record VerifactuRecordSource(
    InvoiceFiscalRecord Record,
    Invoice Invoice,
    InvoiceFiscalRecord? Previous = null,
    Invoice? PreviousInvoice = null);

/// <summary>The record cannot be turned into XML that AEAT would accept.</summary>
public sealed class VerifactuRecordException(string message) : Exception(message);

/// <summary>
/// Builds the <c>RegFactuSistemaFacturacion</c> message. Amounts, dates and timestamps are formatted by
/// <see cref="VerifactuHashCalculator"/> so the XML matches the hashed text exactly.
/// </summary>
public static class VerifactuXmlBuilder
{
    public static readonly XNamespace Lr =
        "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/SuministroLR.xsd";

    public static readonly XNamespace Sf =
        "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/SuministroInformacion.xsd";

    private static readonly HashSet<string> EuCountries = new(StringComparer.Ordinal)
    {
        "AT", "BE", "BG", "CY", "CZ", "DE", "DK", "EE", "FI", "FR", "GR", "HR", "HU", "IE",
        "IT", "LT", "LU", "LV", "MT", "NL", "PL", "PT", "RO", "SE", "SI", "SK"
    };

    /// <param name="delayed">True when some record is being sent late because an earlier attempt failed.</param>
    public static XElement BuildMessage(VerifactuIssuer issuer, IEnumerable<XElement> records, bool delayed = false)
        => new(Lr + "RegFactuSistemaFacturacion",
            new XAttribute(XNamespace.Xmlns + "sfLR", Lr.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "sf", Sf.NamespaceName),
            new XElement(Lr + "Cabecera",
                new XElement(Sf + "ObligadoEmision",
                    Text("NombreRazon", issuer.Name, 120),
                    Text("NIF", issuer.TaxId)),
                delayed ? new XElement(Sf + "RemisionVoluntaria", Text("Incidencia", "S")) : null),
            records.Select(record => new XElement(Lr + "RegistroFactura", record)));

    public static XElement BuildRecord(
        VerifactuRecordSource source,
        VerifactuIssuer issuer,
        VerifactuSoftware software,
        VatRegime vatRegime = VatRegime.General)
        => source.Record.RecordType == FiscalRecordType.Anulacion
            ? BuildCancellation(source, software)
            : BuildRegistration(source, issuer, software, vatRegime);

    private static XElement BuildRegistration(
        VerifactuRecordSource source,
        VerifactuIssuer issuer,
        VerifactuSoftware software,
        VatRegime vatRegime)
    {
        var (record, invoice) = (source.Record, source.Invoice);
        if (invoice.InvoiceType is InvoiceType.Rectifying or InvoiceType.Substitutive)
        {
            throw new VerifactuRecordException("Rectifying and substitutive invoices cannot be sent to AEAT yet.");
        }

        var typeCode = VerifactuHashCalculator.InvoiceTypeCode(invoice.InvoiceType);
        var issueDate = FiscalTime.ToFiscalDate(invoice.IssueDate);
        var totalTax = invoice.TaxBreakdowns.Sum(b => b.TaxAmount);
        var generatedAt = FiscalTime.ToFiscalTime(record.GeneratedAtUtc);

        EnsureHashMatches(record, VerifactuHashCalculator.ComputeAlta(
            record.IssuerTaxId, invoice.FullNumber, issueDate, typeCode, totalTax, invoice.TotalAmount,
            record.PreviousRecordHash, generatedAt).Hash);

        if (invoice.TaxBreakdowns.Count == 0)
        {
            throw new VerifactuRecordException("The invoice has no tax breakdown.");
        }

        return new XElement(Sf + "RegistroAlta",
            Text("IDVersion", "1.0"),
            new XElement(Sf + "IDFactura",
                Text("IDEmisorFactura", record.IssuerTaxId),
                Text("NumSerieFactura", invoice.FullNumber.Trim()),
                Text("FechaExpedicionFactura", VerifactuHashCalculator.FormatDate(issueDate))),
            Text("RefExterna", record.Id.ToString("N")),
            Text("NombreRazonEmisor", issuer.Name, 120),
            record.ResubmittedAfterRejection ? Text("Subsanacion", "S") : null,
            record.ResubmittedAfterRejection ? Text("RechazoPrevio", "X") : null,
            Text("TipoFactura", typeCode),
            Text("DescripcionOperacion", Describe(invoice), 500),
            invoice.InvoiceType == InvoiceType.Full ? BuildRecipient(invoice.CustomerSnapshot) : null,
            new XElement(Sf + "Desglose",
                invoice.TaxBreakdowns
                    .OrderBy(b => b.TaxType)
                    .ThenBy(b => b.Rate)
                    .Select(b => BuildBreakdown(b, vatRegime))),
            Text("CuotaTotal", VerifactuHashCalculator.FormatAmount(totalTax)),
            Text("ImporteTotal", VerifactuHashCalculator.FormatAmount(invoice.TotalAmount)),
            BuildChaining(source),
            BuildSoftware(software),
            Text("FechaHoraHusoGenRegistro", VerifactuHashCalculator.FormatTimestamp(generatedAt)),
            Text("TipoHuella", "01"),
            Text("Huella", record.RecordHash));
    }

    private static XElement BuildCancellation(VerifactuRecordSource source, VerifactuSoftware software)
    {
        var (record, invoice) = (source.Record, source.Invoice);
        var issueDate = FiscalTime.ToFiscalDate(invoice.IssueDate);
        var generatedAt = FiscalTime.ToFiscalTime(record.GeneratedAtUtc);

        EnsureHashMatches(record, VerifactuHashCalculator.ComputeAnulacion(
            record.IssuerTaxId, invoice.FullNumber, issueDate, record.PreviousRecordHash, generatedAt).Hash);

        return new XElement(Sf + "RegistroAnulacion",
            Text("IDVersion", "1.0"),
            new XElement(Sf + "IDFactura",
                Text("IDEmisorFacturaAnulada", record.IssuerTaxId),
                Text("NumSerieFacturaAnulada", invoice.FullNumber.Trim()),
                Text("FechaExpedicionFacturaAnulada", VerifactuHashCalculator.FormatDate(issueDate))),
            Text("RefExterna", record.Id.ToString("N")),
            record.ResubmittedAfterRejection ? Text("RechazoPrevio", "S") : null,
            BuildChaining(source),
            BuildSoftware(software),
            Text("FechaHoraHusoGenRegistro", VerifactuHashCalculator.FormatTimestamp(generatedAt)),
            Text("TipoHuella", "01"),
            Text("Huella", record.RecordHash));
    }

    private static void EnsureHashMatches(InvoiceFiscalRecord record, string expected)
    {
        if (!string.Equals(record.RecordHash, expected, StringComparison.Ordinal))
        {
            throw new VerifactuRecordException("The fiscal record hash no longer matches the invoice data.");
        }
    }

    private static XElement BuildRecipient(CustomerSnapshot customer)
    {
        if (string.IsNullOrWhiteSpace(customer.TaxId) || string.IsNullOrWhiteSpace(customer.Name))
        {
            throw new VerifactuRecordException("A full invoice needs the customer's name and NIF.");
        }

        var country = customer.Country?.Trim().ToUpperInvariant();
        var taxId = TaxId.Normalize(customer.TaxId);
        XElement identification;
        if (country is not { Length: 2 } || country == "ES")
        {
            identification = Text("NIF", taxId.Length == 11 && taxId.StartsWith("ES", StringComparison.Ordinal) ? taxId[2..] : taxId);
        }
        else
        {
            var isEu = EuCountries.Contains(country);
            var vatPrefix = country == "GR" ? "EL" : country;
            identification = new XElement(Sf + "IDOtro",
                Text("CodigoPais", country),
                Text("IDType", isEu ? "02" : "04"),
                Text("ID", isEu && !taxId.StartsWith(vatPrefix, StringComparison.Ordinal) ? vatPrefix + taxId : taxId));
        }

        return new XElement(Sf + "Destinatarios",
            new XElement(Sf + "IDDestinatario", Text("NombreRazon", customer.Name, 120), identification));
    }

    private static XElement BuildBreakdown(InvoiceTaxBreakdown breakdown, VatRegime vatRegime)
    {
        var tax = breakdown.TaxType switch
        {
            TaxType.IPSI => "02",
            TaxType.IGIC => "03",
            _ => "01"
        };
        var exempt = breakdown.TaxType == TaxType.Exempt;

        return new XElement(Sf + "DetalleDesglose",
            Text("Impuesto", tax),
            // 01 general regime; 20 simplified VAT regime. Other special regimes are not modelled.
            tax == "02" ? null : Text("ClaveRegimen", tax == "01" && vatRegime == VatRegime.Simplified ? "20" : "01"),
            exempt ? Text("OperacionExenta", "E1") : Text("CalificacionOperacion", "S1"),
            exempt ? null : Text("TipoImpositivo", VerifactuHashCalculator.FormatAmount(breakdown.Rate)),
            Text("BaseImponibleOimporteNoSujeto", VerifactuHashCalculator.FormatAmount(breakdown.TaxableBase)),
            exempt ? null : Text("CuotaRepercutida", VerifactuHashCalculator.FormatAmount(breakdown.TaxAmount)));
    }

    private static XElement BuildChaining(VerifactuRecordSource source)
    {
        if (string.IsNullOrEmpty(source.Record.PreviousRecordHash))
        {
            return new XElement(Sf + "Encadenamiento", Text("PrimerRegistro", "S"));
        }

        if (source.Previous is null || source.PreviousInvoice is null)
        {
            throw new VerifactuRecordException("The previous record of the chain was not found.");
        }

        var previousTaxId = string.IsNullOrWhiteSpace(source.Previous.IssuerTaxId)
            ? source.Record.IssuerTaxId
            : source.Previous.IssuerTaxId;

        return new XElement(Sf + "Encadenamiento",
            new XElement(Sf + "RegistroAnterior",
                Text("IDEmisorFactura", previousTaxId),
                Text("NumSerieFactura", source.PreviousInvoice.FullNumber.Trim()),
                Text("FechaExpedicionFactura", VerifactuHashCalculator.FormatDate(FiscalTime.ToFiscalDate(source.PreviousInvoice.IssueDate))),
                Text("Huella", source.Record.PreviousRecordHash)));
    }

    private static XElement BuildSoftware(VerifactuSoftware software)
        => new(Sf + "SistemaInformatico",
            Text("NombreRazon", software.ProducerName, 120),
            Text("NIF", TaxId.Normalize(software.ProducerTaxId)),
            Text("NombreSistemaInformatico", software.SystemName, 30),
            Text("IdSistemaInformatico", software.SystemId),
            Text("Version", software.Version, 50),
            Text("NumeroInstalacion", software.InstallationNumber, 100),
            // The non-VERI*FACTU mode is not implemented; shared by many taxpayers (multi-tenant SaaS).
            Text("TipoUsoPosibleSoloVerifactu", "S"),
            Text("TipoUsoPosibleMultiOT", "S"),
            Text("IndicadorMultiplesOT", "S"));

    private static string Describe(Invoice invoice)
    {
        var description = string.Join(", ", invoice.Lines.Select(l => l.Description.Trim()).Where(d => d.Length > 0));
        return description.Length > 0 ? description : "Venta de bienes y servicios";
    }

    private static XElement Text(string name, string value, int? maxLength = null)
    {
        var clean = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (XmlConvert.IsXmlChar(value[i]))
            {
                clean.Append(value[i]);
            }
            else if (i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], value[i]))
            {
                clean.Append(value[i]).Append(value[++i]);
            }
        }

        var text = clean.ToString();
        if (maxLength is { } limit && text.Length > limit)
        {
            text = text[..(char.IsHighSurrogate(text[limit - 1]) ? limit - 1 : limit)];
        }

        return new XElement(Sf + name, text);
    }
}
