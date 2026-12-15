# Stage 4 — Clinical Orders, Medication Safety and Department Integration

## Status
IN PROGRESS — the first order-lifecycle slice is implemented on the backend and connected to the encounter workspace on the frontend. Stage 4 is not complete. Stage 3 encounter/EMR foundations remain the baseline. This document is not a validated clinical protocol or clearance for live care.

### Implemented slice (CI validated)
- Common clinical order aggregate for medication, laboratory, imaging, procedure, nursing and referral categories.
- Draft creation, bounded branch-scoped listing/detail, idempotency key handling, department assignment, submit/accept/start/complete/reject/cancel lifecycle methods and immutable status events.
- Organization/branch/patient/encounter ownership, server-side order permissions, audit events, optimistic version concurrency and a PostgreSQL migration.
- Medication order submission requires a referenced passed safety assessment and explicit prescriber authorization. The public API deliberately returns a blocked/unavailable response because a governed medication safety service and server-side prescriber credential verification are not yet connected.
- Stage 4B: append-only allergy statements with source, reaction, severity, clinical status, recorder, verification state and verifier attribution; unverified statements remain explicitly unverified. Marking an assertion entered-in-error now requires a reason and persists the correcting actor and timestamp; the original assertion remains retained. Patient-level review is explicit: UNKNOWN until a review is started, then REVIEWED_NO_KNOWN_ALLERGIES or ALLERGIES_RECORDED. A negative decision is rejected if any active allergy assertion remains, including an unverified one; a positive decision requires at least one verified active allergy and no remaining unverified active allergy statements.
- Stage 4B first slice: versioned medication reconciliation snapshots and source-aware medication statements, with explicit reviewer attribution and immutable reviewed snapshots. A dedicated `MEDICATION.RECONCILE_REVIEW` permission now gates final review separately from `MEDICATION.RECONCILE` capture/read access; both API policy and frontend controls enforce this split. Medication review requires an explicit REVIEWED_NO_CURRENT_MEDICATION or MEDICATIONS_RECORDED decision; the backend rejects a negative decision when a current medication statement exists and rejects a positive decision without one.
- Branch-scoped allergy and medication reconciliation API routes, dedicated permission codes, audited reads/writes, PostgreSQL migration, domain tests and API integration tests are present.
- Frontend encounter workspace includes a permission-gated allergy and medication reconciliation panel backed by typed API services, including reason-required entered-in-error correction. It warns that absent allergy/medication data is not evidence of a negative history.
- Encounter workspace has a typed order API provider and order composer/timeline. Diagnostic completion requires a result reference.
- Stage 4C: branch-scoped clinical department directory, active department membership grants/revocations, member rosters, and department-specific order queues. Queue access requires active department membership. Assignment and order acceptance/execution are restricted to department members; assigned identities must also retain active organization and branch membership.
- Frontend includes a permission-gated department workspace for department administration, membership management and queue viewing. Queue-only users receive only their own department list.
- Stage 4D: immutable clinical result records for laboratory and imaging orders, preliminary/final status, append-only amendments and entry-in-error actions with mandatory reasons, unique supersedes chain, optimistic order versioning and current-result pointer. Laboratory/imaging completion requires the current final result; preliminary, superseded and entered-in-error results are rejected. Entering the current result in error reopens a completed order and requires a replacement final result.
- Stage 4D/4E: department receipt acknowledgements are append-only, audited, restricted to active department members, and require a reviewer other than the result author. They explicitly do not constitute clinical interpretation or sign-off. Replacement orders are idempotent, require a reason, cancel the source order, retain supersedes linkage and carry forward order context. Replacement requires ORDER.REPLACE, ORDER.CANCEL and ORDER.CREATE together.
- Frontend includes result capture, current final-result completion, amendment, entry-in-error and department receipt acknowledgement controls. Manual entry is clearly distinguished from LIS/PACS connectivity; acknowledgement is not clinical interpretation or sign-off.
- Backend full CI passed on commit `cfc8b519527239ac7e7688e48e2a973f20c40e17`: build, 46 tests (including PostgreSQL API integration), EF migration discovery, idempotent migration SQL and application of all 11 migrations to disposable PostgreSQL 16. The latest replacement-permission hardening is undergoing a fresh CI run.
- Frontend full CI passed on commit `273157ef0cceb8858a066d89b216868cdfad74b8`: 72 tests across 22 files, lint, TypeScript typecheck and production build. The final replacement permission UI gate is undergoing a fresh CI run. Both repository PRs remain unmerged.

