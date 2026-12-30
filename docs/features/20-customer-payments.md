# #20 Payment links and SEPA

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 2 · Effort L · [issue #142](https://github.com/thinking-brain/opplat/issues/142)

Let customers pay invoices and quotes online or by direct debit.

## Already in place
- [Store card payments](store-card-payments.md) with each business's own Redsys merchant account.
- Redsys for [subscription billing](subscription-billing.md) and the POS terminal abstraction.

## Implementation plan
- [x] Decide payment model: each business uses its own Redsys merchant account
- [x] Tenant payment settings and secret storage (store settings)
- [ ] Redsys payment links for invoices/quotes
- [x] Online store shopper card payments
- [ ] SEPA mandates and pain.008 generation
- [x] Webhook signature verification and idempotency (store)
- [ ] Tests for payment links and SEPA

## Details
- **SEPA**: `SepaMandate` and pain.008 files for [recurring invoices](11-recurring-invoices.md).
- **Bizum** via Redsys where available.
- **Security**: card numbers never reach the backend.
