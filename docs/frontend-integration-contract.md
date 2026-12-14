# Frontend integration contract — identity slice

Base URL: `/api/v1` (same-origin deployment is recommended).

## Authentication

Use the configured OIDC authorization-code flow with PKCE. The API validates access tokens; do not send ID tokens as API credentials. Prefer a same-origin backend-for-frontend / secure HttpOnly cookie architecture when available. Never persist tokens or patient data in local storage.

## Request context

Optional headers:

- `X-Organization-Id: <guid>` — selects an organization only when the authenticated subject has an active membership.
- `X-Branch-Id: <guid>` — selects a branch only when it belongs to the selected organization and the subject has active branch membership.

Unknown or unauthorized selectors return 403. Client state is not proof of access.

## `GET /api/v1/identity/me`

Requires a validated bearer token with `tid` and `oid` claims and an active local VitaCore membership.

Response shape (illustrative IDs and values only):

```json
{
  "identityId": "00000000-0000-0000-0000-000000000000",
  "displayName": "Example User",
  "email": "user@example.invalid",
  "organizations": [{
    "organizationId": "00000000-0000-0000-0000-000000000000",
    "name": "Example Hospital",
    "slug": "example-hospital",
    "membershipId": "00000000-0000-0000-0000-000000000000",
    "roleCode": "HOSPITAL_ADMIN",
    "roleName": "Hospital Administrator",
    "permissions": ["PATIENT.READ"],
    "branches": [{ "branchId": "00000000-0000-0000-0000-000000000000", "name": "Main", "code": "MAIN" }]
  }],
  "selectedOrganizationId": null,
  "selectedBranchId": null
}
```

No seed identities or memberships are included. An unmapped identity receives 403.

## Status codes

- `200` — effective identity and memberships returned.
- `401` — token missing, invalid or expired (once JWT configuration is enabled).
- `403` — missing claims, inactive/unmapped identity, or unauthorized organization/branch selector.

Do not connect patient, clinical, billing or workforce screens to guessed endpoints. Those contracts will be added feature-by-feature with authorization and audit requirements.
