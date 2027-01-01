# #9 AEAT Verifactu submission

[← All features](../FEATURES-ROADMAP.md) · Partial · **P0 (legal)** · Phase 0 · Effort L · [issue #131](https://github.com/thinking-brain/opplat/issues/131)

Send fiscal records to the Spanish tax agency.

## Deadline
[RDL 43/2026](https://www.boe.es/buscar/doc.php?id=BOE-A-2026-24701), [validated by Congress](https://www.boe.es/buscar/doc.php?id=BOE-A-2026-27040) on 2026-12-22, moved the deadline for all taxpayers to the end of the last e-invoicing period of RD 238/2026 (reported as **2028-10-06**). It replaces the 2027 dates of RDL 15/2025.

## How it works
- Each business uploads its own certificate (.pfx/.p12) in the fiscal settings. It is encrypted with ASP.NET Data Protection before it is stored. Opplat submitting as representative with its own certificate is not built.
- `VerifactuSubmissionWorker` sends each tenant's pending records in one message, in chain order, and waits as long as AEAT asks.
- Records are validated against the [official schemas](../../src/Opplat.Infrastructure/Services/Invoicing/Verifactu/Schemas/README.md) before sending.
- Communication failures are retried indefinitely, at least hourly. A record is rejected only when AEAT or the schema refuses it.
- The invoices page shows the AEAT status and lets a user send a failed record again.
- Only tenants in the central catalog are processed.

## Configuration
| Setting | Meaning |
|---|---|
| `VerifactuSubmission:Enabled` | `false` by default: nothing is sent |
| `VerifactuSubmission:Environment` | `Test` (AEAT pre-production) or `Production` |
| `VerifactuSubmission:EndpointUrl` | Optional override, e.g. the `www10` host for seal certificates |
| `VerifactuSubmission:Producer:Name` / `TaxId` | Software producer; defaults to the platform fiscal data in the admin portal |
| `VerifactuSubmission:SystemId` | Two-character system code |
| `DataProtection:KeysPath` | Folder for the encryption keys. Must survive redeploys and be shared by all replicas, or certificates must be uploaded again |

## Implementation plan
- [x] Build `RegistroAlta` / `RegistroAnulacion` XML from `InvoiceFiscalRecord`
- [x] SOAP envelope + client certificate (mTLS); certificate model: one per tenant
- [x] Parse the AEAT response (CSV, per-record status, error codes) and map to Accepted / AcceptedWithErrors / Rejected
- [x] Respect AEAT flow-control wait times
- [x] `SistemaInformatico` block (producer NIF, software name/version, installation id)
- [ ] Responsible declaration: [draft](verifactu-declaracion-responsable.md) to complete, review and show in the app
- [x] Use the issuer NIF from `TenantFiscalSettings` in the QR payload
- [x] Encrypted certificate storage
- [x] Integration tests behind a flag
- [ ] Test against AEAT pre-production with a real certificate
- [x] Resubmit action and fiscal status chip in `InvoicesPage`

## Before going live
- **Nothing has been sent to AEAT yet.** Tests use the official schemas and a fake server.
- Resending a rejected record sends the same record, flagged as a correction. Confirm with AEAT or an adviser whether a new chained record is required. Wrong invoice data can only be fixed with a rectifying invoice ([#10](10-rectifying-invoices.md)).
- Annulment records can be built and sent, but nothing creates them yet. The unique index on `InvoiceFiscalRecord.InvoiceId` must change in #10 so an invoice can have both records.
- Rectifying and substitutive invoices are refused until #10.
- Only IVA (general and simplified regimes), IGIC, IPSI and plain exemptions are mapped. Equivalence surcharge and other special regimes are not.
- The Data Protection keys are stored unencrypted on disk; in production protect them with Key Vault or an encrypted volume.

## Optional tests
| Variable | Runs |
|---|---|
| `OPPLAT_TEST_POSTGRES` (server connection string) | Issue and submit against real PostgreSQL |
| `VERIFACTU_PREPROD_PFX`, `_PASSWORD`, `_NIF`, `_NAME` | A real submission to AEAT pre-production |

## Related docs
- [POS compliance](../POS-COMPLIANCE.md)
- [Invoicing implementation plan](../INVOICING-IMPLEMENTATION-PLAN.md)