### Remaining before Stage 4 closeout
- Allergy statement correction/amendment linkage and credentialed reviewer governance. The new medication-review permission is an application permission only; it does not validate professional registration, scope of practice or hospital credentialing.
- Prescriber credential/privilege verification and a governed, versioned medication safety assessment service.
- Department-specific SLA/escalation and on-call routing controls beyond the current accept/start/complete lifecycle. Department result receipt acknowledgement is implemented; it is not clinical interpretation or sign-off.
- Consent-purpose enforcement across clinical reads and commands remains blocked on the hospital-approved purpose/scope/emergency-access matrix. Broader concurrency/idempotency coverage remains. Full replacement-chain navigation and cross-order audit timeline are now implemented through the audited `GET /orders/{orderId}/replacement-chain` endpoint, with cycle, broken-link, patient/encounter-boundary and 100-order limit checks.
- Frontend medication safety assessment screens and full end-to-end lifecycle coverage for department receipt acknowledgement, permissions and concurrent retries. Replacement-chain endpoint coverage now includes an API integration assertion for ordered links and audit history.
- External pharmacy/LIS/PACS integrations remain out of scope until configured and independently validated.

## Goals
1. Establish a common, auditable order lifecycle for medication, laboratory, imaging, procedure, nursing and referral requests.
2. Connect encounter orders to owning department queues without duplicating Pharmacy, Laboratory or Radiology ownership.
3. Add medication reconciliation and safety gates without treating missing or unverified data as safe.
4. Enforce organization, branch, patient, encounter, consent, clinician privilege and audit boundaries on every read and command.
5. Make order creation and lifecycle commands safe under retries and concurrent requests.

## Clinical safety boundaries
- A Stage 3 draft medication plan is not a prescription and must never be auto-converted into an order.
- Medication orders remain non-authorized until an appropriately privileged clinician explicitly reviews and authorizes them. Fail closed when privilege cannot be established.
- Allergy states distinguish UNKNOWN, RECONCILIATION_REQUIRED, REVIEWED_NO_KNOWN_ALLERGIES and ALLERGIES_RECORDED. Any new or changed allergy assertion reopens a completed review; positive review requires every active assertion to be verified. Missing data is not equivalent to no known allergies.
- Medication reconciliation states distinguish UNKNOWN, RECONCILIATION_REQUIRED, REVIEWED_NO_CURRENT_MEDICATION and MEDICATIONS_RECORDED. A negative review is rejected if current medication statements exist; a positive review requires at least one current statement.
- Record allergy substance, reaction, clinical status, verification status, source, onset and recorder. Never infer absence of allergy.
- Do not claim drug-interaction, dose-range, renal/hepatic, pregnancy, paediatric or formulary checks unless a governed, versioned terminology/rules service and required patient context are connected and tested.
- If mandatory medication safety evidence or service is unavailable, block authorization/dispatch with a clear reason. Never silently downgrade to a warning.
- No AI/self-healing process may create, modify, authorize, discontinue or cancel an order or change a medication. Assistive suggestions are not actions; a credentialed human records the decision.
- Do not automatically send orders to a pharmacy, LIS, PACS, device or external provider until the integration, acknowledgement, retry and reconciliation contracts are implemented.
- Never hard-delete orders or clinical events. Corrections use append-only amendments/replacements with actor, reason and linkage.

