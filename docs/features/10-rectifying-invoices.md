# #10 Rectifying and substitutive invoices

[← All features](../FEATURES-ROADMAP.md) · Partial · **P0** · Phase 0 · Effort M · [issue #132](https://github.com/thinking-brain/opplat/issues/132)

Correct or replace issued invoices legally (R1–R5, F3).

## Already in place
- Enum values R1–R5 and F3 are reserved.
- Invoices with a fiscal record cannot be cancelled.

## Implementation plan
- [ ] `CreateRectifyingInvoiceCommand` (by differences / substitution) with reason codes
- [ ] F3 substitution of a simplified invoice
- [ ] POS refund flow via R5
- [ ] Cancellation via `RegistroAnulacion` where allowed
- [ ] EF interceptor + DB trigger blocking UPDATE/DELETE on issued invoices and fiscal records
- [ ] UI actions: Rectify on invoices, Refund in POS
- [ ] Tests

## Details
- Link to the original invoice, mandatory reason code, negated tax breakdown.
- F3 when a customer asks for a full invoice after a simplified one.
- The immutability guard is a go-live blocker in [POS compliance](../POS-COMPLIANCE.md).
