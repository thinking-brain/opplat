# #1 Onboarding wizard and business profile

[← All features](../FEATURES-ROADMAP.md) · Partial · P0 · Phase 0 · Effort M · [issue #123](https://github.com/thinking-brain/opplat/issues/123)

Guided first-run setup and one business profile used by invoices, PDFs and tax estimates.

## Already in place
- `TenantFiscalSettings` is the business profile: legal name, NIF, address, contact data, sector, series, invoicing mode, company type, VAT regime, IRPF method, tax periodicity, IBAN and logo.
- [Self-registration](tenant-registration.md).
- Setup wizard (`/onboarding`) with a progress banner on the home page, for TenantAdmin only.

## Gaps
[Tax estimators](17-tax-estimators.md) don't exist yet; they must read the regime, IRPF method and periodicity from this profile.

## Implementation plan
- [x] Extend `TenantFiscalSettings` (logo file, IBAN, VAT regime, IRPF method, tax periodicity, company type) + migration
- [x] Persist the email/phone/website fields bound by `InvoiceSettingsPage`
- [x] Add `TenantOnboardingState` and `GET /onboarding`, `POST /onboarding/steps/{step}`
- [x] Build `OnboardingPage` wizard and progress banner on `HomePage`
- [x] Read issuer data (legal name, NIF, address) from the profile in invoice PDFs and Verifactu
- [x] Unit tests for settings upsert and onboarding progress

## How it works

### Wizard steps
| Step key | Saves | Done when |
|---|---|---|
| `legal-type` | `companyType` (`Autonomo`, `SociedadLimitada`) | a type is set |
| `tax-id` | `legalName`, `taxId` | both are filled |
| `address` | `fiscalAddress`, `country` (default `ES`) | the address is filled |
| `vat` | `vatRegime`, `taxPeriodicity` | the step was confirmed |
| `irpf` (not shown for an SL) | `irpfMethod` | a method is set |
| `series` | `defaultSeries` (max. 10 characters) | a series is set |
| `logo` (optional) | nothing; upload with the logo endpoint | a logo exists or the step was passed |
| `bank` (optional) | `iban` (blank keeps the current one) | an IBAN exists or the step was passed |

Data already entered on the settings page counts, so existing businesses don't start from zero. The wizard never blocks the app and resumes at the first pending step.

### API (TenantAdmin only)
- `GET /onboarding`: applicable steps, counts, `isComplete` and `currentStep`.
- `POST /onboarding/steps/{step}`: saves that step's data and returns the new progress. Invalid data returns 400 and saves nothing; an unknown step returns 404.
- `GET/PUT /invoicing/settings`: the full profile. `PUT` validates the IBAN and never changes `logoFileId`.
- `GET/PUT/DELETE /invoicing/settings/logo`: PNG or JPEG up to 1 MB (multipart field `file`).

### Rules
- Invoices and POS sales can't be issued until legal name, NIF and fiscal address are filled.
- PDFs show the logo; full invoices also show the IBAN.
- The logo is stored in the tenant database (`TenantLogo`). Move it to `IFileStorage` with [#4](04-document-storage.md).

**Acceptance**: invoices, PDFs and tax estimators read all issuer data from one profile; the wizard is resumable.
