---
name: database-migrations
description: Generate or review Opplat EF Core migrations when changing entities, mappings, indexes, seed data, or other database schema. Find the owning DbContext and verify the generated migration and snapshot.
---

# Opplat EF Core migrations

1. Inspect the changed EF model and its design-time factory in `src/Opplat.Infrastructure/Persistance/Data`. Use `dotnet ef --version` to check the tool. Match the EF Core major version in `Directory.Packages.props`.
2. Select the context and startup project below. The migrations project is `src/Opplat.Infrastructure`. The output directory is relative to that project.

| Context | Startup project under `src/Apis` | Output directory |
| --- | --- | --- |
| `OpplatDbContext` | `Opplat.Api.Main` | `Persistance/Migrations/Main` |
| `AdminTenantCatalogDbContext` | `Opplat.Api.Admin` | `Persistance/Migrations/Administration` |
| `SalesDbContext` | `Opplat.Api.Main` | `Persistance/Migrations/Sales` |
| `InventoryDbContext` | `Opplat.Api.Main` | `Persistance/Migrations/Inventory` |

3. Generate the migration and snapshot with `dotnet ef`. For example, run this from the repository root for a main database change:

   ```text
   dotnet ef migrations add AddInvoiceStatus --project src/Opplat.Infrastructure --startup-project src/Apis/Opplat.Api.Main --context OpplatDbContext --output-dir Persistance/Migrations/Main
   ```

4. Review the migration's `Up` and `Down`, the designer, and the model snapshot together. Check for unrelated operations and review how drops, renames, and new constraints affect existing data. If a data backfill is required, review it alongside the generated schema operations.
5. Build the solution and run focused tests. Use `dotnet ef migrations has-pending-model-changes` with the same project, startup project, and context to check the snapshot when appropriate. Applying the migration is a separate task.
