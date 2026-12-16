using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216020000_SupplierInvoiceJournalHandoff")]
public sealed class SupplierInvoiceJournalHandoff : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "vitacore"."supplier_invoices"
          ADD COLUMN "JournalEntryId" uuid NULL,
          ADD CONSTRAINT "FK_supplier_invoices_journal_entry"
            FOREIGN KEY ("JournalEntryId") REFERENCES "vitacore"."journal_entries" ("Id") ON DELETE RESTRICT;
        CREATE UNIQUE INDEX "IX_supplier_invoices_JournalEntryId"
          ON "vitacore"."supplier_invoices" ("JournalEntryId")
          WHERE "JournalEntryId" IS NOT NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP INDEX IF EXISTS "vitacore"."IX_supplier_invoices_JournalEntryId";
        ALTER TABLE "vitacore"."supplier_invoices"
          DROP CONSTRAINT IF EXISTS "FK_supplier_invoices_journal_entry",
          DROP COLUMN IF EXISTS "JournalEntryId";
        """);
}
