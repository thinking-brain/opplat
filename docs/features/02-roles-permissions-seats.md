# #2 Roles, permissions and seat limits

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 1 · Effort M · [issue #124](https://github.com/thinking-brain/opplat/issues/124)

Invitations, accountant access and per-module permissions.

## Already in place
- [Authentication](authentication.md) roles and [user management](user-management.md).
- `MaxActiveUsers` is checked when a user is added, but not on plan downgrade.

## Implementation plan
- [ ] Add roles `Accountant`, `Sales`, `Bookkeeper` to the Keycloak realm (update realm test)
- [ ] Module-level authorization policies
- [ ] `TenantUserInvitation` entity + invite/accept endpoints
- [ ] Enforce `MaxActiveUsers` on invite and block downgrade over the limit
- [ ] Users page UI for invitations and role changes
- [ ] Tests for limit and role enforcement

## Details
- **Roles**: `Accountant` is read-only plus export, invited by email, free seat. Per-module permission claims (`Invoicing.Read/Write`, `Expenses.*`, `Taxes.*`, `Banking.*`, `Admin.*`).
- **Data**: `TenantUserInvitation` (email, role, token hash, expiry, status).
- **API**: `POST /users/invitations`, `POST /users/invitations/{token}/accept`, `PUT /users/{id}/role`.
- **Acceptance**: inviting beyond the limit returns a problem-details error with an upgrade hint; an accountant cannot change data.
