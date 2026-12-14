# HuNova VitaCore — Backend

Configurable healthcare platform backend built with .NET 10, PostgreSQL and Clean Architecture.

## Current foundation

- Clean Architecture solution split into Domain, Application, Infrastructure and API projects.
- PostgreSQL / EF Core persistence model for organizations, branches, external identities, roles, permissions, organization memberships, branch memberships and audit events.
- OIDC/JWT bearer validation configuration with no development token bypass.
- Server-side membership resolution using validated `tid` + `oid` claims; email is never an authorization key.
- Organization and branch header selectors are checked against resolved memberships.
- `GET /api/v1/identity/me`, liveness/readiness endpoints and development OpenAPI.
- Docker Compose PostgreSQL, environment template, initial domain tests and GitHub Actions validation.

## Important boundaries

This is the initial backend foundation, not a production-ready clinical system. There are no seed identities, patient records, clinical workflows, migrations, production audit writer, consent enforcement, identity-provider tenant configuration or connected external systems. Do not place real patient data or credentials in this repository.

## Local development

Requires .NET 10 SDK and PostgreSQL 16+. Start the database with `docker compose up -d postgres`, configure connection/authentication settings using environment variables or .NET user-secrets, then run `dotnet restore VitaCore.sln`, `dotnet build VitaCore.sln` and `dotnet test VitaCore.sln`.

See [docs/development.md](docs/development.md), [docs/architecture.md](docs/architecture.md) and [docs/frontend-integration-contract.md](docs/frontend-integration-contract.md).
