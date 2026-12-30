# #1 Onboarding wizard and business profile

[← All features](../FEATURES-ROADMAP.md) · Partial · P0 · Phase 0 · Effort M · [issue #123](https://github.com/thinking-brain/opplat/issues/123)

Guided first-run setup and one business profile used by invoices, PDFs and tax estimates.

## Already in place
- `TenantFiscalSettings`: legal name, NIF, address, contact data, sector, series, invoicing mode.
- [Self-registration](tenant-registration.md).

## Gaps
No logo, IBAN or tax-regime fields, and no guided setup.

## Implementation plan
- [ ] Extend `TenantFiscalSettings` (logo file, IBAN, VAT regime, IRPF method, tax periodicity, company type) + migration
- [x] Persist the email/phone/website fields bound by `InvoiceSettingsPage`
- [ ] Add `TenantOnboardingState` and `GET /onboarding`, `POST /onboarding/steps/{step}`
- [ ] Build `OnboardingPage` wizard and progress banner on `HomePage`
- [x] Read issuer data (legal name, NIF, address) from the profile in invoice PDFs and Verifactu
- [ ] Unit tests for settings upsert and onboarding progress

## Details
- **Wizard steps**: legal type (autónomo / SL), NIF, fiscal address, IVA regime, IRPF method, series, logo, bank account/IBAN.
- **Data**: add LogoFileId, Iban, VatRegime `General|Simplified|RecargoEquivalencia|Exempt`, IrpfMethod `Direct|Objective`, TaxPeriodicity `Quarterly|Monthly`, CompanyType. Add `TenantOnboardingState` (steps completed).
- **API**: extend `GET/PUT /invoicing/settings`; add `GET /onboarding`, `POST /onboarding/steps/{step}`.
- **Acceptance**: invoices, PDFs and tax estimators read all issuer data from one profile; the wizard is resumable.
