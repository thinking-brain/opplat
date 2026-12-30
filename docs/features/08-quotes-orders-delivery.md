# #8 Quotes, orders and delivery notes

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort L · [issue #130](https://github.com/thinking-brain/opplat/issues/130)

Turn a quote into an order, a delivery note and an invoice.

## Implementation plan
- [ ] `SalesDocument`, `SalesDocumentLine`, `SalesDocumentLink` + gapless counters per type
- [ ] Quote lifecycle (draft, sent, accepted, rejected, expired)
- [ ] Convert to order/delivery note/invoice via `IInvoiceIssuingService`, including partial invoicing
- [ ] Public acceptance page with token
- [ ] PDF templates and email sending
- [ ] `QuotesPage` and editor in React
- [ ] Tests

## Details
- **Data**: `SalesDocument` (type Quote/Order/DeliveryNote, number from an `InvoiceCounter`-style counter, contact snapshot, validity date, status, totals, terms); `SalesDocumentLink` (source → target).
- **Statuses**: Quote: Draft → Sent → Accepted/Rejected/Expired. Order: Open → PartiallyInvoiced → Closed.
- **Flows**: acceptance link with optional typed-name/IP/timestamp signature; one-click convert to invoice; deposits and milestones.
- **API**: `/quotes`, `/orders`, `/delivery-notes`, `POST /quotes/{id}/send|accept|convert`, public `GET/POST /public/quotes/{token}`.
- **Infra**: PDF with the existing QuestPDF renderer and a shared template base; email via MailKit.
