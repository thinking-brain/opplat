# Opplat Business Management Suite – Features and Implementation Roadmap

Target: self-employed people (autónomos) and small companies (1–25 people). Market: Spain first, designed to extend to the EU.

Related docs: [ArchitectureRoadmap](ArchitectureRoadmap.md), [IMPLEMENTATION-PLAN](IMPLEMENTATION-PLAN.md), [INVOICING-IMPLEMENTATION-PLAN](INVOICING-IMPLEMENTATION-PLAN.md), [POS-COMPLIANCE](POS-COMPLIANCE.md), [ONLINE-STORE-PLAN-CHARGES](ONLINE-STORE-PLAN-CHARGES.md), [Tenant-requirements](Tenant-requirements.md).

Status legend: **Built** (exists), **Partial** (exists with gaps), **New**. Priority: P0 (blocker / legal), P1 (core value), P2 (differentiator), P3 (later). Effort: S (≤1 wk), M (1–3 wk), L (3–6 wk), XL (>6 wk) for one developer.

---

## 1. Vision and personas

| Persona | Needs |
|---|---|
| Freelancer / autónomo (consultant, designer, developer) | Quotes, invoices, expenses, quarterly tax figures, bank reconciliation, time tracking |
| Local shop / café / bar | POS, inventory, simplified invoices, online store, daily cash close |
| Service business (barber, clinic, trades) | Appointments, customer history, recurring billing, reminders, payment links |
| Micro-company with a gestor (accountant) | Clean exports, VAT books, shared access for the gestor, deadlines calendar |

Principle: one place to sell, get paid, record costs and know what to pay to the tax office, with minimal accounting knowledge required.

## 2. Architecture principles (reuse what exists)

- **Multi-tenant**: Finbuckle + PostgreSQL schema per tenant (`OpplatDbContext`); central data (plans, add-ons, billing) in `AdminTenantCatalogDbContext`.
- **Layering**: `Domain` → `Application.Abstractions` → `Application` (handlers under `Features/{Area}/`) → `Infrastructure` → `Opplat.Api.{Area}` minimal APIs mapped in `Opplat.Api.Main`.
- **Mediator**: custom `IMediator` (no MediatR). Each module registers via `Add{Area}Application()` / `Add{Area}Infrastructure()`.
- **Modules as plan add-ons**: new modules are gated through `PlanAddOn` / `SubscriptionPlan.ResourceLimits` (JSON) so plans can include or exclude them.
- **Background work**: `BackgroundService` + transactional outbox with `FOR UPDATE SKIP LOCKED` (pattern of `VerifactuSubmissionWorker`). No Hangfire/Quartz; add one only if job count makes this unmanageable.
- **Frontend**: `opplat-react` – `pages/{Feature}Page.tsx`, `api/{feature}.api.ts`, shared types in `types/index.ts`; Tailwind; OIDC.
- **Files**: introduce `IFileStorage` (local disk in dev, Azure Blob in prod); reuse for receipts, attachments, generated PDFs. Existing `IStoreImageStorage` is the starting point.
- **Money**: `decimal` with 2–4 dp, EUR default, currency stored per document; tax-inclusive/exclusive explicit per document.
- **Migrations**: tenant-schema changes go in `Migrations/Main`, central changes in `Migrations/Administration`.

## 3. Implementation tracker

Tick `[x]` when the feature (or task) is implemented, merged and verified. Each feature links to its GitHub issue, which holds the same task list; keep both in sync (closing the issue = tick the feature here). Details of each feature are in section 4.

### Phase 0 - Compliance foundation

- [ ] **#1 Onboarding wizard and business profile** - Core - Partial - P0 - effort M - [issue #123](https://github.com/thinking-brain/opplat/issues/123) - spec §4.1
  - [ ] Extend `TenantFiscalSettings` (email, phone, website, logo file, IBAN, VAT regime, IRPF method, tax periodicity, company type) + migration
  - [ ] Persist the email/phone/website fields already bound by `InvoiceSettingsPage`
  - [ ] Add `TenantOnboardingState` and `GET /onboarding`, `POST /onboarding/steps/{step}`
  - [ ] Build `OnboardingPage` wizard and progress banner on `HomePage`
  - [ ] Read issuer data from the profile in invoice PDFs and Verifactu provider
  - [ ] Unit tests for settings upsert and onboarding progress
- [ ] **#9 AEAT Verifactu submission** - Invoicing - Partial - P0 - effort L - [issue #131](https://github.com/thinking-brain/opplat/issues/131) - spec §4.3
  - [ ] Build `RegistroAlta` / `RegistroAnulacion` XML from `InvoiceFiscalRecord`
  - [ ] SOAP envelope + client certificate (mTLS); decide certificate model
  - [ ] Parse AEAT response and map to submission statuses
  - [ ] Respect AEAT flow-control wait times
  - [ ] `SistemaInformatico` block (producer NIF, software name/version, install id)
  - [ ] Fix `BuildQrPayload` to use issuer NIF from `TenantFiscalSettings`
  - [ ] Encrypted certificate storage
  - [ ] Pre-production AEAT testing + gated integration tests
  - [ ] Resubmit action and fiscal status chip in `InvoicesPage`
