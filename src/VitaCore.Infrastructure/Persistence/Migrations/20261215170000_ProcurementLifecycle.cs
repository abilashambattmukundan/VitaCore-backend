using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215170000_ProcurementLifecycle")]
public sealed class ProcurementLifecycle : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."procurement_vendors" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "VendorCode" varchar(32) NOT NULL,
          "LegalName" varchar(200) NOT NULL, "CategoryCode" varchar(40) NOT NULL,
          "ContactName" varchar(120) NULL, "Email" varchar(254) NULL, "Phone" varchar(32) NULL,
          "StatusCode" varchar(24) NOT NULL, "CreatedByIdentityId" uuid NOT NULL,
          "ReviewedByIdentityId" uuid NULL, "ReviewReason" varchar(1000) NULL, "ReviewedAtUtc" timestamptz NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_procurement_vendors_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_procurement_vendors_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_procurement_vendors_created_by" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_procurement_vendors_reviewed_by" FOREIGN KEY ("ReviewedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_procurement_vendors_status" CHECK ("StatusCode" IN ('UNDER_REVIEW','ACTIVE','BLOCKED')),
          CONSTRAINT "CK_procurement_vendors_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_procurement_vendors_OrganizationId_BranchId_VendorCode" ON "vitacore"."procurement_vendors" ("OrganizationId","BranchId","VendorCode");
        CREATE INDEX "IX_procurement_vendors_BranchId" ON "vitacore"."procurement_vendors" ("BranchId");
        CREATE INDEX "IX_procurement_vendors_CreatedByIdentityId" ON "vitacore"."procurement_vendors" ("CreatedByIdentityId");
        CREATE INDEX "IX_procurement_vendors_ReviewedByIdentityId" ON "vitacore"."procurement_vendors" ("ReviewedByIdentityId");

        CREATE TABLE "vitacore"."purchase_requisitions" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "RequisitionNumber" varchar(48) NOT NULL,
          "DepartmentCode" varchar(32) NOT NULL, "Purpose" varchar(1000) NOT NULL, "RequiredBy" date NOT NULL,
          "RequestedByIdentityId" uuid NOT NULL, "CreatedByIdentityId" uuid NOT NULL, "IdempotencyKey" varchar(120) NOT NULL,
          "EstimatedTotal" numeric(18,2) NOT NULL, "StatusCode" varchar(24) NOT NULL,
          "ReviewedByIdentityId" uuid NULL, "ReviewReason" varchar(1000) NULL, "ReviewedAtUtc" timestamptz NULL,
          "Version" integer NOT NULL,
          CONSTRAINT "FK_purchase_requisitions_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisitions_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisitions_requested_by" FOREIGN KEY ("RequestedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisitions_created_by" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisitions_reviewed_by" FOREIGN KEY ("ReviewedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_purchase_requisitions_status" CHECK ("StatusCode" IN ('DRAFT','SUBMITTED','APPROVED','REJECTED','ORDERED','PARTIALLY_RECEIVED','RECEIVED')),
          CONSTRAINT "CK_purchase_requisitions_estimated_total" CHECK ("EstimatedTotal" > 0),
          CONSTRAINT "CK_purchase_requisitions_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_purchase_requisitions_OrganizationId_BranchId_RequisitionNumber" ON "vitacore"."purchase_requisitions" ("OrganizationId","BranchId","RequisitionNumber");
        CREATE UNIQUE INDEX "IX_purchase_requisitions_OrganizationId_BranchId_CreatedByIdentityId_IdempotencyKey" ON "vitacore"."purchase_requisitions" ("OrganizationId","BranchId","CreatedByIdentityId","IdempotencyKey");
        CREATE INDEX "IX_purchase_requisitions_BranchId" ON "vitacore"."purchase_requisitions" ("BranchId");
        CREATE INDEX "IX_purchase_requisitions_RequestedByIdentityId" ON "vitacore"."purchase_requisitions" ("RequestedByIdentityId");
        CREATE INDEX "IX_purchase_requisitions_CreatedByIdentityId" ON "vitacore"."purchase_requisitions" ("CreatedByIdentityId");
        CREATE INDEX "IX_purchase_requisitions_ReviewedByIdentityId" ON "vitacore"."purchase_requisitions" ("ReviewedByIdentityId");

        CREATE TABLE "vitacore"."purchase_requisition_lines" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "RequisitionId" uuid NOT NULL,
          "LineNumber" integer NOT NULL, "ItemDescription" varchar(240) NOT NULL, "Quantity" numeric(18,3) NOT NULL,
          "UnitCode" varchar(24) NOT NULL, "EstimatedUnitPrice" numeric(18,2) NOT NULL,
          CONSTRAINT "FK_purchase_requisition_lines_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisition_lines_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_requisition_lines_requisition" FOREIGN KEY ("RequisitionId") REFERENCES "vitacore"."purchase_requisitions" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_purchase_requisition_lines_quantity" CHECK ("Quantity" > 0),
          CONSTRAINT "CK_purchase_requisition_lines_price" CHECK ("EstimatedUnitPrice" >= 0)
        );
        CREATE UNIQUE INDEX "IX_purchase_requisition_lines_RequisitionId_LineNumber" ON "vitacore"."purchase_requisition_lines" ("RequisitionId","LineNumber");
        CREATE INDEX "IX_purchase_requisition_lines_BranchId" ON "vitacore"."purchase_requisition_lines" ("BranchId");
        CREATE INDEX "IX_purchase_requisition_lines_RequisitionId" ON "vitacore"."purchase_requisition_lines" ("RequisitionId");
        CREATE INDEX "IX_purchase_requisition_lines_OrganizationId" ON "vitacore"."purchase_requisition_lines" ("OrganizationId");

        CREATE TABLE "vitacore"."purchase_orders" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "RequisitionId" uuid NOT NULL,
          "VendorId" uuid NOT NULL, "PurchaseOrderNumber" varchar(48) NOT NULL, "ExpectedDeliveryDate" date NOT NULL,
          "CreatedByIdentityId" uuid NOT NULL, "IdempotencyKey" varchar(120) NOT NULL, "StatusCode" varchar(24) NOT NULL,
          "IssuedByIdentityId" uuid NULL, "IssuedAtUtc" timestamptz NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_purchase_orders_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_orders_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_orders_requisition" FOREIGN KEY ("RequisitionId") REFERENCES "vitacore"."purchase_requisitions" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_orders_vendor" FOREIGN KEY ("VendorId") REFERENCES "vitacore"."procurement_vendors" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_orders_created_by" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_orders_issued_by" FOREIGN KEY ("IssuedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_purchase_orders_status" CHECK ("StatusCode" IN ('DRAFT','ISSUED','PARTIALLY_RECEIVED','RECEIVED','CANCELLED'))
        );
        CREATE UNIQUE INDEX "IX_purchase_orders_OrganizationId_BranchId_PurchaseOrderNumber" ON "vitacore"."purchase_orders" ("OrganizationId","BranchId","PurchaseOrderNumber");
        CREATE UNIQUE INDEX "IX_purchase_orders_OrganizationId_BranchId_CreatedByIdentityId_IdempotencyKey" ON "vitacore"."purchase_orders" ("OrganizationId","BranchId","CreatedByIdentityId","IdempotencyKey");
        CREATE UNIQUE INDEX "IX_purchase_orders_RequisitionId" ON "vitacore"."purchase_orders" ("RequisitionId");
        CREATE INDEX "IX_purchase_orders_VendorId" ON "vitacore"."purchase_orders" ("VendorId");
        CREATE INDEX "IX_purchase_orders_BranchId" ON "vitacore"."purchase_orders" ("BranchId");
        CREATE INDEX "IX_purchase_orders_CreatedByIdentityId" ON "vitacore"."purchase_orders" ("CreatedByIdentityId");
        CREATE INDEX "IX_purchase_orders_IssuedByIdentityId" ON "vitacore"."purchase_orders" ("IssuedByIdentityId");

        CREATE TABLE "vitacore"."purchase_order_lines" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PurchaseOrderId" uuid NOT NULL,
          "RequisitionLineId" uuid NOT NULL, "LineNumber" integer NOT NULL, "ItemDescription" varchar(240) NOT NULL,
          "OrderedQuantity" numeric(18,3) NOT NULL, "ReceivedQuantity" numeric(18,3) NOT NULL,
          "UnitCode" varchar(24) NOT NULL, "UnitPrice" numeric(18,2) NOT NULL,
          CONSTRAINT "FK_purchase_order_lines_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_order_lines_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_order_lines_order" FOREIGN KEY ("PurchaseOrderId") REFERENCES "vitacore"."purchase_orders" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_purchase_order_lines_requisition_line" FOREIGN KEY ("RequisitionLineId") REFERENCES "vitacore"."purchase_requisition_lines" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_purchase_order_lines_quantity" CHECK ("OrderedQuantity" > 0 AND "ReceivedQuantity" >= 0 AND "ReceivedQuantity" <= "OrderedQuantity"),
          CONSTRAINT "CK_purchase_order_lines_price" CHECK ("UnitPrice" >= 0)
        );
        CREATE UNIQUE INDEX "IX_purchase_order_lines_PurchaseOrderId_LineNumber" ON "vitacore"."purchase_order_lines" ("PurchaseOrderId","LineNumber");
        CREATE UNIQUE INDEX "IX_purchase_order_lines_RequisitionLineId" ON "vitacore"."purchase_order_lines" ("RequisitionLineId");
        CREATE INDEX "IX_purchase_order_lines_BranchId" ON "vitacore"."purchase_order_lines" ("BranchId");
        CREATE INDEX "IX_purchase_order_lines_PurchaseOrderId" ON "vitacore"."purchase_order_lines" ("PurchaseOrderId");
        CREATE INDEX "IX_purchase_order_lines_OrganizationId" ON "vitacore"."purchase_order_lines" ("OrganizationId");

        CREATE TABLE "vitacore"."goods_receipts" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PurchaseOrderId" uuid NOT NULL,
          "ReceiptNumber" varchar(48) NOT NULL, "ReceivedByIdentityId" uuid NOT NULL,
          "ReceivedOn" date NOT NULL, "ReceivedAtUtc" timestamptz NOT NULL, "IdempotencyKey" varchar(120) NOT NULL,
          CONSTRAINT "FK_goods_receipts_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipts_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipts_order" FOREIGN KEY ("PurchaseOrderId") REFERENCES "vitacore"."purchase_orders" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipts_actor" FOREIGN KEY ("ReceivedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX "IX_goods_receipts_OrganizationId_BranchId_ReceiptNumber" ON "vitacore"."goods_receipts" ("OrganizationId","BranchId","ReceiptNumber");
        CREATE UNIQUE INDEX "IX_goods_receipts_OrganizationId_BranchId_ReceivedByIdentityId_IdempotencyKey" ON "vitacore"."goods_receipts" ("OrganizationId","BranchId","ReceivedByIdentityId","IdempotencyKey");
        CREATE INDEX "IX_goods_receipts_BranchId" ON "vitacore"."goods_receipts" ("BranchId");
        CREATE INDEX "IX_goods_receipts_PurchaseOrderId" ON "vitacore"."goods_receipts" ("PurchaseOrderId");
        CREATE INDEX "IX_goods_receipts_ReceivedByIdentityId" ON "vitacore"."goods_receipts" ("ReceivedByIdentityId");

        CREATE TABLE "vitacore"."goods_receipt_lines" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "GoodsReceiptId" uuid NOT NULL,
          "PurchaseOrderLineId" uuid NOT NULL, "ReceivedQuantity" numeric(18,3) NOT NULL,
          CONSTRAINT "FK_goods_receipt_lines_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipt_lines_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipt_lines_receipt" FOREIGN KEY ("GoodsReceiptId") REFERENCES "vitacore"."goods_receipts" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_goods_receipt_lines_order_line" FOREIGN KEY ("PurchaseOrderLineId") REFERENCES "vitacore"."purchase_order_lines" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_goods_receipt_lines_quantity" CHECK ("ReceivedQuantity" > 0)
        );
        CREATE UNIQUE INDEX "IX_goods_receipt_lines_GoodsReceiptId_PurchaseOrderLineId" ON "vitacore"."goods_receipt_lines" ("GoodsReceiptId","PurchaseOrderLineId");
        CREATE INDEX "IX_goods_receipt_lines_BranchId" ON "vitacore"."goods_receipt_lines" ("BranchId");
        CREATE INDEX "IX_goods_receipt_lines_PurchaseOrderLineId" ON "vitacore"."goods_receipt_lines" ("PurchaseOrderLineId");
        CREATE INDEX "IX_goods_receipt_lines_OrganizationId" ON "vitacore"."goods_receipt_lines" ("OrganizationId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."goods_receipt_lines";
        DROP TABLE IF EXISTS "vitacore"."goods_receipts";
        DROP TABLE IF EXISTS "vitacore"."purchase_order_lines";
        DROP TABLE IF EXISTS "vitacore"."purchase_orders";
        DROP TABLE IF EXISTS "vitacore"."purchase_requisition_lines";
        DROP TABLE IF EXISTS "vitacore"."purchase_requisitions";
        DROP TABLE IF EXISTS "vitacore"."procurement_vendors";
        """);
}
