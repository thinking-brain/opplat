# #24 Dashboards, P&L and cash-flow forecast

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 2 · Effort L · [issue #146](https://github.com/thinking-brain/opplat/issues/146)

See how the business is doing and what cash is coming.

## Implementation plan
- [ ] Aggregation views/jobs for KPIs
- [ ] P&L and aged receivables reports
- [ ] Cash-flow forecast from open documents and tax deadlines
- [ ] `DashboardPage` with Recharts and date comparison
- [ ] CSV/XLSX/PDF export
- [ ] Tests

## Details
- **KPIs**: revenue, expenses, profit, VAT and IRPF estimates, receivables/payables, overdue, top customers/products.
- **Forecast**: opening bank balance + expected receipts − expected payments.
- **Infra**: read-optimized views or materialized aggregates refreshed by a worker; no heavy OLTP queries.