- [ ] **#10 Rectifying (R1-R5) and substitutive (F3) invoices** - Invoicing - Partial - P0 - effort M - [issue #132](https://github.com/thinking-brain/opplat/issues/132) - spec §4.3
  - [ ] `CreateRectifyingInvoiceCommand` (by differences / substitution) with reason codes
  - [ ] F3 substitution of a simplified invoice
  - [ ] POS refund flow via R5
  - [ ] Cancellation via `RegistroAnulacion` where allowed
  - [ ] EF interceptor + DB trigger blocking UPDATE/DELETE on issued invoices and fiscal records
  - [ ] UI actions: Rectify on invoices, Refund in POS
  - [ ] Tests

### Phase 1 - Daily operations

- [ ] **#2 Roles, permissions and seat limits** - Core - Partial - P1 - effort M - [issue #124](https://github.com/thinking-brain/opplat/issues/124) - spec §4.1
  - [ ] Add roles `Accountant`, `Sales`, `Bookkeeper` to Keycloak realm (update realm test)
  - [ ] Module-level authorization policies
  - [ ] `TenantUserInvitation` entity + invite/accept endpoints
  - [ ] Enforce `MaxActiveUsers` on invite and block downgrade over limit
  - [ ] Users page UI for invitations and role changes
  - [ ] Tests for limit and role enforcement
- [ ] **#3 Notifications (email and in-app)** - Core - New - P1 - effort M - [issue #125](https://github.com/thinking-brain/opplat/issues/125) - spec §4.1
  - [ ] `Notification`, `NotificationPreference`, `EmailTemplate` entities + migration
  - [ ] `INotificationService` and `NotificationDispatchWorker` (outbox pattern)
  - [ ] es/en email templates
  - [ ] Endpoints: list, mark read, preferences
  - [ ] Bell dropdown and preferences page in React
  - [ ] Wire first events: invoice overdue, plan limit 80/100%, Verifactu rejection
- [ ] **#4 Document storage and attachments** - Core - New - P1 - effort M - [issue #126](https://github.com/thinking-brain/opplat/issues/126) - spec §4.1
  - [ ] `IFileStorage` with Local and Azure Blob implementations (Azurite in docker-compose)
  - [ ] `StoredFile` and `Attachment` entities + migration
  - [ ] Upload/download/delete endpoints with size/type allow-list and authorization
  - [ ] Enforce `MaxStorageGb` per plan
  - [ ] Signed short-lived download links
  - [ ] Reusable attachment widget in React
  - [ ] Tests for tenant isolation and limits
- [ ] **#5 Audit trail and GDPR tooling** - Core - Partial - P1 - effort M - [issue #127](https://github.com/thinking-brain/opplat/issues/127) - spec §4.1
  - [ ] `ActivityLog` entity and EF SaveChanges interceptor
  - [ ] Activity tab on key documents
  - [ ] `POST /privacy/export` (zip of tenant data)
  - [ ] Contact anonymization keeping fiscal documents intact
  - [ ] Retention policy job
  - [ ] Tests
- [ ] **#6 Customers and suppliers** - Contacts - Partial - P1 - effort M - [issue #128](https://github.com/thinking-brain/opplat/issues/128) - spec §4.2
  - [ ] `Contact` entity (customer/supplier flags, addresses, people, payment terms, tax treatment) + migration from `Customer`
  - [ ] Spanish NIF/NIE/CIF checksum and EU VIES validation
  - [ ] `/contacts` CRUD, search, timeline endpoints
  - [ ] CSV import with dry run
  - [ ] `ContactsPage`, detail view, quick-create from invoice form
  - [ ] Tests
- [ ] **#7 Products, services and price lists** - Catalog - Partial - P1 - effort M - [issue #129](https://github.com/thinking-brain/opplat/issues/129) - spec §4.2
  - [ ] Add item kind, unit, default tax, cost price, track-inventory flag
  - [ ] `PriceList` and per-customer pricing
  - [ ] Discount rules
  - [ ] Update catalog/inventory endpoints and UI
  - [ ] Ensure services skip stock movements
  - [ ] Tests
- [ ] **#8 Quotes, orders and delivery notes** - Sales - New - P1 - effort L - [issue #130](https://github.com/thinking-brain/opplat/issues/130) - spec §4.2
  - [ ] `SalesDocument`, `SalesDocumentLine`, `SalesDocumentLink` + gapless counters per type
  - [ ] Quote lifecycle (draft, sent, accepted, rejected, expired)
  - [ ] Convert to order/delivery note/invoice via `IInvoiceIssuingService`, including partial invoicing
  - [ ] Public acceptance page with token
  - [ ] PDF templates and email sending
  - [ ] `QuotesPage` and editor in React
  - [ ] Tests
- [ ] **#11 Recurring invoices** - Invoicing - New - P1 - effort M - [issue #133](https://github.com/thinking-brain/opplat/issues/133) - spec §4.3
  - [ ] `RecurringInvoiceTemplate` and `RecurringInvoiceRun` + migration
  - [ ] `RecurringInvoiceWorker` with idempotency per template and period
  - [ ] CRUD, pause/resume, run-now endpoints
  - [ ] Auto-send and auto-charge options
  - [ ] React management UI
  - [ ] Tests for month-end and retries
