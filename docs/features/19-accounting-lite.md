# #19 Accounting-lite ledger

[← All features](../FEATURES-ROADMAP.md) · New · P2 · Phase 2 · Effort L · [issue #141](https://github.com/thinking-brain/opplat/issues/141)

Accounting books generated from invoices, expenses and payments. Not a full ERP.

## Implementation plan
- [ ] `Account`, `JournalEntry`, `JournalLine` + migration
- [ ] Automatic posting rules
- [ ] Period close and immutability
- [ ] VAT books, journal, ledger and trial balance reports
- [ ] Export to Contasol/A3 formats and CSV
- [ ] Tests

## Details
- **Chart**: simplified PGC PYMES set.
- **Reports**: libro registro de facturas emitidas/recibidas, libro diario, mayor, balance de sumas y saldos.
- **Rule**: closed periods are immutable; corrections use new entries.
