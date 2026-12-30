# #15 Receipt OCR

[← All features](../FEATURES-ROADMAP.md) · New · P2 · Phase 2 · Effort M · [issue #137](https://github.com/thinking-brain/opplat/issues/137)

Pre-fill an expense from a photo or PDF of a receipt.

## Implementation plan
- [ ] `IReceiptExtractor` with Azure AI Document Intelligence implementation
- [ ] Background extraction job and draft expense creation
- [ ] Per-field confidence and confirmation UI
- [ ] Per-plan OCR quota
- [ ] Tests with sample receipts

## Details
- **Model**: prebuilt receipt/invoice models; the user always confirms; manual entry as fallback.
- **Flow**: upload → background extraction → pre-filled draft ([#14](14-expenses.md)) → confirm.
- **Cost control**: monthly quota per plan.
