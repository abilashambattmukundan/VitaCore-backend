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

## First tenant provisioning

The first organization administrator can be created through `POST /api/v1/platform/bootstrap` only when:
- A valid OIDC access token is supplied.
- `Bootstrap:Enabled` is explicitly true.
- A one-time random key of at least 32 characters is supplied in `X-VitaCore-Bootstrap-Key`.
- No organization exists yet.

The caller's validated `tid` + `oid` claims become the initial organization administrator identity. Provisioning creates the first organization, branch, role, baseline permissions, membership and audit event in one serializable transaction. Immediately set `Bootstrap:Enabled=false` and remove the one-time key after successful provisioning. Never commit the key or expose the endpoint publicly while enabled.

## User and branch administration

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

## Database migrations

Migrations are not generated in this initial slice. Review the model and deployment migration strategy, then create and review the first EF Core migration before applying it to any shared database.

## Endpoints

- `GET /health/live` — process liveness.
- `GET /health/ready` — PostgreSQL connectivity readiness.
- `GET /openapi/v1.json` — development OpenAPI document.
- `GET /api/v1/identity/me` — authenticated identity, organization memberships, branch access and effective permissions.
