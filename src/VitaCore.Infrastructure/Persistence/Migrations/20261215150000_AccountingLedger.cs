using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215150000_AccountingLedger")]
public sealed class AccountingLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."ledger_accounts" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "Code" varchar(32) NOT NULL,
          "Name" varchar(160) NOT NULL, "AccountTypeCode" varchar(24) NOT NULL,
          "NormalBalanceCode" varchar(8) NOT NULL, "CreatedByIdentityId" uuid NOT NULL, "IsActive" boolean NOT NULL,
          CONSTRAINT "FK_ledger_accounts_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_ledger_accounts_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_ledger_accounts_actor" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_ledger_accounts_type" CHECK ("AccountTypeCode" IN ('ASSET','LIABILITY','EQUITY','INCOME','EXPENSE')),
          CONSTRAINT "CK_ledger_accounts_normal_balance" CHECK ((("AccountTypeCode" IN ('ASSET','EXPENSE') AND "NormalBalanceCode" = 'DEBIT') OR ("AccountTypeCode" IN ('LIABILITY','EQUITY','INCOME') AND "NormalBalanceCode" = 'CREDIT')))
        );
        CREATE UNIQUE INDEX "IX_ledger_accounts_OrganizationId_BranchId_Code" ON "vitacore"."ledger_accounts" ("OrganizationId","BranchId","Code");
        CREATE INDEX "IX_ledger_accounts_BranchId" ON "vitacore"."ledger_accounts" ("BranchId");
        CREATE INDEX "IX_ledger_accounts_CreatedByIdentityId" ON "vitacore"."ledger_accounts" ("CreatedByIdentityId");

        CREATE TABLE "vitacore"."fiscal_periods" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PeriodCode" varchar(32) NOT NULL,
          "StartsOn" date NOT NULL, "EndsOn" date NOT NULL, "StatusCode" varchar(16) NOT NULL,
          "CreatedByIdentityId" uuid NOT NULL, "ClosedByIdentityId" uuid NULL,
          "ClosedAtUtc" timestamptz NULL, "CloseReason" varchar(1000) NULL,
          CONSTRAINT "FK_fiscal_periods_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_fiscal_periods_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_fiscal_periods_created_by" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_fiscal_periods_closed_by" FOREIGN KEY ("ClosedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_fiscal_periods_status" CHECK ("StatusCode" IN ('OPEN','CLOSED')),
          CONSTRAINT "CK_fiscal_periods_dates" CHECK ("EndsOn" >= "StartsOn")
        );
        CREATE UNIQUE INDEX "IX_fiscal_periods_OrganizationId_BranchId_PeriodCode" ON "vitacore"."fiscal_periods" ("OrganizationId","BranchId","PeriodCode");
        CREATE INDEX "IX_fiscal_periods_BranchId" ON "vitacore"."fiscal_periods" ("BranchId");
        CREATE INDEX "IX_fiscal_periods_CreatedByIdentityId" ON "vitacore"."fiscal_periods" ("CreatedByIdentityId");
        CREATE INDEX "IX_fiscal_periods_ClosedByIdentityId" ON "vitacore"."fiscal_periods" ("ClosedByIdentityId");

        CREATE TABLE "vitacore"."journal_entries" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "FiscalPeriodId" uuid NOT NULL,
          "JournalNumber" varchar(48) NOT NULL, "JournalDate" date NOT NULL, "Description" varchar(1000) NOT NULL,
          "CreatedByIdentityId" uuid NOT NULL, "IdempotencyKey" varchar(120) NOT NULL,
          "StatusCode" varchar(16) NOT NULL, "DebitTotal" numeric(18,2) NOT NULL, "CreditTotal" numeric(18,2) NOT NULL,
          "PostedByIdentityId" uuid NULL, "PostedAtUtc" timestamptz NULL,
          "ReversalOfJournalId" uuid NULL, "ReversedByJournalId" uuid NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_journal_entries_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_period" FOREIGN KEY ("FiscalPeriodId") REFERENCES "vitacore"."fiscal_periods" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_created_by" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_posted_by" FOREIGN KEY ("PostedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_reversal_of" FOREIGN KEY ("ReversalOfJournalId") REFERENCES "vitacore"."journal_entries" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_entries_reversed_by" FOREIGN KEY ("ReversedByJournalId") REFERENCES "vitacore"."journal_entries" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_journal_entries_status" CHECK ("StatusCode" IN ('DRAFT','POSTED')),
          CONSTRAINT "CK_journal_entries_totals" CHECK ("DebitTotal" >= 0 AND "CreditTotal" >= 0),
          CONSTRAINT "CK_journal_entries_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_journal_entries_OrganizationId_BranchId_JournalNumber" ON "vitacore"."journal_entries" ("OrganizationId","BranchId","JournalNumber");
        CREATE UNIQUE INDEX "IX_journal_entries_OrganizationId_BranchId_CreatedByIdentityId_IdempotencyKey" ON "vitacore"."journal_entries" ("OrganizationId","BranchId","CreatedByIdentityId","IdempotencyKey");
        CREATE UNIQUE INDEX "IX_journal_entries_ReversalOfJournalId" ON "vitacore"."journal_entries" ("ReversalOfJournalId") WHERE "ReversalOfJournalId" IS NOT NULL;
        CREATE UNIQUE INDEX "IX_journal_entries_ReversedByJournalId" ON "vitacore"."journal_entries" ("ReversedByJournalId") WHERE "ReversedByJournalId" IS NOT NULL;
        CREATE INDEX "IX_journal_entries_BranchId" ON "vitacore"."journal_entries" ("BranchId");
        CREATE INDEX "IX_journal_entries_FiscalPeriodId" ON "vitacore"."journal_entries" ("FiscalPeriodId");
        CREATE INDEX "IX_journal_entries_CreatedByIdentityId" ON "vitacore"."journal_entries" ("CreatedByIdentityId");
        CREATE INDEX "IX_journal_entries_PostedByIdentityId" ON "vitacore"."journal_entries" ("PostedByIdentityId");

        CREATE TABLE "vitacore"."journal_lines" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "JournalEntryId" uuid NOT NULL,
          "LedgerAccountId" uuid NOT NULL, "LineNumber" integer NOT NULL,
          "DebitAmount" numeric(18,2) NOT NULL, "CreditAmount" numeric(18,2) NOT NULL, "Memo" varchar(500) NULL,
          CONSTRAINT "FK_journal_lines_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_lines_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_lines_journal" FOREIGN KEY ("JournalEntryId") REFERENCES "vitacore"."journal_entries" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_journal_lines_account" FOREIGN KEY ("LedgerAccountId") REFERENCES "vitacore"."ledger_accounts" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_journal_lines_amount" CHECK ("DebitAmount" >= 0 AND "CreditAmount" >= 0 AND (("DebitAmount" > 0 AND "CreditAmount" = 0) OR ("CreditAmount" > 0 AND "DebitAmount" = 0))),
          CONSTRAINT "CK_journal_lines_number" CHECK ("LineNumber" > 0)
        );
        CREATE UNIQUE INDEX "IX_journal_lines_JournalEntryId_LineNumber" ON "vitacore"."journal_lines" ("JournalEntryId","LineNumber");
        CREATE INDEX "IX_journal_lines_BranchId" ON "vitacore"."journal_lines" ("BranchId");
        CREATE INDEX "IX_journal_lines_LedgerAccountId" ON "vitacore"."journal_lines" ("LedgerAccountId");
        CREATE INDEX "IX_journal_lines_OrganizationId" ON "vitacore"."journal_lines" ("OrganizationId");
        CREATE INDEX "IX_journal_lines_JournalEntryId" ON "vitacore"."journal_lines" ("JournalEntryId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."journal_lines";
        DROP TABLE IF EXISTS "vitacore"."journal_entries";
        DROP TABLE IF EXISTS "vitacore"."fiscal_periods";
        DROP TABLE IF EXISTS "vitacore"."ledger_accounts";
        """);
}
