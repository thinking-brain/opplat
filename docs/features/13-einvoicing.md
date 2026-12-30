# #13 E-invoicing (Facturae, B2B)

[← All features](../FEATURES-ROADMAP.md) · Partial · P2 · Phase 3 · Effort L · [issue #135](https://github.com/thinking-brain/opplat/issues/135)

Electronic invoices for public administration and business customers.

## Already in place
- XAdES signing service (`XadesInvoiceSigningService`).

## Implementation plan
- [ ] `IInvoiceFormatExporter` strategy (PDF, Facturae, UBL)
- [ ] Facturae 3.2.x XML export
- [x] XAdES signing service
- [ ] FACe submission helper
- [ ] B2B format adapter once regulation is final
- [ ] Tests with sample validators

## Details
- **Facturae**: signed XML for public-administration customers (FACe upload).
- **B2B** (Ley Crea y Crece): follow the regulatory timetable.
