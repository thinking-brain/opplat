# #11 Recurring invoices

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort M · [issue #133](https://github.com/thinking-brain/opplat/issues/133)

Issue repeating invoices automatically.

## Implementation plan
- [ ] `RecurringInvoiceTemplate` and `RecurringInvoiceRun` + migration
- [ ] `RecurringInvoiceWorker` with idempotency per template and period
- [ ] CRUD, pause/resume, run-now endpoints
- [ ] Auto-send and auto-charge options
- [ ] React management UI
- [ ] Tests for month-end and retries

## Details
- **Data**: template (contact, lines, frequency, interval, start/end, next run, auto-send, auto-charge, status) and run log.
- **Infra**: worker issues through `IInvoiceIssuingService`; idempotency key = template + period.
- **API**: `/recurring-invoices`.
- **Edge cases**: end of month, price changes with effective date, retry failed issuing, optional holiday shift.
