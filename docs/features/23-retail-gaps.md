# #23 Retail production gaps

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 3 · Effort XL · [issue #145](https://github.com/thinking-brain/opplat/issues/145)

What the POS and online store still need for production.

## Already in place
- [Inventory](inventory.md), [POS](point-of-sale.md), [online store](online-store-addon.md), [storefront](storefront.md), [card payments](store-card-payments.md), [shopper accounts](shopper-accounts.md).

## Implementation plan
- [x] Public storefront with host-based tenant resolution
- [x] Shopper card payments
- [ ] Azure Blob image storage + CDN
- [ ] Production domain registrar integration and certificates
- [ ] Store email notifications (orders, receipts, traffic limits, suspension)
- [ ] Review `ProductForSale` tax rate

## Other open items
From [online store open items](../ONLINE-STORE-PLAN-CHARGES.md#open-items):
- [ ] Refunds from the admin panel
- [ ] Email/password sign-in and account recovery for shoppers
- [ ] Per-business social sign-in client ids
- [ ] Merchant-initiated charges on saved cards
- [ ] VAT lines and fiscal invoices for add-on charges
- [ ] Shared traffic meter across API replicas

POS invoice immutability is tracked in [#10](10-rectifying-invoices.md).