## Common order model
The order aggregate should include organization, branch, patient and encounter IDs; stable order number; category, code system/code/display and priority; requester identity/time; indication and instructions; lifecycle status and status history; department ownership; cancellation/rejection reason; an idempotency key scoped to organization/requester; optimistic concurrency/version token; external correlation references only; timestamps and append-only audit events.

Categories: MEDICATION, LABORATORY, IMAGING, PROCEDURE, NURSING, REFERRAL.

Suggested lifecycle: DRAFT → SUBMITTED → ACCEPTED → IN_PROGRESS → COMPLETED. Terminal alternatives: REJECTED and CANCELLED. Only valid transitions are accepted. Department acceptance and execution are recorded by the assigned department identity.

Medication orders require coded medication reference, dose value/unit, route, frequency, duration, quantity, start/end timing, indication, substitution policy and prescriber identity. Free text alone is not a verified catalogue entry.

## Medication reconciliation and review
Keep source-reported medications separate from clinician-verified current medications. Record discrepancies as review tasks; never silently overwrite history.

Before medication authorization, require:
- Active encounter and patient in the selected organization and branch.
- Active authenticated identity and server-resolved prescribing privilege.
- Explicit, current medication reconciliation state.
- Allergy reconciliation reviewed by an authorized clinician; UNKNOWN and RECONCILIATION_REQUIRED block authorization.
- Required order fields and documented indication.
- Successful, versioned medication safety assessment when a governed safety service is configured.
- Explicit clinician authorization with timestamp and identity.

A missing safety service produces SAFETY_REVIEW_UNAVAILABLE and blocks authorization. Do not invent interaction results.

## Planned API contract
All routes are under /api/v1/organizations/{organizationId}. Require validated OIDC authentication, matching X-Organization-Id, authorized X-Branch-Id, server-resolved permissions, patient/encounter branch isolation and purpose-appropriate consent checks.

### Orders
- GET /orders?patientId=&encounterId=&category=&status= — bounded branch-scoped search (maximum 100).
- POST /orders — create a draft order; require Idempotency-Key.
- GET /orders/{orderId} — detail with status history.
- POST /orders/{orderId}/submit — submit for department review.
- POST /orders/{orderId}/accept — department acceptance.
- POST /orders/{orderId}/start — mark execution started.
- POST /orders/{orderId}/complete — complete with required outcome/result reference where applicable.
- POST /orders/{orderId}/reject — reject with reason.
- POST /orders/{orderId}/cancel — cancel with reason and authorization check.
- POST /orders/{orderId}/replace — cancel source and create idempotent linked replacement with mandatory reason.
- GET/POST /orders/{orderId}/results/{resultId}/acknowledgements — read or append department receipt acknowledgements; self-acknowledgement is blocked.
- POST /orders/{orderId}/amend — append an amendment linked to the superseded order.

### Medication safety
- GET/POST /patients/{patientId}/allergies — list and record allergy statements.
- POST /patients/{patientId}/allergies/{allergyId}/verify — explicit authorized verification.
- POST /patients/{patientId}/allergies/{allergyId}/entered-in-error — retain and mark an incorrect assertion.
- GET/POST /patients/{patientId}/allergy-reconciliation — list or start patient-level review.
- POST /patients/{patientId}/allergy-reconciliation/{reconciliationId}/review — record explicit no-known-allergy or allergies-recorded decision.
- GET/POST /patients/{patientId}/medication-reconciliation — list or create source-aware snapshots.
- GET/POST /patients/{patientId}/medication-reconciliation/{reconciliationId}/statements — list or add source-aware medication statements.
- POST /patients/{patientId}/medication-reconciliation/{reconciliationId}/review — record explicit no-current-medication or medications-recorded decision.
- POST /orders/{orderId}/medication-safety-assessments — request and persist a versioned assessment; unavailable service blocks authorization.
- POST /orders/{orderId}/authorize-medication — explicit privileged clinician authorization only after all mandatory gates pass.

