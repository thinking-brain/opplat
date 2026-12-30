# #25 Public API, webhooks and import/export

[← All features](../FEATURES-ROADMAP.md) · New · P2 · Phase 3 · Effort M · [issue #147](https://github.com/thinking-brain/opplat/issues/147)

Connect Opplat with other tools.

## Implementation plan
- [ ] API keys (hashed, scoped, rate limited, plan-gated)
- [ ] `WebhookEndpoint`/`WebhookDelivery` with HMAC and retries with backoff
- [ ] Event catalogue (invoice.issued, payment.received, contact.created, appointment.created)
- [ ] CSV/XLSX import wizards with mapping and dry run (contacts, products, expenses)
- [ ] Automation connector (Zapier/Make) after webhooks are stable

## Details
- OpenAPI is already published through Scalar.
- Include migration helpers from other tools.
