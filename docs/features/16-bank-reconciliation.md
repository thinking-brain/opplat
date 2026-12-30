# #16 Bank connection and reconciliation

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 2 · Effort XL · [issue #138](https://github.com/thinking-brain/opplat/issues/138)

Import bank transactions and match them to invoices and expenses.

## Implementation plan
- [ ] Choose aggregator and implement `IBankDataProvider`
- [ ] `BankConnection`, `BankAccount`, `BankTransaction`, `ReconciliationMatch`, `MatchRule` + migration
- [ ] CSV and Norma 43 import fallback
- [ ] Auto-matching engine with confidence scores
- [ ] `BankSyncWorker` and consent renewal notifications
- [ ] `BankingPage` with reconciliation inbox
- [ ] Encrypted token storage and DPIA
- [ ] Tests

## Details
- **Provider**: PSD2 aggregator (e.g. GoCardless Bank Account Data, Tink, Salt Edge); Norma 43 (AEB) or CSV fallback.
- **Matching**: amount, reference, counterparty and date window; learned rules; user confirmation; split and partial matches.
- **Infra**: daily and manual sync; consent renewal every 90 days.
- **UI**: accounts, transactions, "to reconcile" inbox, match dialog.
