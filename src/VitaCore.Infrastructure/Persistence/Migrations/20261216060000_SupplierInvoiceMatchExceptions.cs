using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216060000_SupplierInvoiceMatchExceptions")]
public sealed class SupplierInvoiceMatchExceptions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."supplier_invoice_match_exceptions" (
            "Id" uuid NOT NULL,
            "OrganizationId" uuid NOT NULL,
            "BranchId" uuid NOT NULL,
            "InvoiceId" uuid NOT NULL,
            "InvoiceLineId" uuid NULL,
            "Code" varchar(64) NOT NULL,
            "Message" varchar(1000) NOT NULL,
            "StatusCode" varchar(16) NOT NULL,
            "ResolvedByIdentityId" uuid NULL,
            "ResolutionReason" varchar(1000) NULL,
            "ResolvedAtUtc" timestamp with time zone NULL,
            "CreatedAtUtc" timestamp with time zone NOT NULL,
            "UpdatedAtUtc" timestamp with time zone NULL,
            CONSTRAINT "PK_supplier_invoice_match_exceptions" PRIMARY KEY ("Id"),
            CONSTRAINT "CK_supplier_invoice_match_exceptions_status" CHECK ("StatusCode" IN ('OPEN','RESOLVED','SUPERSEDED')),
            CONSTRAINT "CK_supplier_invoice_match_exceptions_code" CHECK ("Code" <> ''),
            CONSTRAINT "FK_supplier_invoice_match_exceptions_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_supplier_invoice_match_exceptions_branches_BranchId" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_supplier_invoice_match_exceptions_supplier_invoices_InvoiceId" FOREIGN KEY ("InvoiceId") REFERENCES "vitacore"."supplier_invoices" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_supplier_invoice_match_exceptions_supplier_invoice_lines_InvoiceLineId" FOREIGN KEY ("InvoiceLineId") REFERENCES "vitacore"."supplier_invoice_lines" ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_supplier_invoice_match_exceptions_external_identities_ResolvedByIdentityId" FOREIGN KEY ("ResolvedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_supplier_invoice_match_exceptions_InvoiceId_StatusCode" ON "vitacore"."supplier_invoice_match_exceptions" ("InvoiceId", "StatusCode");
        CREATE INDEX "IX_supplier_invoice_match_exceptions_OrganizationId" ON "vitacore"."supplier_invoice_match_exceptions" ("OrganizationId");
        CREATE INDEX "IX_supplier_invoice_match_exceptions_BranchId" ON "vitacore"."supplier_invoice_match_exceptions" ("BranchId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "supplier_invoice_match_exceptions", schema: "vitacore");
}