- [ ] **#12 Customer payments tracking, payment links and reminders** - Invoicing - New - P1 - effort M - [issue #134](https://github.com/thinking-brain/opplat/issues/134) - spec §4.3
  - [ ] `InvoicePayment` entity and PartiallyPaid/Paid states
  - [ ] Manual payment registration endpoint and UI
  - [ ] `PaymentReminderPolicy` and reminder worker
  - [ ] Public invoice page with token
  - [ ] Payment link integration with #20
  - [ ] Tests
- [ ] **#14 Expenses, supplier invoices and receipt capture** - Expenses - New - P1 - effort L - [issue #136](https://github.com/thinking-brain/opplat/issues/136) - spec §4.4
  - [ ] `Expense`, `ExpenseLine`, `ExpenseCategory`, `MileageClaim`, `RecurringExpense` + migration
  - [ ] Deductibility presets and IVA/IRPF rules
  - [ ] Intra-EU and reverse-charge handling
  - [ ] `/expenses` CRUD, import and attachments
  - [ ] `ExpensesPage` and quick-add
  - [ ] Tenant inbox email for forwarded supplier invoices
  - [ ] Tests

### Phase 2 - Money and taxes

- [ ] **#15 Receipt OCR** - Expenses - New - P2 - effort M - [issue #137](https://github.com/thinking-brain/opplat/issues/137) - spec §4.4
  - [ ] `IReceiptExtractor` with Azure AI Document Intelligence implementation
  - [ ] Background extraction job and draft expense creation
  - [ ] Per-field confidence and confirmation UI
  - [ ] Per-plan OCR quota
  - [ ] Tests with sample receipts
- [ ] **#16 Bank connection and reconciliation** - Banking - New - P1 - effort XL - [issue #138](https://github.com/thinking-brain/opplat/issues/138) - spec §4.5
  - [ ] Choose aggregator and implement `IBankDataProvider`
  - [ ] `BankConnection`, `BankAccount`, `BankTransaction`, `ReconciliationMatch`, `MatchRule` + migration
  - [ ] CSV and Norma 43 import fallback
  - [ ] Auto-matching engine with confidence scores
  - [ ] `BankSyncWorker` and consent renewal notifications
  - [ ] `BankingPage` with reconciliation inbox
  - [ ] Encrypted token storage and DPIA
  - [ ] Tests
- [ ] **#17 VAT/IRPF estimators and tax model data** - Taxes - New - P1 - effort XL - [issue #139](https://github.com/thinking-brain/opplat/issues/139) - spec §4.5
  - [ ] `TaxPeriod`, `TaxModelSnapshot`, `TaxFiling` + migration
  - [ ] Aggregation engine for issued invoices and expenses
  - [ ] Model 303 and 130/131 calculation
  - [ ] Models 111, 115, 347, 349, 390
  - [ ] Year-versioned rules with golden-file tests reviewed by an accountant
  - [ ] Summary UI with drill-down, PDF and CSV output
  - [ ] Estimate disclaimer in UI
- [ ] **#18 Deadlines calendar and gestor export** - Taxes - New - P1 - effort M - [issue #140](https://github.com/thinking-brain/opplat/issues/140) - spec §4.5
  - [ ] Calendar generation by regime and periodicity
  - [ ] Reminder events through notifications
  - [ ] `POST /exports/gestor-pack` (invoices PDFs, expense files, CSV ledgers, VAT books)
  - [ ] Accountant role access
  - [ ] UI calendar and export page
- [ ] **#19 Accounting-lite ledger** - Accounting - New - P2 - effort L - [issue #141](https://github.com/thinking-brain/opplat/issues/141) - spec §4.5
  - [ ] `Account`, `JournalEntry`, `JournalLine` + migration
  - [ ] Automatic posting rules
  - [ ] Period close and immutability
  - [ ] VAT books, journal, ledger and trial balance reports
  - [ ] Export to Contasol/A3 formats and CSV
  - [ ] Tests
- [ ] **#20 Customer payments (payment links, SEPA)** - Payments - Partial - P1 - effort L - [issue #142](https://github.com/thinking-brain/opplat/issues/142) - spec §4.6
  - [ ] Decide payment model (own Redsys merchant vs marketplace)
  - [ ] Tenant payment settings and secrets storage
  - [ ] Redsys payment links for invoices/quotes
  - [ ] Online store shopper card payments
  - [ ] SEPA mandates and pain.008 generation
  - [ ] Webhook signature verification and idempotency
  - [ ] Tests
- [ ] **#24 Dashboards, P&L and cash-flow forecast** - Reporting - New - P1 - effort L - [issue #146](https://github.com/thinking-brain/opplat/issues/146) - spec §4.9
  - [ ] Aggregation views/jobs for KPIs
  - [ ] P&L and aged receivables reports
  - [ ] Cash-flow forecast from open documents and tax deadlines
  - [ ] `DashboardPage` with Recharts and date comparison
  - [ ] CSV/XLSX/PDF export
  - [ ] Tests

### Phase 3 - Growth

