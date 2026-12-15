# Stage 6B — procurement, approvals and goods receipt

**Status: Implementation in progress; EF model parity, PostgreSQL migration and API integration validation pending.**

## Implemented slice

- Branch-scoped supplier/vendor registration. New vendors start UNDER_REVIEW; separate reviewers approve or block them with a reason. Vendor review uses optimistic concurrency.
- Department purchase requisitions with item lines, quantity/unit, estimated unit price, required-by date, requester and idempotent creation.
- Only the requester can submit their own draft. A different authorized reviewer must approve or reject a submitted requisition with a reason.
- Purchase orders can be created only from approved requisitions and active vendors. One purchase order is linked to each requisition.
- Purchase orders are created as drafts and require a separate issue action by an identity other than the creator.
- Partial and complete goods receipts are append-only, idempotent and linked to purchase order lines.
- Received quantities cannot exceed remaining ordered quantities. Purchase order and requisition lifecycle states track partial/complete receipt.
- Branch/organization ownership, role permissions, optimistic concurrency and audit events are enforced.

## Deliberate exclusions

No supplier RFQ/tendering, multi-quote evaluation, contract lifecycle, vendor payment, accounts payable invoice matching, tax compliance, pharmacy stock/batch posting, inventory adjustments, external supplier portals or ERP integrations are claimed. Goods receipt is an operational receipt record only; it does not update Pharmacy inventory.

## Validation gates

- Domain tests for vendor/requisition separation of duties, order issue and quantity over-receipt.
- PostgreSQL integration test for vendor approval, requisition idempotency and review, purchase order issue, partial receipt, duplicate retry, over-receipt rejection and final receipt.
- EF snapshot parity, migration discovery, idempotent SQL and disposable PostgreSQL migration application.
- Frontend provider/workspace tests, lint, strict TypeScript and production build.
- Browser E2E for branch isolation, role matrix, duplicate submissions and concurrent receipt attempts.
