# Local development

## Requirements

- .NET 10 SDK
- Docker Desktop or PostgreSQL 16+

## Start PostgreSQL

```bash
docker compose up -d postgres
```

## Configure API

Set environment variables or .NET user-secrets:

```bash
ConnectionStrings__VitaCore="Host=localhost;Port=5432;Database=vitacore;Username=postgres;Password=local_dev_only_change_me"
Authentication__Authority="https://login.microsoftonline.com/<tenant-id>/v2.0"
Authentication__Audience="api://<api-client-id>"
```

JWT bearer validation is registered only when both authentication values are configured. Use a real test tenant and API registration; do not add test bypasses or hard-coded tokens.

## First tenant and platform-owner provisioning

The first administrator can be provisioned through `POST /api/v1/platform/bootstrap` only when:
- A valid OIDC access token is supplied.
- `Bootstrap:Enabled` is explicitly true.
- A one-time random key of at least 32 characters is supplied in `X-VitaCore-Bootstrap-Key`.
- No organization exists yet.

The caller's validated `tid` + `oid` claims become both the first global `PLATFORM_OWNER` and the first organization administrator. Provisioning creates the first organization, branch, role, baseline permissions, memberships, platform operator record and audit event in one serializable transaction. Immediately set `Bootstrap:Enabled=false` and remove the one-time key after successful provisioning. Never commit the key or expose the endpoint publicly while enabled.

## Database migrations

The initial PostgreSQL schema is tracked as an EF Core migration and model snapshot. Review it before applying:

```bash
dotnet tool install --global dotnet-ef --version 10.0.16
dotnet ef migrations list --project src/VitaCore.Infrastructure --startup-project src/VitaCore.Api
dotnet ef migrations script --idempotent --project src/VitaCore.Infrastructure --startup-project src/VitaCore.Api --output vitacore-migrations.sql
dotnet ef database update --project src/VitaCore.Infrastructure --startup-project src/VitaCore.Api
```

Do not apply the migration to a shared or production database until the generated SQL has been reviewed and a PostgreSQL integration-test environment has passed. The application does not automatically migrate databases at startup.

## Platform administration

Only an active global `PLATFORM_OWNER` can call:
- `GET /api/v1/platform/organizations` — list tenants.
- `PATCH /api/v1/platform/organizations/{organizationId}/status` — activate or suspend a tenant.

Tenant status changes are audited. Platform operator identity is separate from tenant membership and role.

## Organization user and branch administration

All endpoints require a validated user, an active membership, an explicit `X-Organization-Id` selector and server-resolved permissions.

- `GET /api/v1/organizations/{organizationId}/users` — list organization memberships.
- `GET /api/v1/organizations/{organizationId}/users/roles` — list roles.
- `POST /api/v1/organizations/{organizationId}/users` — provision a user identity and membership.
- `PATCH /api/v1/organizations/{organizationId}/users/memberships/{membershipId}/status` — activate/deactivate a membership.
- `PATCH /api/v1/organizations/{organizationId}/users/memberships/{membershipId}/role` — change role.
- `PUT /api/v1/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}` — grant branch access.
- `DELETE /api/v1/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}` — revoke branch access.

User provisioning accepts only identities in the authenticated identity-provider tenant. Email is descriptive and is never an authorization key. Every management operation writes an audit event.

## Validate

```bash
dotnet restore VitaCore.sln
dotnet build VitaCore.sln
dotnet test VitaCore.sln
```

## Health and identity endpoints

- `GET /health/live` — process liveness.
- `GET /health/ready` — PostgreSQL connectivity readiness.
- `GET /openapi/v1.json` — development OpenAPI document.
- `GET /api/v1/identity/me` — authenticated identity, organization memberships, branch access and effective permissions.
