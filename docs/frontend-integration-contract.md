# Frontend integration contract — identity and administration

Base URL: `/api/v1` (same-origin deployment is recommended).

## Authentication

Use the configured OIDC authorization-code flow with PKCE. The API validates access tokens; do not send ID tokens as API credentials. Prefer a same-origin backend-for-frontend / secure HttpOnly cookie architecture when available. Never persist tokens or patient data in local storage.

## Request context

- `Authorization: Bearer <access-token>` — validated OIDC access token.
- `X-Organization-Id: <guid>` — selects an organization only when the authenticated subject has an active membership.
- `X-Branch-Id: <guid>` — selects a branch only when it belongs to the selected organization and the subject has active branch membership.

Unknown or unauthorized selectors return 403. Client state is not proof of access. User administration requires an explicit organization selector even if the user has access to only one organization.

## First-time tenant bootstrap

`POST /api/v1/platform/bootstrap` is available only while `Bootstrap:Enabled=true`, with a valid authenticated OIDC subject and the configured one-time key in `X-VitaCore-Bootstrap-Key`. It succeeds only when no organization exists. The authenticated caller becomes both the first global platform owner and first organization administrator. The initial organization, branch, role, permission links, memberships, platform operator record and audit event are written in a serializable transaction. Disable the setting and remove the key immediately after successful provisioning.

## Platform administration

Only an active global `PLATFORM_OWNER` can call:
- `GET /platform/organizations` — list tenants.
- `PATCH /platform/organizations/{organizationId}/status` with `{"isActive":true|false}` — activate or suspend a tenant.

Platform operator access is independent of tenant membership. Platform tenant status changes are audited.

## `GET /identity/me`

Requires a validated bearer token with `tid` and `oid` claims and an active local VitaCore membership. Returns effective organizations, roles, permissions and branch access.

## Organization user administration

All routes require `X-Organization-Id` and the corresponding server-resolved permission.

| Method | Endpoint | Permission |
|---|---|---|
| GET | `/organizations/{organizationId}/users` | `IDENTITY.USER_READ` |
| GET | `/organizations/{organizationId}/users/roles` | `IDENTITY.USER_READ` |
| POST | `/organizations/{organizationId}/users` | `IDENTITY.USER_MANAGE` |
| PATCH | `/organizations/{organizationId}/users/memberships/{membershipId}/status` | `IDENTITY.USER_MANAGE` |
| PATCH | `/organizations/{organizationId}/users/memberships/{membershipId}/role` | `IDENTITY.USER_MANAGE` |
| PUT | `/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}` | `IDENTITY.USER_MANAGE` |
| DELETE | `/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}` | `IDENTITY.USER_MANAGE` |

User creation requires `issuerTenantId`, `subjectObjectId`, `roleId` and `branchIds`. The issuer tenant must match the authenticated administrator's validated `tid`; role and branch IDs are checked against the selected organization. Email is descriptive only, never an authorization key.

## Status codes

- `200` — resource returned.
- `201` — user membership or tenant provisioned.
- `204` — membership/role/branch mutation completed.
- `401` — token missing, invalid or expired.
- `403` — missing claims, membership or required permission; unauthorized organization/branch selector.
- `404` — resource not found or bootstrap disabled.
- `409` — bootstrap already completed or duplicate membership.
- `400` — invalid organization, role, branch or request data.

Do not connect patient, clinical, billing or workforce screens to guessed endpoints. Those contracts will be added feature-by-feature with authorization, consent and audit requirements.


## Identity response contract

`GET /identity/me` returns:
- `identityId`, `issuerTenantId`, `displayName`, `email`.
- `organizations[]` with organization ID/name/slug, membership ID, role code/name, effective permission codes and authorized branches.
- `selectedOrganizationId` and `selectedBranchId`, reflecting the request selectors when supplied.

The frontend must use the returned organization and branch lists as the available selector options. It must never treat a cached selection as authorization; every API request is independently checked by the server.

## Organization user list response

`GET /organizations/{organizationId}/users` returns each membership with identity and role details plus its active branch grants:
`branches: [{ branchId, branchName, branchCode }]`.
The list is scoped to the selected organization. Only active branch grants to active branches are returned.

## Authentication configuration and CORS

Outside the automated Testing environment, the API fails fast when either OIDC Authority or Audience is missing. There is no anonymous or development-token bypass. Configure the API registration to issue access tokens for the configured audience and ensure the SPA requests that API scope. Configure explicit frontend origins in `Cors:AllowedOrigins`; credentials are enabled only for those origins. Allowed request headers include Authorization and the organization/branch selectors.

## Stage 2 — Patient registry and family services

All patient and family endpoints require a validated bearer token, explicit organization selector, selected authorized branch, and the relevant effective permission. Responses are scoped to active patients in that branch. The server independently validates the organization/branch context; frontend visibility is not an authorization boundary.

| Method | Endpoint | Permission | Purpose |
|---|---|---|---|
| GET | `/organizations/{organizationId}/patients?search={text}` | `PATIENT.READ` | List up to 100 active branch patients; optional search matches MRN, given name, family name or preferred name |
| POST | `/organizations/{organizationId}/patients` | `PATIENT.MANAGE` | Register a patient in the selected branch; MRN is unique within the organization |
| GET | `/organizations/{organizationId}/patients/{patientId}/consents` | `PATIENT.READ` | Read patient consent history |
| POST | `/organizations/{organizationId}/patients/{patientId}/consents` | `PATIENT.MANAGE` | Grant a consent record and write an audit event |
| POST | `/organizations/{organizationId}/patients/{patientId}/consents/{consentId}/revoke` | `PATIENT.MANAGE` | Revoke an effective consent and write an audit event |
| GET | `/organizations/{organizationId}/patient-families?search={text}` | `PATIENT.READ` | List up to 100 families with at least one active patient in the selected branch; member count is branch-scoped |
| POST | `/organizations/{organizationId}/patient-families` | `PATIENT.FAMILY_MANAGE` | Create a family; optional first patient link is committed with the family in one database save |
| GET | `/organizations/{organizationId}/patient-families/{familyId}` | `PATIENT.READ` | Read family details and members visible in the selected branch |
| POST | `/organizations/{organizationId}/patient-families/{familyId}/members` | `PATIENT.FAMILY_MANAGE` | Link another active patient from the selected branch |

Patient and family search text is limited to 100 characters. Results are capped at 100 records per request. A family is listed only when it has an active patient member in the selected branch. Family membership does not grant representative authority; representative authorizations remain a separate, explicit, scoped workflow.

Patient registration returns a minimal demographic summary and does not expose phone/email in directory results. Consent evidence must be represented by a secure evidence reference; do not send document contents or raw identity numbers through these endpoints.

The organization patient registry frontend now consumes these contracts. The patient self-service portal, appointment booking, clinical records, document delivery, insurer verification and representative authority management remain separate integrations and must not be represented as live patient-facing capabilities.
