# Stage 6A — General ledger and journal controls

**Status: Backend implementation, EF model parity and PostgreSQL CI validated; frontend and browser gates remain open.**

## Scope

- Branch-scoped chart of accounts with account code, account type, normal balance and active state.
- Account normal balance is constrained by type: assets/expenses are debit-normal; liabilities/equity/income are credit-normal.
- Fiscal periods with non-overlap validation, open/closed state and mandatory close reason/actor/time.
- Draft journal entries with branch-scoped account lines and idempotent creation.
- Journal lines require exactly one positive debit or credit amount, two-decimal precision and unique line numbers.
- Posting requires at least two lines, equal positive debit/credit totals, active same-branch accounts and an open fiscal period containing the journal date.
- Posted journals are immutable through the API. Posting retries return the already-posted entry.
- Reversals are separate posted journals with debit/credit sides swapped, mandatory reason, source linkage, idempotency and single-reversal protection.
- Trial balance aggregates posted journal lines by active ledger account for a selected branch fiscal period and reports total debit/credit equality.
- Period close is blocked while draft journals remain.
- Read and write access is branch-scoped and audited.
- Permissions: ACCOUNT.READ/MANAGE, PERIOD.READ/MANAGE, JOURNAL.READ/CREATE/POST/REVERSE.

## Deliberate exclusions

No automated posting from patient Billing, accounts receivable/payable, vendor invoices, purchase-order accruals, bank feeds/reconciliation, tax/VAT/GST, statutory financial statements, payroll journals, consolidation, external ERP or audit opinion is claimed. Manual journals must not be treated as an audited statutory ledger without subsequent controls and professional review.

## Validation gates

- Domain tests for account normal balance, period closure, journal-line validity, balanced posting and reversal protection: passed.
- PostgreSQL API integration tests for account setup, period overlap, draft idempotency, posting, unbalanced rejection, reversal replay and close-period guard: passed.
- EF snapshot parity, migration discovery, idempotent SQL and all 15 migrations applied to disposable PostgreSQL: passed.
- Frontend provider and workspace tests, lint, strict typecheck and production build remain in validation.
- Browser E2E for branch isolation, permissions, duplicate journal retries and posted-journal immutability remains open.

Backend CI passed on feature commit 111f07b75128a7ef045b0c2f22f69762e23eeb03: build, 72 tests, migration discovery, idempotent migration SQL and all 15 migrations applied to disposable PostgreSQL 16. CI: https://github.com/abilashambattmukundan/VitaCore-backend/actions/runs/49506121905.
