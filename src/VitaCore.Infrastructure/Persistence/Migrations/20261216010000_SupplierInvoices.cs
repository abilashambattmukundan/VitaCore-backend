using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216010000_SupplierInvoices")]
public sealed class SupplierInvoices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."supplier_invoices" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "VendorId" uuid NOT NULL, "PurchaseOrderId" uuid NOT NULL,
          "InvoiceNumber" varchar(64) NOT NULL, "InvoiceDate" date NOT NULL, "DueDate" date NOT NULL,
          "CurrencyCode" varchar(3) NOT NULL, "CreatedByIdentityId" uuid NOT NULL,
          "IdempotencyKey" varchar(120) NOT NULL, "StatusCode" varchar(24) NOT NULL,
          "Subtotal" numeric(18,2) NOT NULL, "TaxTotal" numeric(18,2) NOT NULL, "InvoiceTotal" numeric(18,2) NOT NULL,
          "MatchedByIdentityId" uuid NULL, "MatchedAtUtc" timestamptz NULL,
          "ApprovedByIdentityId" uuid NULL, "ApprovedAtUtc" timestamptz NULL, "ApprovalReason" varchar(1000) NULL,
          "Version" integer NOT NULL,
          CONSTRAINT "FK_supplier_invoices_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_vendor" FOREIGN KEY ("VendorId") REFERENCES "vitacore"."procurement_vendors" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_purchase_order" FOREIGN KEY ("PurchaseOrderId") REFERENCES "vitacore"."purchase_orders" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_creator" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_matcher" FOREIGN KEY ("MatchedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoices_approver" FOREIGN KEY ("ApprovedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_supplier_invoices_status" CHECK ("StatusCode" IN ('DRAFT','MATCHED','EXCEPTION','APPROVED','JOURNAL_READY','CANCELLED')),
          CONSTRAINT "CK_supplier_invoices_totals" CHECK ("Subtotal" >= 0 AND "TaxTotal" >= 0 AND "InvoiceTotal" = "Subtotal" + "TaxTotal"),
          CONSTRAINT "CK_supplier_invoices_version" CHECK ("Version" > 0),
          CONSTRAINT "CK_supplier_invoices_dates" CHECK ("DueDate" >= "InvoiceDate")
        );
        CREATE UNIQUE INDEX "IX_supplier_invoices_org_branch_vendor_invoice" ON "vitacore"."supplier_invoices" ("OrganizationId","BranchId","VendorId","InvoiceNumber");
        CREATE UNIQUE INDEX "IX_supplier_invoices_idempotency" ON "vitacore"."supplier_invoices" ("OrganizationId","BranchId","CreatedByIdentityId","IdempotencyKey");
        CREATE INDEX "IX_supplier_invoices_status_date" ON "vitacore"."supplier_invoices" ("OrganizationId","BranchId","StatusCode","InvoiceDate");
        CREATE INDEX "IX_supplier_invoices_VendorId" ON "vitacore"."supplier_invoices" ("VendorId");
        CREATE INDEX "IX_supplier_invoices_PurchaseOrderId" ON "vitacore"."supplier_invoices" ("PurchaseOrderId");
        CREATE INDEX "IX_supplier_invoices_BranchId" ON "vitacore"."supplier_invoices" ("BranchId");
        CREATE INDEX "IX_supplier_invoices_CreatedByIdentityId" ON "vitacore"."supplier_invoices" ("CreatedByIdentityId");
        CREATE INDEX "IX_supplier_invoices_MatchedByIdentityId" ON "vitacore"."supplier_invoices" ("MatchedByIdentityId");
        CREATE INDEX "IX_supplier_invoices_ApprovedByIdentityId" ON "vitacore"."supplier_invoices" ("ApprovedByIdentityId");

        CREATE TABLE "vitacore"."supplier_invoice_lines" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "InvoiceId" uuid NOT NULL,
          "PurchaseOrderLineId" uuid NOT NULL, "LineNumber" integer NOT NULL,
          "Description" varchar(240) NOT NULL, "Quantity" numeric(18,3) NOT NULL,
          "UnitCode" varchar(24) NOT NULL, "UnitPrice" numeric(18,2) NOT NULL, "TaxAmount" numeric(18,2) NOT NULL,
          CONSTRAINT "FK_supplier_invoice_lines_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoice_lines_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoice_lines_invoice" FOREIGN KEY ("InvoiceId") REFERENCES "vitacore"."supplier_invoices" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_supplier_invoice_lines_po_line" FOREIGN KEY ("PurchaseOrderLineId") REFERENCES "vitacore"."purchase_order_lines" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_supplier_invoice_lines_quantity" CHECK ("Quantity" > 0),
          CONSTRAINT "CK_supplier_invoice_lines_price_tax" CHECK ("UnitPrice" >= 0 AND "TaxAmount" >= 0),
          CONSTRAINT "CK_supplier_invoice_lines_number" CHECK ("LineNumber" > 0)
        );
        CREATE UNIQUE INDEX "IX_supplier_invoice_lines_InvoiceId_LineNumber" ON "vitacore"."supplier_invoice_lines" ("InvoiceId","LineNumber");
        CREATE INDEX "IX_supplier_invoice_lines_PurchaseOrderLineId" ON "vitacore"."supplier_invoice_lines" ("PurchaseOrderLineId");
        CREATE INDEX "IX_supplier_invoice_lines_OrganizationId" ON "vitacore"."supplier_invoice_lines" ("OrganizationId");
        CREATE INDEX "IX_supplier_invoice_lines_BranchId" ON "vitacore"."supplier_invoice_lines" ("BranchId");
""");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."supplier_invoice_lines";
        DROP TABLE IF EXISTS "vitacore"."supplier_invoices";
        """);
}
