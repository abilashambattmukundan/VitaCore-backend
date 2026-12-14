# Stage 5B — Patient-flow queue

**Status: Backend implementation and PostgreSQL validation passed; frontend CI validation is in progress.**

## Implemented backend workflows

- Branch-scoped queue check-in for active patients and active clinical departments.
- Walk-in check-in only; appointment check-in is not claimed until an appointment service is integrated.
- Idempotency-Key required for every check-in. Replaying the same key and payload returns the original entry; reusing the key with different patient/department/visit type is rejected.
- A monotonic queue token sequence per organization, branch and department. Tokens do not reset daily; a configurable local-day reset policy is intentionally deferred until branch time-zone and token policy settings exist.
- Routine priority on check-in. Priority changes require QUEUE.TRIAGE and a documented reason.
- Call-next selects urgent before priority before routine, then earliest check-in. Only active members of the selected clinical department may call or manage its queue.
- Lifecycle: WAITING → CALLED → IN_CONSULTATION → COMPLETED; WAITING/CALLED may be PAUSED and resumed; WAITING/CALLED/PAUSED may be CANCELLED with a reason.
- Optimistic concurrency, immutable queue event history, audit records and branch/organization scoping.
- Queue read/check-in/call/manage/triage policies require patient-read and department-read permissions. Patient identifiers are not returned to roles lacking patient-read authorization.

## API routes

All routes are under /api/v1/organizations/{organizationId}/queue and require an authorized X-Branch-Id.

| Method | Route | Permission |
|---|---|---|
| GET | /entries | QUEUE.READ + PATIENT.READ + DEPARTMENT.READ |
| POST | /check-ins | QUEUE.CHECK_IN + PATIENT.READ + DEPARTMENT.READ |
| POST | /departments/{departmentId}/call-next | QUEUE.CALL_NEXT + PATIENT.READ + DEPARTMENT.READ |
| POST | /entries/{queueEntryId}/status | QUEUE.MANAGE + PATIENT.READ + DEPARTMENT.READ |
| POST | /entries/{queueEntryId}/priority | QUEUE.TRIAGE + PATIENT.READ + DEPARTMENT.READ |
| GET | /entries/{queueEntryId}/events | QUEUE.READ + PATIENT.READ + DEPARTMENT.READ |

## Explicitly not implemented

- No public token display or kiosk endpoint. Device provisioning and public-data minimization must be designed first.
- No SMS, push or other notification is sent. Provider credentials and delivery policy are not configured.
- No appointment booking/check-in integration.
- No clinician directory or automatic clinician assignment.
- No predictive wait-time claim; the API reports observed elapsed wait only.

## Validation

- Backend CI passed: build, 59 tests (including PostgreSQL queue lifecycle, idempotency, triage, event immutability), EF migration discovery, idempotent migration script and application of all 13 migrations to disposable PostgreSQL 16.
- Frontend API adapter and workspace validation is tracked separately; do not mark Stage 5B complete until that CI passes.
