# Subscription plans and billing

[← All features](../FEATURES-ROADMAP.md) · ✅ Done

Businesses pay for Opplat with a card on a monthly or annual plan.

## What is built
- Plans with limits; change or cancel the subscription.
- Redsys card setup, saved payment methods and signed webhook.
- Automatic renewal with retries after 1, 3 and 7 days, then cancellation.
- Payment history, invoice PDF download and email.
- UI: `BillingPage`, `PaymentMethodsPage`, `SubscriptionChangePage`.

## Invoice data
- **Billed to**: the [business profile](01-onboarding-business-profile.md) (legal name, NIF, address, country, email); the business name if the profile is empty.
- **Issuer**: saved by the operator in the [admin portal](admin-portal.md) under **Datos fiscales** (legal name, tax ID, address, country, email, phone, website). Until then, the optional `OpplatLegal` settings are used. Empty values are not printed.
- **VAT**: amounts charged include VAT. Spanish businesses see it split out at the rate saved with the issuer data (default 21); other countries show 0.
- **Lines**: each add-on charge, or the plan subscription.

## Known gaps
- A downgrade is not blocked when the business has more users than the new plan allows: [#2](02-roles-permissions-seats.md).
- Not yet a legal invoice: the number is the payment reference, not a sequential series, and the data is read when the PDF is downloaded instead of being frozen at issue.
- No reverse-charge wording for businesses outside Spain.

## Related docs
- [Redsys integration guide](../redsys_net_integration_guide.md)