### Department work queues (implemented first slice)
- GET /departments — active branch department directory (DEPARTMENT.READ).
- GET /departments/my — current actor's active department list (ORDER.DEPARTMENT_QUEUE_READ).
- POST /departments — create a branch department (DEPARTMENT.MANAGE).
- GET/POST /departments/{departmentId}/memberships — list or grant department membership.
- DELETE /departments/{departmentId}/memberships/{membershipId} — revoke membership.
- GET /departments/{departmentId}/queue — membership-scoped submitted/accepted/in-progress order queue.
- POST /orders/{orderId}/assign — requires active department membership for the actor and, when assigned, the target identity.
- POST /orders/{orderId}/accept, /start, /complete and /reject — require active membership in the order's owning department.
- Cancel remains separately permission-gated. Result ownership remains with the appropriate clinical service.

## Planned permissions
Use explicit server-side permissions, not UI roles or client-supplied claims:
- ORDER.READ, ORDER.CREATE, ORDER.SUBMIT, ORDER.CANCEL, ORDER.REPLACE, ORDER.AMEND.
- ORDER.DEPARTMENT_ACCEPT, ORDER.DEPARTMENT_EXECUTE, ORDER.DEPARTMENT_REVIEW.
- MEDICATION.RECONCILE, MEDICATION.SAFETY_REVIEW, MEDICATION.AUTHORIZE.
- ALLERGY.READ, ALLERGY.MANAGE, ALLERGY.VERIFY.
- DEPARTMENT.READ, DEPARTMENT.MANAGE, ORDER.DEPARTMENT_QUEUE_READ, ORDER.DEPARTMENT_REVIEW, ORDER.REPLACE.

Prescribing/medication authorization privileges are separate from general clinical write access. Department staff do not gain prescriber privileges by accepting or executing orders.

## Persistence and isolation
- Add organization, branch, patient and encounter ownership to order aggregates and enforce matching relationships in server queries and database constraints.
- Use composite ownership constraints to prevent cross-tenant or cross-branch references.
- Use restrictive foreign-key deletion for clinical records.
- Add unique constraints for order numbers and idempotency keys within their intended scope.
- Persist immutable order status events, safety assessment version/results and audit events.
- Add concurrency tokens and test simultaneous commands.
- Filter queries by resolved organization and branch before loading patient-linked records.

## Required validation
Backend tests must cover domain transitions, required fields, missing/insufficient privilege, inactive membership, wrong organization/branch, department mismatch, non-prescriber medication authorization, patient/encounter relationship, consent-purpose enforcement, idempotency, stale versions, concurrent commands, allergy unknown vs reviewed-no-known-allergies, unavailable safety service blocking, and audit events for every material action. Validate EF migration discovery, idempotent SQL and migrations/integration against disposable PostgreSQL.

Frontend must use typed providers and the shared authenticated API client; provide encounter-linked order composition/timeline, explicit allergy and reconciliation states, medication authorization with blocking reasons, department work queues, accessible validation and responsive/loading/error/empty states. Test permission gating, transitions, safety blocks, retries and API errors. Do not invent endpoints or claim unsupported integrations are live.

## Delivery sequence
1. Add domain model, permissions and database migration.
2. Implement branch/tenant/encounter-scoped order APIs and lifecycle with idempotency/concurrency.
3. Implement allergy and medication reconciliation records, explicit review decisions and fail-closed medication authorization gates — first slice delivered; prescriber and governed safety provider remain blocked.
4. Implement department master data, membership grants/revocations and membership-scoped work queues — first slice delivered; result acknowledgement, SLAs and result linkage remain.
5. Connect frontend workspaces to verified API contracts; unsupported integrations remain explicitly unavailable.
6. Run backend and frontend validation, inspect the complete diff and update closeout documentation.

Stage 4 is complete only when both repositories pass full CI validation and implemented behavior matches this contract. Production clinical use additionally requires external integrations, credential/privilege governance, clinical safety review and deployment controls.
