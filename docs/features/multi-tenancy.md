# Multi-tenancy and provisioning

[← All features](../FEATURES-ROADMAP.md) · ✅ Done

Each business gets its own isolated database schema.

## What is built
- Tenant resolution with Finbuckle and a PostgreSQL schema per tenant (`OpplatDbContext`).
- Central catalog of tenants, plans and database instances (`AdminTenantCatalogDbContext`).
- Schema provisioning and migrations, per tenant or in bulk (`/admin/core/...`).
- Middleware that blocks mismatched tenant claims and inactive tenants.

## Known gaps
- Retention, offboarding and connection pooling are described in the [tenant administration plan](../IMPLEMENTATION-PLAN.md).
