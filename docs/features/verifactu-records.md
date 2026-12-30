# Verifactu fiscal records

[← All features](../FEATURES-ROADMAP.md) · ✅ Done (records only, not sent to AEAT yet)

Tamper-evident record for every issued invoice.

## What is built
- One fiscal record per invoice, chained with the AEAT hash format.
- QR code with the issuer NIF.
- Outbox queue with retries for submission.
- XAdES signing service.

## Next
- Sending records to AEAT is **not implemented**: [#9](09-verifactu-submission.md).

## Related docs
- [POS compliance](../POS-COMPLIANCE.md)
