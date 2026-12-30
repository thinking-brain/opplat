# #21 Projects and time tracking

[← All features](../FEATURES-ROADMAP.md) · New · P2 · Phase 3 · Effort L · [issue #143](https://github.com/thinking-brain/opplat/issues/143)

Track time per project and invoice it.

## Implementation plan
- [ ] `Project`, `Task`, `TimeEntry` + migration
- [ ] Timer and weekly timesheet UI
- [ ] Invoice draft from unbilled time
- [ ] Project profitability report
- [ ] Tests

## Details
- **Data**: `Project` (contact, budget, rate, status), `TimeEntry` (user, project, duration, billable, invoiced), project expense link.
- **Profitability**: revenue − expenses − time cost.
- **API**: `/projects`, `/time-entries`, `POST /projects/{id}/invoice-draft`.
