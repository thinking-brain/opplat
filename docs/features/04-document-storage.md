# #4 Document storage and attachments

[← All features](../FEATURES-ROADMAP.md) · New · P1 · Phase 1 · Effort M · [issue #126](https://github.com/thinking-brain/opplat/issues/126)

Attach PDFs and images to business documents.

## Already in place
- `IStoreImageStorage` for store pictures (local disk) is the starting point.

## Implementation plan
- [ ] `IFileStorage` with Local and Azure Blob implementations (Azurite in docker-compose)
- [ ] `StoredFile` and `Attachment` entities + migration
- [ ] Upload/download/delete endpoints with size/type allow-list and authorization
- [ ] Enforce `MaxStorageGb` per plan
- [ ] Signed short-lived download links
- [ ] Reusable attachment widget in React
- [ ] Tests for tenant isolation and limits

## Details
- **Scope**: invoices, expenses, contacts, projects. Default retention 4 years (Spanish bookkeeping retention is 4–6 years).
- **Data**: `StoredFile` (id, blob key, name, content type, size, sha256, uploadedBy), `Attachment` (entity type, entity id, fileId).
- **Infra**: optional antivirus hook; `MaxStorageGb` already exists on `SubscriptionPlan`.
- **API**: `POST /files` (multipart), `GET /files/{id}` (authorized, streamed), `DELETE`.
- **Security**: tenant-prefixed keys, no public URLs.
