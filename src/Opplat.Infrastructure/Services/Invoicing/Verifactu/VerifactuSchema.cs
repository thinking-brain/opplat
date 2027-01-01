using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace Opplat.Infrastructure.Services.Invoicing.Verifactu;

/// <summary>Validates documents against the embedded AEAT schemas, without any network access.</summary>
public static class VerifactuSchema
{
    private static readonly Lazy<XmlSchemaSet> Schemas = new(Load);

    public static IReadOnlyList<string> Validate(XElement element)
    {
        var errors = new List<string>();
        new XDocument(element).Validate(Schemas.Value, (_, args) => errors.Add(args.Message));
        return errors;
    }

    private static XmlSchemaSet Load()
    {
        var set = new XmlSchemaSet { XmlResolver = null };
        foreach (var name in new[] { "xmldsig-stub.xsd", "SuministroInformacion.xsd", "SuministroLR.xsd", "RespuestaSuministro.xsd" })
        {
            var assembly = typeof(VerifactuSchema).Assembly;
            var resource = assembly.GetManifestResourceNames().Single(r => r.EndsWith("." + name, StringComparison.Ordinal));
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            set.Add(XmlSchema.Read(reader, null)!);
        }

        set.Compile();
        return set;
    }
}
