# Shared guidelines

[← All features](../FEATURES-ROADMAP.md)

Rules that apply to every feature.

## Vision and personas
One place to sell, get paid, record costs and know what to pay to the tax office, with minimal accounting knowledge.

| Persona | Needs |
|---|---|
| Freelancer / autónomo (consultant, designer, developer) | Quotes, invoices, expenses, quarterly tax figures, bank reconciliation, time tracking |
| Local shop / café / bar | POS, inventory, simplified invoices, online store, daily cash close |
| Service business (barber, clinic, trades) | Appointments, customer history, recurring billing, reminders, payment links |
| Micro-company with a gestor (accountant) | Clean exports, VAT books, shared access for the gestor, deadlines calendar |

## Architecture principles
- **Multi-tenant**: Finbuckle + PostgreSQL schema per tenant (`OpplatDbContext`); central data (plans, add-ons, billing) in `AdminTenantCatalogDbContext`.
- **Layering**: `Domain` → `Application.Abstractions` → `Application` (handlers under `Features/{Area}/`) → `Infrastructure` → `Opplat.Api.{Area}` minimal APIs mapped in `Opplat.Api.Main`.
- **Mediator**: custom `IMediator` (no MediatR). Each module registers via `Add{Area}Application()` / `Add{Area}Infrastructure()`.
- **Modules as plan add-ons**: gate new modules through `PlanAddOn` / `SubscriptionPlan.ResourceLimits` (JSON).
- **Background work**: `BackgroundService` + transactional outbox, one sender per tenant guarded by a PostgreSQL advisory lock (see `VerifactuSubmissionWorker`). No Hangfire/Quartz unless job count makes this unmanageable.
- **Frontend**: `opplat-react` – `pages/{Feature}Page.tsx`, `api/{feature}.api.ts`, shared types in `types/index.ts`; Tailwind; OIDC.
- **Files**: use `IFileStorage` ([#4](04-document-storage.md)) for receipts, attachments and generated PDFs.
- **Money**: `decimal` with 2–4 dp, EUR default, currency stored per document; tax-inclusive/exclusive explicit per document.
- **Migrations**: tenant schema in `Migrations/Main`, central in `Migrations/Administration`.

## Cross-cutting requirements
| Topic | Requirement |
|---|---|
| Plans and limits | Every module declares limits in `ResourceLimits` JSON (documents/month, OCR pages, bank connections, storage, API calls); a shared `IPlanLimitService` enforces them and emits 80%/100% notifications |
| Permissions | Module-level policies; `Accountant` is read + export only |
| Security | OWASP Top 10 review per module; secrets in Key Vault; encryption at rest for certificates and bank tokens; rate limiting on public endpoints; tenant isolation tests |
| Compliance | Verifactu/SIF, invoice immutability and gapless numbering, 4–6 year retention, GDPR (export, deletion/anonymization, DPA, records of processing), PSD2 consent |
| Observability | Structured logs with tenant id, OpenTelemetry via Aspire, health checks for workers, dead-letter views for failed outbox rows |
| Resilience | Idempotency keys on external calls and webhooks; `Microsoft.Extensions.Http.Resilience` for HTTP clients |
| Testing | xUnit per handler; golden tests for tax/hash calculations; fix the known baseline failures (stale `src/Services/Inventory/...` architecture-test paths, QuestPDF text assertions) before new modules; end-to-end smoke tests per phase |
| Performance | Pagination on all lists, indexes on date/status/contact columns, background aggregation for reports |
| DevEx | One EF migration per module; demo seed data; `docker-compose` covers Postgres, Keycloak, Azurite |

## Risks and open decisions
| Risk / decision | Mitigation |
|---|---|
| Verifactu deadline and AEAT test availability | Start Phase 0 immediately; keep `NonVerifactuSigned` / null provider paths for non-Spanish tenants |
| Tax logic errors have real financial impact | Versioned rules, accountant-reviewed test cases, disclaimers, "estimate" labelling until filing is supported |
| PSD2 aggregator cost and consent churn | Per-connection pricing; gate behind higher plans; CSV fallback |
| Scope creep into full ERP/payroll | Keep accounting-lite and payroll out of the MVP; integrate instead |
| Single small VM hosting | Queue and rate-limit heavy jobs (OCR, bank sync, reports); revisit infrastructure at Phase 2 |
| Financial and bank data protection | DPIA before banking/OCR; minimal retention; encrypted tokens |
