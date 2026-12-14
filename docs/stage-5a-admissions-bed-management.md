# Stage 5A — Inpatient ADT and bed management

**Status: Backend implementation and PostgreSQL validation passed; frontend validation in progress.** This stage is an operational foundation, not a complete hospital information system.

## Implemented backend scope

- Branch-scoped ward creation and listing.
- Branch-scoped bed creation and inventory with AVAILABLE, OCCUPIED, CLEANING, MAINTENANCE and RESERVED states.
- Patient admission with a required Idempotency-Key, patient/ward/bed branch validation and an immutable admission event.
- Database-enforced single active admission per patient and per bed.
- Patient transfer with a mandatory reason; the source bed moves to cleaning and the target bed becomes occupied atomically.
- Discharge request and separate discharge confirmation. A discharge request does not free the bed; confirmation moves it to cleaning.
- Housekeeping-only transition from cleaning to available.
- Bed maintenance/reservation and release workflows with mandatory reason for taking a bed out of service.
- Optimistic concurrency tokens on beds and admissions, database check constraints, append-only admission/bed status events and audit records.
- Permission boundaries: ADT.READ, ADT.MANAGE, BED.READ, BED.MANAGE, HOUSEKEEPING.MANAGE.

## API routes

All routes are under /api/v1/organizations/{organizationId} and require an authorized X-Branch-Id.

| Method | Route | Permission |
|---|---|---|
| GET / POST | /wards | BED.READ / ADT.MANAGE |
| GET / POST | /beds | BED.READ / BED.MANAGE |
| POST | /beds/{bedId}/status | BED.MANAGE |
| POST | /beds/{bedId}/cleaned | HOUSEKEEPING.MANAGE |
| GET / POST | /admissions | ADT.READ / ADT.MANAGE |
| POST | /admissions/{admissionId}/transfer | ADT.MANAGE |
| POST | /admissions/{admissionId}/request-discharge | ADT.MANAGE |
| POST | /admissions/{admissionId}/discharge | ADT.MANAGE |
| GET | /admissions/{admissionId}/events | ADT.READ |

## Safety and integrity invariants

1. The patient, ward and bed must belong to the selected organization and branch.
2. A patient may have only one active admission in a branch; a bed may have only one active admission. PostgreSQL partial unique indexes enforce both invariants under concurrency.
3. An occupied bed cannot be marked available, reserved or under maintenance.
4. A discharge request leaves the bed occupied. Only discharge confirmation moves it to cleaning.
5. A cleaning bed cannot be made available while an active admission references it.
6. Only a housekeeping-authorized actor can complete the cleaning transition.
7. Admission and bed transitions append history and audit records; no hard-delete route exists.

## Validation

- Backend CI on the feature branch: build passed; 53 tests passed, including PostgreSQL ADT lifecycle integration; EF migration discovery and idempotent SQL generation passed; all 12 migrations applied to disposable PostgreSQL 16.
- Frontend API adapter tests and inpatient workspace lint/typecheck/build are pending in the latest frontend CI run.
- Both PRs remain unmerged.

## Remaining Stage 5 work

- Connect the frontend inpatient workspace to live ward, bed, admission, transfer, discharge and housekeeping APIs; keep sample fixtures isolated and unused in the production workspace.
- Add E2E tests for role/branch isolation, concurrent admission attempts, failed transfers, idempotent replay, discharge/housekeeping and bed maintenance.
- Add admission/bed timeline and status-event review UI.
- Add ADT integration adapters only after a hospital's authoritative source, mapping, credentials and operational ownership are configured and tested.
- Continue with Stage 5B patient-flow/queue orchestration and Stage 5C staffing/shift workflows after Stage 5A is validated.

No external HIS/EMR/ADT connection is claimed. Do not use this implementation for live patient care until clinical governance, security, operational validation and deployment review are complete.
