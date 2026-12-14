# Architecture baseline

## Dependency direction

`Domain <- Application <- Infrastructure`; the API is the composition root and depends on Application and Infrastructure. Domain has no dependency on EF Core, ASP.NET Core or external providers.

## Identity and tenant boundary

- A validated OIDC access token is the authentication proof. Configure issuer/authority and audience before exposing the API.
- The local identity mapping uses the validated `tid` + `oid` claim pair. Email is descriptive only and never an authorization key.
- Organization membership, role permissions and branch membership are loaded from PostgreSQL. Browser-supplied organization/branch IDs are selectors, not grants.
- An identity without an active local membership is denied except for the guarded, one-time first-tenant bootstrap route.
- User administration policies require an explicit selected organization and effective permission resolved from PostgreSQL.
- User and branch membership changes are scoped to the selected organization; role and branch ownership are checked server-side.

## Tenant data isolation

Every tenant-owned aggregate must carry an organization identifier. Queries and writes must be scoped server-side from resolved access context; branch-owned records must additionally enforce branch membership. Cross-tenant foreign keys must be prohibited. UI filtering is never an authorization boundary.

## Audit and clinical safety

User provisioning, membership status changes, role changes, branch grants/revocations and initial tenant bootstrap create audit records. A production audit writer, tamper-evident storage, retention controls, redaction, correlation propagation and access review are not implemented yet. Clinical records, consent, prescriptions, orders, identity verification and external integrations are not implemented in this foundation.

## Authentication

JWT bearer validation is registered only when both `Authentication:Authority` and `Authentication:Audience` are configured. No development token bypass is provided. Configure the exact issuer, audience, signing-key rotation and provider-specific validation in each environment.
