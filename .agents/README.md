# Opplat agent guide

Opplat is a multi-tenant operations platform for cafés and restaurants. Use this guide for repository conventions and [skills/](skills) for task-specific workflows. The [Squad archive](archive/squad) holds the previous coordinator, skills, and example MCP configuration for reference.

## Repository map

- [opplat.slnx](../opplat.slnx) lists the current .NET projects. HTTP endpoints live under `src/Apis`. `Opplat.Api.Main` composes the feature endpoint groups.
- Add application use cases alongside related requests and handlers in `src/Opplat.Application/Features`. Follow the existing boundaries for contracts in `Opplat.Application.Abstractions`, business entities in `Opplat.Domain`, and persistence and integrations in `Opplat.Infrastructure`.
- `src/opplat-react` serves tenants and the online store. `src/opplat-admin` serves platform administrators.
- Backend tests live in `test/Opplat.UnitTest`. Update the relevant [feature documentation](../docs/features) when behavior or an API contract changes.

## .NET conventions

- Target .NET 10 and use the SDK's default C# 14 language version. Keep shared build settings in `Directory.Build.props` and package versions in `Directory.Packages.props`.
- Prefer collection expressions when the target type is clear. Use immutable records for new DTOs and request/response models, with positional records where readable. Preserve serialization, binding, and EF mapping when editing existing types.
- Prefer primary constructors for straightforward dependency injection. Match surrounding naming and formatting, and propagate cancellation tokens through handlers and asynchronous I/O.
- For changes to the EF Core model, follow the [database migrations skill](skills/database-migrations/SKILL.md) to identify the owning context and generate or review the migration.

## API and tenant boundaries

- Add endpoints to the owning `Opplat.Api.*` project's `Endpoints` directory and delegate use cases to application handlers. When changing registration, check `Opplat.Api.Main/Extensions/RegisterEndpoints.cs` and any other host that maps the group.
- Preserve route templates, JSON contracts, status codes, and authorization policies unless the task calls for a contract change. Update affected clients and tests alongside intentional changes.
- Preserve Finbuckle tenant resolution and authorization. `X-Tenant-Identifier` selects a tenant. The policy or middleware must authorize access to that tenant before tenant data is accessed.
- Enforce platform role requirements in the Admin API. Keep tenant user and permission management in the tenant-facing account endpoints.
- For endpoint regressions, map the real group in the test host. Exercise the relevant authorization and resolution behavior, including denied or cross-tenant cases when changing those boundaries.

## React apps

- Both apps use React 18, Vite, and TypeScript. Reuse the tenant client's Tailwind components and the admin client's MUI components and theme.
- Put typed HTTP calls in each app's `src/api`. In the tenant app, reuse the Axios clients and tenant-path helper to preserve base URL selection, authentication, and tenant scoping. Follow the existing public store client behavior for unauthenticated storefront routes.
- Keep tenant user management gated to `TenantAdmin` and platform administration gated to `SuperAdmin`. Enforce authorization in the API as well as gating client routes and navigation.
- Use the admin app's shared Axios client for session requests. Preserve same-origin proxy routing when its API base URL is empty.
- Read deployment settings through each app's `src/runtimeConfig.ts`. Preserve the precedence of browser runtime config, Vite environment values, and defaults. Check the Vite types, `public/runtime-config.js`, and the Dockerfile template when introducing a deployment setting.

## Local development and validation

- From the root, run `dotnet build opplat.slnx` to build and `dotnet test test/Opplat.UnitTest/Opplat.UnitTest.csproj` to run the xUnit suite. Use `--filter` for focused checks and reuse nearby test fixtures.
- PostgreSQL invoicing integration tests require `OPPLAT_TEST_POSTGRES` and create and drop temporary databases. Use a disposable development server.
- In the affected React app, run `npm ci` when dependencies need installing, `npm run lint` for the TypeScript check, and `npm run build` for a production build.
- Start the local stack with `dotnet run --project src/Opplat.AppHost/Opplat.AppHost.csproj`. Aspire uses Docker for PostgreSQL and Keycloak. Validate Compose changes with `docker compose config --quiet`.
- Keep credentials, connection strings, and signing keys out of committed configuration and browser runtime settings. Use environment-based configuration for local overrides.
