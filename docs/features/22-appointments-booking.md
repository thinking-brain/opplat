# #22 Appointments and public booking

[← All features](../FEATURES-ROADMAP.md) · New · P2 · Phase 3 · Effort L · [issue #144](https://github.com/thinking-brain/opplat/issues/144)

Customers book appointments online.

## Implementation plan
- [ ] `Service`, `Resource`, `Availability`, `Appointment`, `BookingPageSettings` + migration
- [ ] Slot calculation and double-booking prevention (advisory lock per resource)
- [ ] Public booking page
- [ ] Email/SMS reminders and cancel/reschedule links
- [ ] Deposit via [payment link](20-customer-payments.md)
- [ ] Google/Outlook calendar sync (OAuth; two-way later)
- [ ] Tests

## Details
- **Data**: `Service` (duration, price, buffer), `Resource` (staff/room), `Availability` (weekly rules + exceptions).
- **Flow**: `/public/book/{tenant}` shows free slots; optional invoice on completion.
- **Reuse**: the [storefront](storefront.md) host resolution for tenant lookup.
