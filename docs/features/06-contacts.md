# #6 Customers and suppliers

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 1 · Effort M · [issue #128](https://github.com/thinking-brain/opplat/issues/128)

One contact list with validation and history.

## Already in place
- `Customer` entity used by invoicing snapshots.

## Implementation plan
- [ ] `Contact` entity (customer/supplier flags, addresses, people, payment terms, tax treatment) + migration from `Customer`
- [ ] Spanish NIF/NIE/CIF checksum and EU VIES validation
- [ ] `/contacts` CRUD, search, timeline endpoints
- [ ] CSV import with dry run
- [ ] `ContactsPage`, detail view, quick-create from invoice form
- [ ] Tests

## Details
- **Fields**: type flags, multiple addresses and people, payment terms, default tax treatment (IVA, exempt, intra-EU, reverse charge), default payment method/IBAN, tags, notes, credit limit.
- **API**: `/contacts`, `POST /contacts/import`, `GET /contacts/{id}/timeline` (invoices, quotes, payments, emails).
- **Migration**: map `Customer` rows to `Contact`; keep invoice `CustomerSnapshot` unchanged.
