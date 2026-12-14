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

JWT bearer validation is only registered when both authentication values are configured. Use a real test tenant and API registration; do not add test bypasses or hard-coded tokens.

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
