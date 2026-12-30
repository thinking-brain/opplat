using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Opplat.Infrastructure.Services.Billing;

/// <summary>
/// Renders the subscription-invoice PDF shared by every <c>IPaymentGatewayService</c>
/// implementation (Mock, Redsys, ...), since none of them proxy a gateway-hosted invoice PDF.
/// </summary>
public static class SubscriptionInvoicePdfRenderer
{
    static SubscriptionInvoicePdfRenderer()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public static byte[] Render(SubscriptionInvoiceDocument document)
    {
        var periodLabel = $"{document.PeriodStart:dd MMM yyyy} – {document.PeriodEnd:dd MMM yyyy}";
        var issuer = document.Issuer;
        var opplatCompanyName = string.IsNullOrWhiteSpace(issuer.CompanyName) ? "Opplat" : issuer.CompanyName;
        var recipient = document.Recipient;

        string FormatCurrency(decimal amount) => $"{amount:0.00} {document.Currency}";

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(style => style.FontSize(10));

                page.Content().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text(opplatCompanyName.ToUpperInvariant()).Bold().FontSize(20);
                            c.Item().Text("Subscription Invoice").FontSize(11);
                            c.Item().Text("B2B billing document").FontSize(9).FontColor(Colors.Grey.Darken2);
                        });

                        row.ConstantItem(250).Column(c =>
                        {
                            c.Item().AlignRight().Text("Invoice").Bold().FontSize(16);
                            c.Item().AlignRight().Text(document.InvoiceId).FontSize(8);
                            c.Item().AlignRight().Text($"Issued {document.IssuedAt:dd MMM yyyy}").FontSize(9);
                        });
                    });

                    col.Item().PaddingVertical(16).LineHorizontal(0.5f);

                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Billed to").Bold();
                            c.Item().Text(recipient.Name);
                            if (!string.IsNullOrWhiteSpace(recipient.TaxId)) c.Item().Text($"Tax ID: {recipient.TaxId}");
                            if (!string.IsNullOrWhiteSpace(recipient.Address)) c.Item().Text(recipient.Address);
                            if (!string.IsNullOrWhiteSpace(recipient.Country)) c.Item().Text(recipient.Country);
                            if (!string.IsNullOrWhiteSpace(recipient.Email)) c.Item().Text(recipient.Email);
                            c.Item().PaddingTop(6).Text($"Tenant: {document.TenantIdentifier}");
                            c.Item().Text($"Billing period: {periodLabel}");
                        });

                        row.ConstantItem(180).Column(c =>
                        {
                            c.Item().Text("Company details").Bold();
                            c.Item().Text(opplatCompanyName);
                            if (!string.IsNullOrWhiteSpace(issuer.TaxId)) c.Item().Text($"Tax ID: {issuer.TaxId}");
                            if (!string.IsNullOrWhiteSpace(issuer.Address)) c.Item().Text(issuer.Address);
                            if (!string.IsNullOrWhiteSpace(issuer.Country)) c.Item().Text(issuer.Country);
                            if (!string.IsNullOrWhiteSpace(issuer.Email)) c.Item().Text(issuer.Email);
                            if (!string.IsNullOrWhiteSpace(issuer.Phone)) c.Item().Text(issuer.Phone);
                            if (!string.IsNullOrWhiteSpace(issuer.Website)) c.Item().Text(issuer.Website);
                        });
                    });

                    col.Item().PaddingVertical(16).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text("Description").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignCenter().Text("Qty").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(4).AlignRight()
                                .Text(document.VatRate > 0 ? "Amount (VAT incl.)" : "Amount").Bold();
                        });

                        foreach (var line in document.Lines)
                        {
                            table.Cell().Padding(4).Text(line.Description);
                            table.Cell().Padding(4).AlignCenter().Text("1");
                            table.Cell().Padding(4).AlignRight().Text(FormatCurrency(line.Amount));
                        }
                    });

                    col.Item().PaddingTop(14).LineHorizontal(0.5f);

                    col.Item().AlignRight().Column(c =>
                    {
                        c.Item().Text($"Taxable base: {FormatCurrency(document.TaxableBase)}");
                        c.Item().Text($"VAT ({document.VatRate:0.##}%): {FormatCurrency(document.VatAmount)}");
                        c.Item().Text($"Total: {FormatCurrency(document.Total)}").Bold().FontSize(12);
                    });

                    col.Item().PaddingTop(16).Text("This invoice was generated by Opplat for the active subscription period.").FontSize(9).FontColor(Colors.Grey.Darken2);
                });
            });
        }).GeneratePdf();
    }
}