- [ ] **#13 E-invoicing (Facturae, B2B)** - Invoicing - New - P2 - effort L - [issue #135](https://github.com/thinking-brain/opplat/issues/135) - spec §4.3
  - [ ] `IInvoiceFormatExporter` strategy (PDF, Facturae, UBL)
  - [ ] Facturae 3.2.x XML export
  - [ ] Implement XAdES signing service (currently stubbed)
  - [ ] FACe submission helper
  - [ ] B2B format adapter once regulation is final
  - [ ] Tests with sample validators
- [ ] **#21 Projects and time tracking** - Projects - New - P2 - effort L - [issue #143](https://github.com/thinking-brain/opplat/issues/143) - spec §4.7
  - [ ] `Project`, `Task`, `TimeEntry` + migration
  - [ ] Timer and weekly timesheet UI
  - [ ] Invoice draft from unbilled time
  - [ ] Project profitability report
  - [ ] Tests
- [ ] **#22 Appointments and public booking** - Scheduling - New - P2 - effort L - [issue #144](https://github.com/thinking-brain/opplat/issues/144) - spec §4.7
  - [ ] `Service`, `Resource`, `Availability`, `Appointment`, `BookingPageSettings` + migration
  - [ ] Slot calculation and double-booking prevention (advisory lock)
  - [ ] Public booking page
  - [ ] Email/SMS reminders and cancel/reschedule links
  - [ ] Deposit via payment link
  - [ ] Google/Outlook calendar sync
  - [ ] Tests
