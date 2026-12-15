# Stage 6C — Accounts payable and three-way invoice matching

## Objective

Introduce a controlled accounts-payable workflow that reconciles supplier invoices against an issued purchase order and recorded goods receipts before an invoice can be approved for accounting. This stage does not initiate bank transfers or claim integration with an external ERP.

## Required lifecycle

1. **Capture** — record supplier invoice number, invoice date, due date, currency, tax summary, supplier reference and invoice lines. Store only the minimum supplier data required for AP; do not store payment-card or bank credentials.
2. **Duplicate protection** — enforce a normalized supplier + invoice-number uniqueness boundary within an organization. Idempotency keys protect retries; reusing a key with a different payload must conflict.
3. **Three-way match** — match each invoice line to an issued purchase-order line and one or more posted goods-receipt lines. Validate supplier, branch, currency, unit, quantity, unit price, tax and received quantity. Never treat an unreceived quantity as received.
4. **Exception handling** — unmatched, over-billed, over-received, price-variance and tax-variance cases enter an explicit exception/hold state. Variance tolerances must be organization-configured and approved; no silent hard-coded tolerance.
5. **Review and approval** — require a reviewer distinct from the invoice creator and preserve the decision reason, actor and timestamp. A reviewer cannot approve an invoice with unresolved exceptions.
6. **Accounting hand-off** — after approval, create a balanced draft journal using explicitly mapped AP, expense/inventory and tax accounts. Posting remains a separate permissioned action and is allowed only in an open fiscal period. Do not automatically post goods receipts or infer inventory accounting treatment.
7. **Audit and concurrency** — append immutable lifecycle events; use optimistic concurrency, idempotent commands and transactional updates across invoice, match results and journal hand-off.

## API and domain acceptance criteria

- Every record is organization- and branch-scoped; every query and foreign key is constrained to that scope.
- Vendor must be active and match the PO vendor; PO must be issued and belong to the selected branch.
- Goods receipt references must belong to the same PO and branch; cumulative invoiced quantities cannot exceed accepted receipt quantities, including across concurrent invoices.
- Duplicate invoice detection must be enforced by a database constraint, not only a preflight query.
- Invoice capture, matching, exception resolution, review, approval and journal hand-off are distinct transitions with explicit permission policies.
- Creator/reviewer separation is enforced server-side.
- Approval cannot bypass unresolved match exceptions or missing account mappings.
- Currency conversion, withholding tax, GST treatment and rounding rules require organization-approved configuration and accounting policy; do not invent defaults.
- All mutations write correlated audit events in the same transaction.
- API responses expose match outcomes and exceptions without exposing secrets or bank credentials.

## Required automated validation

- Same supplier invoice number duplicate across concurrent requests.
- Same idempotency key with same and different payloads.
- Cross-organization and cross-branch PO/receipt reference rejection.
- Inactive vendor, unissued PO and unreceived quantity rejection.
- Partial receipts and multiple receipts for one PO line.
- Over-invoicing across two invoices under concurrency.
- Price/tax variance hold and approved-tolerance boundary tests.
- Creator cannot approve own invoice; unresolved exception cannot be approved.
- Journal hand-off balanced, idempotent and blocked for closed periods or missing mappings.
- Full PostgreSQL integration tests and migration idempotency.

## Explicit exclusions and external dependencies

- No bank transfer, payment initiation, cheque printing or bank reconciliation in this stage.
- No automatic GST, TDS, withholding or foreign-exchange interpretation without approved jurisdictional rules.
- No automatic inventory capitalization or pharmacy stock posting.
- No vendor portal or external ERP connection until interface contracts, authentication, reconciliation and operational ownership are approved.

## Exit gate

Stage 6C is complete only when the domain, API, persistence migration, authorization policies, frontend workspace, audit trail, concurrency controls and required integration tests are implemented and pass CI on both repositories. Production use additionally requires finance-owner approval of account mappings, variance tolerances, tax rules and segregation-of-duties policy.


## Implementation checkpoint

Implemented in the backend branch:
- Supplier invoice and invoice-line domain records with state/version tracking and distinct creator, matcher and approver identities.
- EF Core mappings, model snapshot and PostgreSQL migration for supplier invoice persistence.
- Branch-scoped invoice register and capture APIs with duplicate and idempotency constraints.
- Three-way match operation against purchase-order lines and recorded goods receipts. Matching takes row locks on the referenced purchase-order lines while calculating cumulative invoiced quantities.
- Exact unit and unit-price checks; unresolved mismatches leave the invoice in an exception state and block approval.
- Creator-only invoice-line correction for draft/exception invoices, atomically replacing the lines and resetting the invoice to draft for a fresh match.
- Explicit journal handoff from approved invoices to balanced draft journal entries, with debit allocations aggregated by ledger account, an active liability credit account, open-period validation and no automatic posting.
- Immutable organization base-currency configuration; journal handoff is blocked for unconfigured organizations or invoices in another currency.
- Creator cannot perform the matching review; approver must be distinct from both creator and matcher.
- Permission policies for invoice read, capture, match and approval, plus audit events for capture, access, match and approval.

Still open:
- Persisted, line-specific exception records and authorized exception resolution; current correction endpoint replaces invoice lines but does not yet retain per-exception resolution history.
- Configured tolerance rules and tax/rounding policy.
- Persisted, line-specific exception records and authorized exception resolution.
- New purchase orders now inherit the explicitly configured organization base currency, and invoice matching compares invoice and PO currencies. Legacy purchase orders remain null until reconciled; those invoices stay in exception state.
- Approved FX workflow for foreign-currency invoices; current journal handoff rejects invoices that differ from the organization base currency.
- Integration coverage for invoice capture/matching concurrency, journal mapping/SoD, and successful CI on the final latest commit.
- PostgreSQL integration coverage for concurrent duplicate capture and concurrent over-invoicing, plus successful full CI on the latest commit.

This checkpoint is progress, not the Stage 6C exit gate.