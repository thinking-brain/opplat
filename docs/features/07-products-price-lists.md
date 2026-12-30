# #7 Services and price lists

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 1 · Effort M · [issue #129](https://github.com/thinking-brain/opplat/issues/129)

Sell services, set several prices and apply discounts.

## Already in place
- [Product catalog](product-catalog.md) and [inventory](inventory.md).

## Implementation plan
- [ ] Add item kind, unit, default tax, cost price, track-inventory flag
- [ ] `PriceList` and per-customer pricing
- [ ] Discount rules
- [ ] Update catalog/inventory endpoints and UI
- [ ] Ensure services skip stock movements
- [ ] Tests

## Details
- **Data**: `ItemKind` (Product/Service/Bundle), unit of measure, default tax rate/type, cost price, multiple `PriceList`s (retail, wholesale, per customer).
- **API**: extend inventory/catalog endpoints; add `/price-lists`.
