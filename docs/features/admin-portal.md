# Platform admin portal

[← All features](../FEATURES-ROADMAP.md) · ✅ Done

Web app for the Opplat operator to manage client businesses.

## What is built
- `opplat-admin` app with sign-in, dashboard and tenant list.
- Create, edit, deactivate and provision tenants.
- **Datos fiscales**: the operator's data printed on [subscription invoices](subscription-billing.md) (`GET`/`PUT /admin/fiscal-settings`, stored in `platform_fiscal_settings`).
- `/admin` session, provisioning, migration and fiscal data endpoints require the `SuperAdmin` role.

## Known gaps
- **Security**: the tenant, plan and database-instance endpoints under `/admin` accept anonymous requests.
- Support actions on tenant users and billing status per tenant: see the [tenant administration plan](../IMPLEMENTATION-PLAN.md).
- The settings page is informational only.
