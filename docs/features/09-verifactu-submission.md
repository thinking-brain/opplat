# #9 AEAT Verifactu submission

[← All features](../FEATURES-ROADMAP.md) · Partial · **P0 (legal)** · Phase 0 · Effort L · [issue #131](https://github.com/thinking-brain/opplat/issues/131)

Send fiscal records to the Spanish tax agency.

## Deadlines
Corporate income tax payers 2027-01-01, others 2027-07-01 (RDL 15/2025). This is the critical path.

## Already in place
- [Fiscal records](verifactu-records.md): hash chain, QR, outbox worker.
- `VerifactuSubmissionClient` throws `NotImplementedException`.

## Implementation plan
- [ ] Build `RegistroAlta` / `RegistroAnulacion` XML from `InvoiceFiscalRecord`
- [ ] SOAP envelope + client certificate (mTLS); decide and document the certificate model (per-tenant representation or producer)
- [ ] Parse the AEAT response (CSV, per-record status, error codes) and map to Accepted / AcceptedWithErrors / Rejected
- [ ] Respect AEAT flow-control wait times
- [ ] `SistemaInformatico` block (producer NIF, software name/version, installation id) and responsible declaration
- [x] Use the issuer NIF from `TenantFiscalSettings` in the QR payload
- [ ] Encrypted certificate storage (Key Vault or secret store, never in clear in the DB)
- [ ] Pre-production AEAT testing + integration tests behind a flag
- [ ] Resubmit action and fiscal status chip in `InvoicesPage`

## Related docs
- [POS compliance](../POS-COMPLIANCE.md)
- [Invoicing implementation plan](../INVOICING-IMPLEMENTATION-PLAN.md)
