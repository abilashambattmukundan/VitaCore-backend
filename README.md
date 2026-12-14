# HuNova VitaCore — Backend

Configurable healthcare platform backend built with .NET 10, PostgreSQL and Clean Architecture.

## Status

Repository foundation is being established. This is not a production-ready clinical system. No real patient data, identity provider credentials, payment credentials or external clinical-system credentials belong in this repository.

## Architecture

- **Domain** — healthcare organisation, branch, identity and membership concepts.
- **Application** — use cases, contracts, tenant context and authorization abstractions.
- **Infrastructure** — PostgreSQL persistence, EF Core mappings and repository implementations.
- **API** — versioned HTTP endpoints, authentication, tenant resolution, health checks and OpenAPI.
- **Tests** — domain/application tests and API integration tests as the platform grows.

## First delivery scope

1. Secure identity boundary based on validated OIDC/JWT claims (`tid` + `oid`).
2. Server-side organization membership and branch access resolution.
3. `/api/v1/identity/me` effective-access contract.
4. Tenant/branch-aware persistence foundation and audit event model.
5. CI validation and documented local setup.

Clinical workflows will be added only after their authorization, consent, audit and data-governance contracts are defined.

## Local prerequisites

- .NET 10 SDK
- PostgreSQL 16+
- Docker (optional, for local PostgreSQL)

## Configuration

Copy `.env.example` values into environment variables or use .NET user-secrets. Never commit real secrets.

## Development

See [docs/development.md](docs/development.md) and [docs/architecture.md](docs/architecture.md).
