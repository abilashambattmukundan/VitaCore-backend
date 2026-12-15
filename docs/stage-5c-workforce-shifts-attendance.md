# Stage 5C — Workforce, shifts, attendance and leave

**Status: Implementation in progress; CI and PostgreSQL integration validation pending.**

## Implemented slice

- Branch-scoped staff profiles linked to existing active organization identities and branch memberships; this workflow does not create login identities.
- Staff profiles contain only workforce identifiers and employment metadata required by this slice. No salary, bank, tax, medical or credential evidence is stored here.
- Branch-scoped shift templates with local start/end times and optional active department code.
- Date-based shift assignments with branch ownership, staff/shift validation, optimistic concurrency and unique one-assignment-per-staff-per-day protection.
- Shift cancellation requires a reason and retains that reason.
- Manual attendance check-in requires an idempotency key and a scheduled assignment for the same date. Check-out is a separate, single-use action. Source is explicitly MANUAL; no biometric or device attendance is claimed.
- Leave requests use explicit leave categories, date validation, overlap checks against pending/approved requests, mandatory review reasons and reviewer attribution. Requesters cannot approve their own requests.
- Server-side permissions: STAFF.READ, STAFF.MANAGE, SHIFT.READ, SHIFT.MANAGE, ATTENDANCE.READ, ATTENDANCE.MANAGE and WORKFORCE.LEAVE_REVIEW.
- All routes require authenticated identity, active organization/branch membership, selected organization/branch scope and audit events.

## API routes

All routes are under /api/v1/organizations/{organizationId}/workforce and require X-Branch-Id.

| Method | Route | Permission |
|---|---|---|
| GET / POST | /staff | STAFF.READ / STAFF.MANAGE |
| GET / POST | /shifts | SHIFT.READ / SHIFT.MANAGE |
| GET / POST | /assignments | SHIFT.READ / SHIFT.MANAGE |
| POST | /assignments/{assignmentId}/cancel | SHIFT.MANAGE |
| GET | /attendance | ATTENDANCE.READ |
| POST | /attendance/check-in | ATTENDANCE.MANAGE |
| POST | /attendance/{attendanceId}/check-out | ATTENDANCE.MANAGE |
| GET / POST | /leave-requests | STAFF.READ / STAFF.MANAGE |
| POST | /leave-requests/{requestId}/review | STAFF.READ + WORKFORCE.LEAVE_REVIEW |

## Deliberate exclusions

- Payroll calculation, statutory deductions, tax, PF/ESI, payslips, bank disbursement and accounting integration.
- Biometric readers, GPS attendance, mobile device provisioning and external time-clock integrations.
- Professional licence/credential verification and clinical privilege decisions.
- Advanced roster rules (rotations, overtime, night differentials, public holidays, minimum staffing, fatigue constraints and on-call scheduling).
- External HRMS or payroll integrations.

Do not treat manual attendance as device-verified. Do not grant clinical privileges from a workforce profile or an expiry date. Do not mark this stage complete until PostgreSQL migration and API integration tests, frontend tests/lint/typecheck/build and role/branch browser E2E have passed.
