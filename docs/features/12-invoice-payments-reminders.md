# #12 Invoice payments and reminders

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort M · [issue #134](https://github.com/thinking-brain/opplat/issues/134)

Track what is paid and remind customers who owe money.

## Implementation plan
- [ ] `InvoicePayment` entity and PartiallyPaid/Paid states
- [ ] Manual payment registration endpoint and UI
- [ ] `PaymentReminderPolicy` and reminder worker
- [ ] Public invoice page with token
- [ ] Payment link integration with [#20](20-customer-payments.md)
- [ ] Tests

## Details
- **Data**: `InvoicePayment` (invoice, amount, date, method, reference, source Manual/Bank/Gateway), `PaymentReminderPolicy` (days before/after due, template). States Issued → PartiallyPaid → Paid; overdue is computed.
- **Flow**: public invoice page with "Pay by card"; reminders (e.g. −3, +3, +10 days); mark paid from a bank match ([#16](16-bank-reconciliation.md)).
- **API**: `POST /invoices/{id}/payments`, `POST /invoices/{id}/payment-link`, `GET /public/invoices/{token}`.
