# #14 Expenses and supplier invoices

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort L · [issue #136](https://github.com/thinking-brain/opplat/issues/136)

Record costs with their receipts and tax deductibility.

## Implementation plan
- [ ] `Expense`, `ExpenseLine`, `ExpenseCategory`, `MileageClaim`, `RecurringExpense` + migration
- [ ] Deductibility presets and IVA/IRPF rules
- [ ] Intra-EU and reverse-charge handling
- [ ] `/expenses` CRUD, import and attachments
- [ ] `ExpensesPage` and quick-add
- [ ] Tenant inbox email for forwarded supplier invoices
- [ ] Tests

## Details
- **Data**: `Expense` (supplier, date, number, base, tax breakdown, total, IRPF withholding, deductible %, category, payment method, status Draft/Posted/Paid, attachments); `ExpenseCategory` (code, deductibility defaults, PGC account).
- **Rules**: presets for autónomos (vehicle 50%, home office), IVA deductibility flag, IRPF withholding on professional invoices (7/15%).
- **API**: `/expenses`, `POST /expenses/import`, `POST /expenses/{id}/attachments`.
- **UI**: quick-add from the phone camera ([#26](26-pwa-i18n.md)).
- **Acceptance**: totals by category and period feed taxes ([#17](17-tax-estimators.md)) and reports ([#24](24-dashboards-reporting.md)).