- [ ] **#23 Retail gaps: storefront, shopper payments, storage, registrar** - Retail - Partial - P1 - effort XL - [issue #145](https://github.com/thinking-brain/opplat/issues/145) - spec §4.8
  - [ ] Public storefront SPA with host-based tenant resolution
  - [ ] Shopper card payments (depends on #20)
  - [ ] Azure Blob image storage + CDN
  - [ ] Production domain registrar integration
  - [ ] Store email notifications
  - [ ] Review `ProductForSale` tax rate
- [ ] **#25 Public API, webhooks and import/export** - Integrations - New - P2 - effort M - [issue #147](https://github.com/thinking-brain/opplat/issues/147) - spec §4.9
  - [ ] API keys (hashed, scoped, rate limited, plan-gated)
  - [ ] `WebhookEndpoint`/`WebhookDelivery` with HMAC and retries
  - [ ] Event catalogue (invoice.issued, payment.received, ...)
  - [ ] CSV/XLSX import wizards with mapping
  - [ ] Automation connector (Zapier/Make) after stabilization
- [ ] **#26 PWA, mobile capture and i18n** - Platform - New - P2 - effort M - [issue #148](https://github.com/thinking-brain/opplat/issues/148) - spec §4.10
  - [ ] PWA manifest and service worker
  - [ ] Camera receipt capture and offline draft queue
  - [ ] Push notifications
  - [ ] Externalize strings (es, en) and locale-aware formatting
  - [ ] Per-document language for PDFs and emails
  - [ ] Accessibility audit of core flows

### Phase 4 - Scale

- [ ] **#27 Later: AI assistant, payroll/HR, accountant portal, multi-company** - Later - New - P3 - effort XL - [issue #149](https://github.com/thinking-brain/opplat/issues/149) - spec §4.11
  - [ ] AI assistant (queries, categorization, anomaly detection)
  - [ ] Payroll / HR (or partner integration)
  - [ ] Accountant portal (multi-client)
  - [ ] Multi-company support
  - [ ] Direct AEAT tax filing
  - [ ] Advanced inventory (lots, purchase orders, reorder points)

---

## 4. Feature specifications

### 4.1 Core

#### 1. Onboarding wizard and business profile — Partial, P0
- **What**: guided first-run (legal type: autónomo / SL; NIF; fiscal address; IVA regime; IRPF method; series; logo; bank account/IBAN) that feeds every other module.
- **Existing**: `TenantFiscalSettings` (legal name, NIF, address, sector, series, invoicing mode); `RegisterPage` 3-step registration.
- **Gaps**: React form has email/phone/website/logo but backend entity does not persist them; no tax-regime fields.
- **Data**: extend `TenantFiscalSettings` (Email, Phone, Website, LogoFileId, Iban, VatRegime `General|Simplified|RecargoEquivalencia|Exempt`, IrpfMethod `Direct|Objective`, TaxPeriodicity `Quarterly|Monthly`, CompanyType). Add `TenantOnboardingState` (steps completed).
- **API**: `GET/PUT /invoicing/settings` (extend), `GET /onboarding`, `POST /onboarding/steps/{step}`.
- **UI**: `OnboardingPage` wizard, progress banner on `HomePage`.
- **Acceptance**: invoices, PDFs and tax estimators read all issuer data from one profile; wizard resumable.

#### 2. Roles, permissions, seat limits — Partial, P1
- **Existing**: Keycloak roles (SuperAdmin, TenantAdmin, TenantUser, PosCashier, PosManager); `SubscriptionPlan.MaxActiveUsers` (not enforced on invite).
- **Add**: roles `Accountant` (read-only + export, invited by email, free seat), `Sales`, `Bookkeeper`; per-module permission claims; enforce seat limit in invite command; block downgrade when over limit.
- **Data**: `TenantUserInvitation` (email, role, token hash, expiry, status).
- **API**: `POST /users/invitations`, `POST /users/invitations/{token}/accept`, `PUT /users/{id}/role`.
- **Acceptance**: inviting beyond limit returns a problem-details error with upgrade hint; accountant cannot mutate data.

#### 3. Notifications — New, P1
- **Channels**: email (MailKit, existing), in-app; push later (PWA).
- **Events**: invoice overdue, quote accepted, tax deadline in 7/1 days, plan limit 80%/100%, bank sync failed, Verifactu rejection, payment received.
- **Data**: `NotificationPreference` (user, event type, channel), `Notification` (user, type, payload JSON, readAt), `EmailTemplate` (key, culture, subject, body).
- **Infra**: `INotificationService`; `NotificationDispatchWorker` using the outbox pattern; Razor/Liquid-style templates in `es`/`en`.
- **API**: `GET /notifications`, `POST /notifications/{id}/read`, `GET/PUT /notifications/preferences`.
- **UI**: bell dropdown in layout, preferences page.

#### 4. Document storage and attachments — New, P1
- **What**: attach files (PDF, image) to invoices, expenses, contacts, projects; 4-year retention default (Spanish bookkeeping retention is 4–6 years).
- **Data**: `StoredFile` (id, blob key, name, content type, size, sha256, uploadedBy), `Attachment` (entity type, entity id, fileId).
- **Infra**: `IFileStorage` (Local, AzureBlob); antivirus hook optional; per-plan `MaxStorageGb` enforcement (field already on `SubscriptionPlan`).
- **API**: `POST /files` (multipart, size/type allow-list), `GET /files/{id}` (authorized, streamed), `DELETE`.
- **Security**: tenant-prefixed keys, no public URLs, signed short-lived download links.

#### 5. Audit trail and GDPR — Partial, P1
- **Existing**: central `AuditLog` for admin actions.
- **Add**: per-tenant `ActivityLog` (entity, action, before/after JSON, user, time) written via EF interceptor; fiscal records remain immutable.
- **GDPR**: `POST /privacy/export` (zip of tenant data as JSON/CSV), contact anonymization (keep fiscal documents, mask non-required personal data), retention policy job.
- **UI**: "Activity" tab on each document; privacy section in settings.

### 4.2 Contacts, catalog and sales documents

#### 6. Customers and suppliers — Partial, P1
- **Existing**: `Customer` entity used by invoicing snapshots.
- **Add**: unified `Contact` (type flags Customer/Supplier), multiple addresses, multiple people, NIF/VAT validation (Spanish NIF/NIE/CIF checksum, EU VIES lookup), payment terms, default tax treatment (IVA, exempt, intra-EU, reverse charge), default payment method/IBAN, tags, notes, credit limit.
- **API**: `/contacts` CRUD, search, `POST /contacts/import` (CSV), `GET /contacts/{id}/timeline` (invoices, quotes, payments, emails).
- **UI**: `ContactsPage`, detail view with timeline, quick-create from invoice form.
- **Migration**: map existing `Customer` rows to `Contact`; keep invoice `CustomerSnapshot` unchanged.

#### 7. Products and services, price lists — Partial, P1
- **Existing**: `Product`, groups, classifications, inventory.
- **Add**: `ItemKind` (Product/Service/Bundle), unit of measure, default tax rate/type, cost price, multiple `PriceList`s (retail, wholesale, per-customer), discount rules, track-inventory flag so services skip stock.
- **API**: extend inventory/catalog endpoints; `/price-lists`.

#### 8. Quotes → orders → delivery notes → invoices — New, P1
- **What**: document chain with conversion at each step and traceability.
- **Data**: `SalesDocument` (type Quote/Order/DeliveryNote, number via `InvoiceCounter`-style gapless counter per type, contact snapshot, validity date, status, totals, terms), `SalesDocumentLine`, `SalesDocumentLink` (source → target).
- **Statuses**: Quote: Draft → Sent → Accepted/Rejected/Expired. Order: Open → PartiallyInvoiced → Closed.
- **Flows**: public acceptance link (token) with optional typed-name/IP/timestamp signature; one-click "convert to invoice" calling `IInvoiceIssuingService`; partial invoicing (deposits / milestones).
- **API**: `/quotes`, `/orders`, `/delivery-notes`, `POST /quotes/{id}/send|accept|convert`, public `GET/POST /public/quotes/{token}`.
- **Infra**: PDF via existing QuestPDF renderer with a shared template base; email via MailKit.
- **UI**: `QuotesPage`, `QuoteEditorPage`, public quote page.

### 4.3 Invoicing

#### 9. AEAT Verifactu submission — Partial, P0 (legal)
- **Existing**: hash chain (AEAT format), QR, fiscal record, outbox worker. `VerifactuSubmissionClient` throws `NotImplementedException`.
- **Deadlines**: IS taxpayers 2027-01-01, others 2027-07-01 (RDL 15/2025) – this is the critical path.
- **Work**:
  1. Build `RegistroAlta` / `RegistroAnulacion` XML from `InvoiceFiscalRecord`.
  2. SOAP envelope + client certificate (mTLS); per-tenant representation or producer certificate model decision (document it).
  3. Parse AEAT response (CSV, per-record status, error codes) and map to `SubmissionStatus` Accepted / AcceptedWithErrors / Rejected.
  4. Respect AEAT flow-control wait time between submissions.
  5. `SistemaInformatico` block (producer NIF, software name, version, install id, declaration of responsibility).
  6. Fix `VerifactuFiscalizationProvider.BuildQrPayload` to use issuer NIF from `TenantFiscalSettings` (not `CustomerSnapshot`).
  7. Pre-production AEAT testing, then sandbox integration tests behind a flag.
- **Security**: certificates stored encrypted (Key Vault / DPAPI-style secret store), never in the DB in clear.
- **UI**: fiscal status chip on `InvoicesPage`, resubmit action on rejected records.

#### 10. Rectifying and substitutive invoices — Partial, P0
- **Existing**: enum values R1–R5, F3 reserved.
- **Work**: `CreateRectifyingInvoiceCommand` (by differences or substitution), link to the original, mandatory reason code, tax breakdown negation, refund flow from POS (R5), F3 when a customer asks for a full invoice after a simplified one; cancellation via `RegistroAnulacion` only where legally allowed.
- **DB guard**: EF `SaveChanges` interceptor + DB trigger rejecting UPDATE/DELETE on issued invoices and fiscal records (listed as a blocker in POS-COMPLIANCE).
- **UI**: "Rectify" action on issued invoices; refund button in POS.

#### 11. Recurring invoices — New, P1
- **Data**: `RecurringInvoiceTemplate` (contact, lines, frequency, interval, start/end, next run, auto-send, auto-charge, status), `RecurringInvoiceRun` (log).
- **Infra**: `RecurringInvoiceWorker` (outbox style) issues through `IInvoiceIssuingService`; idempotency key = template + period.
- **API**: `/recurring-invoices` CRUD, pause/resume, "run now".
- **Edge cases**: end of month, price changes with effective date, failed issuing retried, holiday shift optional.

#### 12. Payment links, reminders and customer dunning — New, P1
- **Data**: `InvoicePayment` (invoice, amount, date, method, reference, source: Manual/Bank/Gateway), `PaymentReminderPolicy` (days before/after due, template), invoice states Issued → PartiallyPaid → Paid, plus overdue computed.
- **Flow**: public invoice page with "Pay by card" (Redsys redirect, see #20); automatic reminder emails (e.g. −3, +3, +10 days); mark paid from bank match (#16).
- **API**: `POST /invoices/{id}/payments`, `POST /invoices/{id}/payment-link`, `GET /public/invoices/{token}`.

#### 13. E-invoicing (Facturae, B2B) — New, P2
- **Facturae 3.2.x** XML export + XAdES signature (completes the stubbed signing service) for public-administration customers (FACe upload).
- **B2B e-invoice** (Ley Crea y Crece): track regulatory timetable and build an exchange format adapter when the technical regulation is final.
- **Infra**: `IInvoiceFormatExporter` strategy (PDF, Facturae, UBL).

### 4.4 Expenses

#### 14. Expenses, supplier invoices, receipt capture — New, P1
- **Data**: `Expense` (supplier contact, date, number, base, tax breakdown, total, IRPF withholding, deductible %, category, payment method, status Draft/Posted/Paid, attachment ids), `ExpenseLine`, `ExpenseCategory` (code, deductibility defaults, mapped PGC account), `MileageClaim`, `RecurringExpense`.
- **Rules**: deductibility presets for autónomos (e.g. vehicle 50%, home office), IVA deductibility flag, intra-EU and reverse-charge handling, IRPF withholding on professional invoices (7/15%).
- **API**: `/expenses` CRUD, `POST /expenses/import`, `POST /expenses/{id}/attachments`.
- **UI**: `ExpensesPage`, quick-add from phone camera (see #26), inbox email address per tenant to forward supplier invoices.
- **Acceptance**: totals by category and by period feed taxes (#17) and reports (#24).

#### 15. Receipt OCR — New, P2
- **Approach**: Azure AI Document Intelligence (prebuilt receipt/invoice models) behind `IReceiptExtractor`; always human confirmation; confidence per field; fall back to manual entry.
- **Flow**: upload → background extraction → pre-filled draft expense → user confirms.
- **Cost control**: per-plan monthly OCR quota.

### 4.5 Banking, taxes and accounting

#### 16. Bank connection and reconciliation — New, P1
- **Provider**: PSD2 aggregator (e.g. GoCardless Bank Account Data, Tink, Salt Edge) behind `IBankDataProvider`; CSV/Norma 43 (AEB) import as fallback.
- **Data**: `BankConnection`, `BankAccount`, `BankTransaction` (external id, date, amount, description, counterparty, status), `ReconciliationMatch` (transaction ↔ invoice/expense/payment), `MatchRule` (user-learned).
- **Logic**: auto-match on amount + reference + counterparty + date window; confidence score; user confirmation queue; split and partial matches.
- **Infra**: `BankSyncWorker` (daily + manual), consent renewal every 90 days with notification, secrets encrypted.
- **UI**: `BankingPage` (accounts, transactions, "to reconcile" inbox), match dialog.

#### 17. VAT/IRPF estimators and model data — New, P1
- **Scope (data preparation, not filing, in v1)**:
  - Modelo 303 (quarterly IVA), 390 (annual summary), 130/131 (quarterly IRPF for autónomos), 111 (withholdings), 115 (rent withholding), 347 (annual operations > 3,005.06 €), 349 (intra-EU operations).
- **Logic**: aggregate issued invoices (base by rate, repercutido) and expenses (soportado) per period; apply regime, deductible %, prorata; IRPF 130 = 20% of cumulative net income minus previous payments and withholdings; produce per-box values with drill-down to source documents.
- **Data**: `TaxPeriod` (model, year, period, status Open/Closed), `TaxModelSnapshot` (JSON of boxes, version, generatedAt), `TaxFiling` (reference, filedAt, amount, attachment) for manual tracking.
- **Output**: on-screen summary, PDF, CSV; later AEAT-format TXT / direct filing via certificate (P3).
- **Safeguards**: show assumptions and "review with your gestor" disclaimer; rules versioned by year in code with tests per box.
- **Tests**: golden-file tests with realistic datasets validated by an accountant.

#### 18. Deadlines calendar and gestor export — New, P1
- **Calendar**: generated per tenant from regime (quarterly dates: 1–20 Apr/Jul/Oct, 1–30 Jan; annual dates) with reminders (#3).
- **Gestor access**: `Accountant` role (#2) plus export pack: zip of issued invoices PDFs, expense attachments, CSV ledgers, VAT books per period, bank statements.
- **API**: `GET /tax/calendar`, `POST /exports/gestor-pack?from&to`.

#### 19. Accounting-lite — New, P2
- **Scope**: not a full double-entry ERP; a ledger derived from invoices, expenses, payments.
- **Data**: `Account` (PGC chart, simplified PYMES set), `JournalEntry` / `JournalLine` generated automatically on post, locked after period close.
- **Output**: libro registro de facturas emitidas/recibidas, libro diario, mayor, balance de sumas y saldos; export to common accounting formats (CSV, Contasol/A3 import files).
- **Rule**: closed periods immutable; corrections via new entries.

### 4.6 Payments

#### 20. Customer payments — Partial, P1
- **Existing**: Redsys for subscription billing (hosted page, COF tokens, webhook), POS terminal abstraction.
- **Add**: tenant-level payment settings (own Redsys merchant or Stripe Connect/Redsys sub-merchant decision); payment links on invoices/quotes; online store shopper card payment; SEPA direct-debit mandates (`SepaMandate`, pain.008 file generation) for recurring invoices; Bizum via Redsys where available.
- **Security**: no PAN ever touches the backend (existing decision); webhook signature verification and idempotency.

### 4.7 Projects, time and scheduling

#### 21. Projects and time tracking — New, P2
- **Data**: `Project` (contact, budget, rate, status), `Task`, `TimeEntry` (user, project, start/end or duration, billable, invoiced flag), `ProjectExpense` link.
- **Flow**: timer (start/stop), weekly timesheet, "invoice unbilled time" creates an invoice draft grouped by project/task, profitability per project (revenue − expenses − time cost).
- **API**: `/projects`, `/time-entries`, `POST /projects/{id}/invoice-draft`.

#### 22. Appointments and public booking — New, P2
- **Data**: `Service` (duration, price, buffer), `Resource` (staff/room), `Availability` (weekly rules + exceptions), `Appointment` (contact, service, resource, status, reminder sent), `BookingPageSettings`.
- **Flow**: public page `/public/book/{tenant}` shows slots, double-booking prevented by advisory lock per resource; SMS/email reminders; cancel/reschedule links; deposits via payment link (#20); optional invoice on completion.
- **Integrations**: Google/Outlook calendar sync (OAuth, two-way later).
- **Reuse**: Online-store public host resolution for tenant lookup.

### 4.8 Retail (already built)

#### 23. Inventory, POS, online store
- **Built**: products, warehouses, movements, POS registers/shifts/Z-report, terminal abstraction, invoices from sales, online store add-on with metering and billing.
- **Remaining**: public storefront SPA (host-based tenant resolution), shopper card payments (#20), Azure Blob image storage, production domain registrar, store email notifications, POS immutability guard (#10), `ProductForSale` tax rate review.

### 4.9 Reporting and integrations

#### 24. Dashboards, P&L and cash-flow — New, P1
- **KPIs**: revenue, expenses, profit (month/quarter/year), VAT to pay estimate, IRPF estimate, outstanding receivables/payables, overdue amount, top customers/products, aged receivables.
- **Cash-flow forecast**: opening bank balance + expected receipts (open invoices by due date, recurring) − expected payments (open expenses, recurring, tax deadlines).
- **Infra**: read-optimized SQL views / materialized aggregates refreshed by worker; no OLTP-heavy queries on dashboards.
- **UI**: `DashboardPage` with Recharts (already a dependency), date-range and comparison; CSV/XLSX/PDF export.

#### 25. Integrations and API — New, P2
- **Public API**: API keys per tenant (hashed, scoped, rate limited, plan-gated), OpenAPI via Scalar (existing).
- **Webhooks**: `WebhookEndpoint`, `WebhookDelivery` (outbox, HMAC signature, retries with backoff); events: invoice.issued, payment.received, contact.created, appointment.created.
- **Import/export**: CSV/XLSX import wizards with mapping and dry-run (contacts, products, expenses); migration helpers from other tools.
- **Automation**: Zapier/Make connector after webhooks are stable.

### 4.10 Platform

#### 26. PWA / mobile and i18n — New, P2
- **PWA**: installable `opplat-react`, camera receipt capture (#14), offline draft queue for expenses/time entries, push notifications.
- **i18n**: externalize strings (`es`, `en`, `ca`, `eu`, `gl` later), locale-aware dates/numbers/currency, translated PDFs and email templates (per-document language).
- **Accessibility**: WCAG 2.1 AA audit for core flows.

### 4.11 Later (P3)

| Feature | Notes |
|---|---|
| AI assistant | Natural-language queries ("how much IVA do I owe this quarter?"), expense categorization, anomaly detection; retrieval over tenant data with strict tenant isolation, no training on customer data |
| Payroll / HR | Employee records, payslips, Seguridad Social (RED/Sistema Silt) – large, regulated; consider partnering/integration instead of building |
| Accountant portal | Multi-client dashboard for gestors with consolidated deadlines and bulk exports |
| Multi-company | One user, several legal entities, consolidated reporting |
| Direct tax filing | Submit 303/130 etc. via AEAT web services with certificate |
| Inventory advanced | Lots/serials, purchase orders, supplier price lists, reorder points |

---

## 5. Cross-cutting requirements

| Topic | Requirement |
|---|---|
| Plans and limits | Every module declares its limits in `ResourceLimits` JSON (documents/month, OCR pages, bank connections, storage, API calls); a shared `IPlanLimitService` enforces and emits 80%/100% notifications |
| Permissions | Module-level policies (`Invoicing.Read/Write`, `Expenses.*`, `Taxes.*`, `Banking.*`, `Admin.*`); `Accountant` is read + export only |
| Security | OWASP Top 10 review per module; secrets in Key Vault; encryption at rest for certificates and bank tokens; rate limiting on public endpoints; tenant isolation tests |
| Compliance | Verifactu/SIF, invoice immutability and numbering without gaps, 4–6 year retention, GDPR (export, deletion/anonymization, DPA, records of processing), PSD2 consent handling |
| Observability | Structured logs with tenant id, OpenTelemetry via Aspire, health checks for workers, dead-letter views for failed outbox rows |
| Resilience | Idempotency keys on all external calls and webhooks; `Microsoft.Extensions.Http.Resilience` for HTTP clients |
| Testing | xUnit unit tests per handler; golden tests for tax/hash calculations; fix the ~75 baseline failures (stale `src/Services/Inventory/...` architecture-test paths, QuestPDF text assertions) before adding new modules; end-to-end smoke tests per phase |
| Performance | Pagination on all lists, indexes on (tenant-scoped) date/status/contact columns, background aggregation for reports |
| DevEx | One EF migration per module; seed data for demos; `docker-compose` covers Postgres, Keycloak, Azurite (blob) |

## 6. Phased roadmap

| Phase | Goal | Contents |
|---|---|---|
| **0 – Compliance foundation** | Be legally safe to sell in Spain | #1 profile fix, #9 AEAT submission + SistemaInformatico + issuer NIF fix, #10 rectification/F3 + immutability guard, baseline test cleanup |
| **1 – Daily operations** | Replace spreadsheets | #2, #3, #4, #5, #6, #7, #8, #11, #12 (manual payments + reminders), #14 |
| **2 – Money and taxes** | Know what to pay | #15, #16, #17, #18, #19, #20, #24 |
| **3 – Growth** | Differentiators | #13, #21, #22, #23 remaining, #25, #26 |
| **4 – Scale** | Ecosystem | #27 items |

Suggested ordering inside phases: build shared infrastructure first (files #4, notifications #3, plan limits) because most later features depend on them.

## 7. Risks and open decisions

| Risk / decision | Mitigation |
|---|---|
| Verifactu deadline and AEAT test availability | Start Phase 0 immediately; keep `NonVerifactuSigned` / null provider paths for non-Spanish tenants |
| Tax logic errors create real financial impact | Versioned rules, accountant-reviewed test cases, visible disclaimers, "estimate" labelling until filing is supported |
| PSD2 aggregator cost and consent churn | Pick provider with per-connection pricing; gate behind higher plans; CSV fallback |
| Payment model (own merchant vs. marketplace) | Decide before #20; affects KYC, fees and compliance |
| Scope creep into full ERP/payroll | Keep accounting-lite and payroll out of MVP; integrate instead |
| Single small VM hosting model | Heavy jobs (OCR, bank sync, reports) must be queued and rate-limited; revisit infrastructure at Phase 2 |
| Data protection (financial + bank data) | DPIA before banking/OCR; minimal retention; encrypted tokens |
