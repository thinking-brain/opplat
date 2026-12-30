# Authentication

[← All features](../FEATURES-ROADMAP.md) · ✅ Done

Single sign-on for business users and platform administrators.

## What is built
- OIDC sign-in with Keycloak; bearer tokens for the APIs.
- Separate admin sign-in (BFF) for platform administrators.
- Roles: `SuperAdmin`, `TenantAdmin`, `TenantUser`, `PosCashier`, `PosManager`.

## Known gaps
- The Entra ID provider is incomplete: role assignment (`GraphUserService.AssignRolesAsync`) is not implemented.
- Finer roles and permissions: [#2](02-roles-permissions-seats.md).
