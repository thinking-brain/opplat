# #17 VAT/IRPF estimators and tax model data

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 2 · Effort XL · [issue #139](https://github.com/thinking-brain/opplat/issues/139)

Show how much tax to pay, box by box. Data preparation only in v1, no filing.

## Implementation plan
- [ ] `TaxPeriod`, `TaxModelSnapshot`, `TaxFiling` + migration
- [ ] Aggregation engine for issued invoices and expenses
- [ ] Model 303 and 130/131 calculation
- [ ] Models 111, 115, 347, 349, 390
- [ ] Year-versioned rules with golden-file tests reviewed by an accountant
- [ ] Summary UI with drill-down, PDF and CSV output
- [ ] Estimate disclaimer in UI

## Details
- **Models**: 303 (quarterly IVA), 390 (annual summary), 130/131 (quarterly IRPF), 111 (withholdings), 115 (rent withholding), 347 (annual operations > 3,005.06 €), 349 (intra-EU).
- **Logic**: aggregate issued invoices and [expenses](14-expenses.md) per period; apply regime, deductible %, prorata; model 130 = 20% of cumulative net income minus previous payments and withholdings.
- **Data**: `TaxPeriod` (model, year, period, status), `TaxModelSnapshot` (boxes JSON, version), `TaxFiling` (reference, date, amount, attachment).
- **Later**: AEAT TXT format and direct filing with certificate ([#27](27-later.md)).
- **Safeguards**: show assumptions and a "review with your gestor" disclaimer.
