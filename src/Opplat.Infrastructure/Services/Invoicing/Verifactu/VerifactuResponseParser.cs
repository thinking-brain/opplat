using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

public enum VerifactuLineStatus
{
    Accepted,
    AcceptedWithErrors,
    Rejected
}

public sealed record VerifactuLineResult(
    string? ExternalReference,
    string InvoiceNumber,
    VerifactuLineStatus Status,
    int? ErrorCode,
    string? ErrorDescription,
    string RawXml);

/// <param name="Wait">Seconds AEAT asks the sender to wait before the next submission.</param>
public sealed record VerifactuResponse(string? Csv, TimeSpan? Wait, IReadOnlyList<VerifactuLineResult> Lines);

/// <summary>The submission as a whole failed (SOAP fault or unreadable reply); no record was processed.</summary>
public sealed class VerifactuSubmissionException(string message, Exception? inner = null) : Exception(message, inner);

public static class VerifactuResponseParser
{
    public static VerifactuResponse Parse(string soap)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(soap);
        }
        catch (XmlException ex)
        {
            throw new VerifactuSubmissionException("AEAT did not answer with XML. Check that the certificate is accepted.", ex);
        }

        var fault = Find(document.Root, "Fault");
        if (fault is not null)
        {
            throw new VerifactuSubmissionException($"AEAT SOAP fault: {Value(fault, "faultstring") ?? fault.Value}");
        }

        var response = Find(document.Root, "RespuestaRegFactuSistemaFacturacion")
            ?? throw new VerifactuSubmissionException("AEAT answered with an unexpected document.");

        var wait = int.TryParse(Value(response, "TiempoEsperaEnvio"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : (TimeSpan?)null;

        var lines = response.Elements()
            .Where(e => e.Name.LocalName == "RespuestaLinea")
            .Select(ParseLine)
            .ToList();

        return new VerifactuResponse(Value(response, "CSV"), wait, lines);
    }

    private static VerifactuLineResult ParseLine(XElement line)
    {
        var state = Value(line, "EstadoRegistro");
        var errorCode = ParseCode(Value(line, "CodigoErrorRegistro"));
        var description = Value(line, "DescripcionErrorRegistro");

        var status = state switch
        {
            "Correcto" => VerifactuLineStatus.Accepted,
            "AceptadoConErrores" => VerifactuLineStatus.AcceptedWithErrors,
            _ => VerifactuLineStatus.Rejected
        };

        // A resend of a record AEAT already stored (e.g. after a crash before saving) is not a failure.
        var duplicate = Find(line, "RegistroDuplicado");
        if (status == VerifactuLineStatus.Rejected && duplicate is not null)
        {
            var isCancellation = Value(Find(line, "Operacion"), "TipoOperacion") == "Anulacion";
            status = (Value(duplicate, "EstadoRegistroDuplicado"), isCancellation) switch
            {
                ("Correcta", false) => VerifactuLineStatus.Accepted,
                ("AceptadaConErrores", false) => VerifactuLineStatus.AcceptedWithErrors,
                ("Anulada", true) => VerifactuLineStatus.Accepted,
                _ => VerifactuLineStatus.Rejected
            };
        }

        return new VerifactuLineResult(
            Value(line, "RefExterna"),
            Value(Find(line, "IDFactura"), "NumSerieFactura") ?? string.Empty,
            status,
            errorCode,
            description,
            line.ToString(SaveOptions.DisableFormatting));
    }

    private static int? ParseCode(string? value)
        => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) ? code : null;

    private static XElement? Find(XElement? parent, string localName)
        => parent?.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == localName);

    private static string? Value(XElement? parent, string localName)
        => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value;
}
