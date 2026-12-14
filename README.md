# HuNova VitaCore — Backend

Configurable healthcare platform backend built with .NET 10, PostgreSQL and Clean Architecture.

## Current foundation

- Clean Architecture solution split into Domain, Application, Infrastructure and API projects.
- PostgreSQL / EF Core persistence model for organizations, branches, external identities, tenant roles, permissions, organization memberships, branch memberships, global platform operators and audit events.
- OIDC/JWT bearer validation configuration with no development token bypass.
- Server-side membership resolution using validated `tid` + `oid` claims; email is never an authorization key.
- Guarded first-time bootstrap provisions the first global platform owner and organization administrator using a one-time secret.
- Organization user administration: list users/roles, create memberships, activate/deactivate, change role, grant/revoke branch access.
- Explicit server-side user-read and user-management permission policies.
- Platform-owner-only organization listing and tenant activation/suspension operations.
- Audit events for administrative mutations.
- `GET /api/v1/identity/me`, liveness/readiness endpoints and development OpenAPI.
- Docker Compose PostgreSQL, environment template, domain lifecycle tests and GitHub Actions validation.

## Important boundaries

This is an evolving backend foundation, not a production-ready clinical system. No EF Core migration has been generated/applied, no database is provisioned, and no production audit writer, consent enforcement, patient/clinical APIs, identity-provider tenant configuration or connected external systems exist yet. Do not place real patient data or credentials in this repository.

## Local development

Requires .NET 10 SDK and PostgreSQL 16+. Start the database with `docker compose up -d postgres`, configure connection/authentication settings using environment variables or .NET user-secrets, then run `dotnet restore VitaCore.sln`, `dotnet build VitaCore.sln` and `dotnet test VitaCore.sln`.

See [docs/development.md](docs/development.md), [docs/architecture.md](docs/architecture.md) and [docs/frontend-integration-contract.md](docs/frontend-integration-contract.md).
