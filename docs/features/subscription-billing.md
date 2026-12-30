# Subscription plans and billing

[← All features](../FEATURES-ROADMAP.md) · ✅ Done

Businesses pay for Opplat with a card on a monthly or annual plan.

## What is built
- Plans with limits; change or cancel the subscription.
- Redsys card setup, saved payment methods and signed webhook.
- Automatic renewal with retries after 1, 3 and 7 days, then cancellation.
- Payment history, invoice PDF download and email.
- UI: `BillingPage`, `PaymentMethodsPage`, `SubscriptionChangePage`.

## Known gaps
- A downgrade is not blocked when the business has more users than the new plan allows: [#2](02-roles-permissions-seats.md).

## Related docs
- [Redsys integration guide](../redsys_net_integration_guide.md)
