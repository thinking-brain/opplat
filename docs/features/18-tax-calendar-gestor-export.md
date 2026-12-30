# #18 Deadlines calendar and gestor export

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 2 · Effort M · [issue #140](https://github.com/thinking-brain/opplat/issues/140)

Tax due dates with reminders, and one export pack for the accountant.

## Implementation plan
- [ ] Calendar generation by regime and periodicity
- [ ] Reminder events through [notifications](03-notifications.md)
- [ ] `POST /exports/gestor-pack` (invoice PDFs, expense files, CSV ledgers, VAT books)
- [ ] Accountant role access ([#2](02-roles-permissions-seats.md))
- [ ] UI calendar and export page

## Details
- **Calendar**: quarterly 1–20 April/July/October and 1–30 January, plus annual dates.
- **Export pack**: issued invoice PDFs, expense attachments, CSV ledgers, VAT books per period, bank statements.
- **API**: `GET /tax/calendar`, `POST /exports/gestor-pack?from&to`.
