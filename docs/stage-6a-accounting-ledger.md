# Stage 6A — General ledger and journal controls

**Status: Implementation in progress; EF model parity, PostgreSQL migration and API integration validation pending.**

## Scope

- Branch-scoped chart of accounts with account code, account type, normal balance and active state.
- Account normal balance is constrained by type: assets/expenses are debit-normal; liabilities/equity/income are credit-normal.
- Fiscal periods with non-overlap validation, open/closed state and mandatory close reason/actor/time.
- Draft journal entries with branch-scoped account lines and idempotent creation.
- Journal lines require exactly one positive debit or credit amount, two-decimal precision and unique line numbers.
- Posting requires at least two lines, equal positive debit/credit totals, active same-branch accounts and an open fiscal period containing the journal date.
- Posted journals are immutable through the API. Posting retries return the already-posted entry.
- Reversals are separate posted journals with debit/credit sides swapped, mandatory reason, source linkage, idempotency and single-reversal protection.
- Period close is blocked while draft journals remain.
- Read and write access is branch-scoped and audited.
- Permissions: ACCOUNT.READ/MANAGE, PERIOD.READ/MANAGE, JOURNAL.READ/CREATE/POST/REVERSE.

## Deliberate exclusions

No automated posting from patient Billing, accounts receivable/payable, vendor invoices, purchase-order accruals, bank feeds/reconciliation, tax/VAT/GST, statutory financial statements, payroll journals, consolidation, external ERP or audit opinion is claimed. Manual journals must not be treated as an audited statutory ledger without subsequent controls and professional review.

## Validation gates

- Domain tests for account normal balance, period closure, journal-line validity, balanced posting and reversal protection.
- PostgreSQL API integration tests for account setup, period overlap, draft idempotency, posting, unbalanced rejection, reversal replay and close-period guard.
- EF snapshot parity, migration discovery, idempotent SQL and application to disposable PostgreSQL.
- Frontend provider and workspace tests, lint, strict typecheck and production build.
- Browser E2E for branch isolation, permissions, duplicate journal retries and posted-journal immutability.
