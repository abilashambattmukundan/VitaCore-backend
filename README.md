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
- Audit events for administrative mutations and patient/family/consent changes.
- Patient registration, branch-scoped patient listing, medical-record-number uniqueness and patient consent grant/list/revoke APIs.
- Family records and patient-family membership, with explicit representative/guardian authorizations that can be revoked.
- Individual or family-level insurance coverage metadata using vault-token references, never raw policy/card numbers.
- Opaque identity-provider reference persistence; verification remains pending until a trusted provider integration is connected.
- `GET /api/v1/identity/me`, liveness/readiness endpoints and development OpenAPI.
- Branch-scoped inpatient ADT foundation: wards, bed inventory, admissions, transfers, discharge request/confirmation, housekeeping release, idempotent admission creation, optimistic concurrency and immutable status events.
- Thirteen PostgreSQL EF Core migrations, Docker Compose PostgreSQL, environment template, API integration tests and GitHub Actions validation.

## Important boundaries

This is an evolving backend foundation, not a production-ready clinical system. The current seven EF Core migrations have been validated and applied only to disposable CI PostgreSQL; no production database has been provisioned or migrated. The backend now includes patient registration and consent records, family/representative and insurance metadata, clinical encounters, notes, observations, diagnoses, medication plans, clinical orders, provenance-backed allergy and medication reconciliation, and branch-scoped clinical departments and work queues, and immutable laboratory/imaging result records with append-only amendments result entry-in-error/reopening, auditable order replacement links, Stage 5A ward/bed/admission lifecycle APIs, and Stage 5B patient-flow queue APIs. Medication safety and prescriber privilege use explicit provider contracts with fail-closed unavailable defaults; no governed safety engine or credential verification service is falsely represented as connected. However, consent-purpose enforcement is not yet consistent across every clinical read and command; prescriber credential/privilege verification and a governed medication safety service are not connected, so medication authorization remains blocked. Identity-provider verification and insurer/vault integrations are not connected; identity and insurance records remain pending metadata. Pharmacy, LIS, PACS and other external clinical integrations are not live. No raw national ID, identity document, biometric, insurance card or policy number should be stored. Production audit hardening, real OIDC configuration, key management, external integrations, deployment and security review remain outstanding. Do not place real patient data or credentials in this repository.

## Local development

Requires .NET 10 SDK and PostgreSQL 16+. Start the database with `docker compose up -d postgres`, configure connection/authentication settings using environment variables or .NET user-secrets, then run `dotnet restore VitaCore.sln`, `dotnet build VitaCore.sln` and `dotnet test VitaCore.sln`.

See [docs/development.md](docs/development.md), [docs/architecture.md](docs/architecture.md) and [docs/frontend-integration-contract.md](docs/frontend-integration-contract.md).


## Patient and family API surface

Tenant-owned requests use `X-Organization-Id`; patient and family operations also require an authorized `X-Branch-Id`. These values select context only and are validated against server-resolved membership.

| Endpoint | Purpose |
|---|---|
| `POST /api/v1/organizations/{organizationId}/patients` | Register a patient |
| `GET /api/v1/organizations/{organizationId}/patients` | List patients in the selected branch |
| `GET/POST /api/v1/organizations/{organizationId}/patients/{patientId}/consents` | Read/grant consent |
| `POST /api/v1/organizations/{organizationId}/patients/{patientId}/consents/{consentId}/revoke` | Revoke consent |
| `POST /api/v1/organizations/{organizationId}/patient-families` | Create a family |
| `GET /api/v1/organizations/{organizationId}/patient-families/{familyId}` | Read family and branch-visible members |
| `POST /api/v1/organizations/{organizationId}/patient-families/{familyId}/members` | Link a patient to a family |
| `POST/GET /api/v1/organizations/{organizationId}/patients/{patientId}/representatives` | Grant/list explicit representative authority |
| `POST /api/v1/organizations/{organizationId}/patients/{patientId}/representatives/{authorizationId}/revoke` | Revoke representative authority |
| `POST/GET /api/v1/organizations/{organizationId}/patients/insurance-coverages` | Create/list individual or family coverage metadata |

Family membership does not grant access to a member's clinical record. Representative authority requires a distinct patient, authority code, scope and evidence reference. Insurance coverage must specify exactly one patient or family owner and a `vault:` reference; coverage verification remains pending.


## Clinical medication safety — Stage 4B in progress

The current feature branch adds branch-scoped allergy statement and medication reconciliation APIs. Allergy assertions retain source, reaction, severity, clinical status, recorder and verification attribution; new assertions start unverified. Medication history is recorded in versioned reconciliation snapshots with source-aware statements and an explicit reviewer. Reviewed snapshots are immutable; changes require a new snapshot.

These APIs are not a clinical safety engine. Patient-level allergy reconciliation decisions (including explicit reviewed-no-known-allergies), clinician credential and prescribing privilege verification, consent-purpose enforcement for all clinical reads, and a governed medication interaction/dose service remain incomplete. Medication authorization and dispatch remain blocked. Do not use this branch for live patient care.


## Stage 5A — inpatient ADT and bed management

The backend now exposes branch-scoped ward and bed inventory, admission creation with idempotency, one-active-admission-per-patient/bed database guards, patient transfer, discharge request and confirmation, housekeeping completion, bed maintenance/reservation status, and append-only admission/bed status events. Discharge requests do not release beds; only confirmed discharge moves a bed to cleaning, and only housekeeping can return a cleaning bed to available. Admission and bed state changes use optimistic concurrency and audit events.

The frontend admission workspace now consumes these APIs and does not fall back to visible sample patient/bed data. Live patient details are only requested when the signed-in user has patient-read permission. Frontend CI passed 81 tests across 24 files, lint, typecheck and production build. Stage 5A remains open for browser-level E2E validation and configured hospital integration.

## Stage 5B — patient-flow queue

The backend now supports branch-scoped walk-in check-in, idempotent queue tokens, department call-next, priority triage with a documented reason, pause/resume, consultation start/completion, cancellation and immutable queue event history. Tokens are monotonic per department and branch; they do not reset daily until branch time-zone/token policy configuration exists. Queue permissions require patient-read and department-read scopes, and call/manage actions require active department membership.

Public token display, kiosk provisioning, SMS/push notifications, appointment check-in and clinician auto-assignment are not implemented or claimed. The frontend queue workspace is being connected and validated separately.

## Current feature-branch validation

- Backend: build passed; 53 tests passed, including the ADT lifecycle PostgreSQL API integration test; EF migration discovery and idempotent migration script validation passed; all 12 migrations applied successfully to disposable PostgreSQL 16.
- Frontend Stage 5A: 81 tests across 24 files, lint, TypeScript typecheck and production build passed. Stage 5B queue adapter/workspace changes are undergoing their own validation run.
- Pull requests remain unmerged. These results validate implementation slices, not the entire VitaCore roadmap or readiness for live patient care.
