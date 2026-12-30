# #5 Audit trail and GDPR tooling

[← All features](../FEATURES-ROADMAP.md) · Partial · P1 · Phase 1 · Effort M · [issue #127](https://github.com/thinking-brain/opplat/issues/127)

Record who changed what, and handle data export and anonymization.

## Already in place
- Central `AuditLog` entity and `AuditLogService`, not yet called by any handler.

## Implementation plan
- [ ] `ActivityLog` entity and EF SaveChanges interceptor
- [ ] Activity tab on key documents
- [ ] `POST /privacy/export` (zip of tenant data)
- [ ] Contact anonymization keeping fiscal documents intact
- [ ] Retention policy job
- [ ] Tests

## Details
- **Activity log**: per tenant (entity, action, before/after JSON, user, time); fiscal records stay immutable.
- **Export**: tenant data as JSON/CSV.
- **Anonymization**: keep fiscal documents, mask non-required personal data.
- **UI**: "Activity" tab on each document; privacy section in settings.
