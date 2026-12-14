using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215040000_ClinicalOrderFoundation")]
public sealed class ClinicalOrderFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."clinical_orders" (
                "Id" uuid NOT NULL,
                "CreatedAtUtc" timestamptz NOT NULL,
                "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL,
                "BranchId" uuid NOT NULL,
                "PatientId" uuid NOT NULL,
                "EncounterId" uuid NOT NULL,
                "RequestedByIdentityId" uuid NOT NULL,
                "AssignedToIdentityId" uuid NULL,
                "AcceptedByIdentityId" uuid NULL,
                "CompletedByIdentityId" uuid NULL,
                "AuthorizedByIdentityId" uuid NULL,
                "OrderNumber" varchar(48) NOT NULL,
                "CategoryCode" varchar(24) NOT NULL,
                "Display" varchar(240) NOT NULL,
                "PriorityCode" varchar(24) NOT NULL,
                "CodeSystem" varchar(80) NULL,
                "OrderCode" varchar(100) NULL,
                "Indication" varchar(1000) NULL,
                "Instructions" varchar(4000) NULL,
                "IdempotencyKey" varchar(120) NOT NULL,
                "DepartmentCode" varchar(60) NULL,
                "StatusCode" varchar(24) NOT NULL,
                "SafetyAssessmentStatusCode" varchar(24) NOT NULL,
                "SafetyAssessmentReference" varchar(256) NULL,
                "LastTransitionReason" varchar(1000) NULL,
                "ResultReference" varchar(256) NULL,
                "MedicationDoseValue" varchar(80) NULL,
                "MedicationDoseUnit" varchar(40) NULL,
                "MedicationRouteCode" varchar(60) NULL,
                "MedicationFrequencyCode" varchar(60) NULL,
                "MedicationDuration" varchar(100) NULL,
                "MedicationQuantity" numeric NULL,
                "MedicationQuantityUnit" varchar(40) NULL,
                "SubmittedAtUtc" timestamptz NULL,
                "AcceptedAtUtc" timestamptz NULL,
                "StartedAtUtc" timestamptz NULL,
                "CompletedAtUtc" timestamptz NULL,
                "CancelledAtUtc" timestamptz NULL,
                "RejectedAtUtc" timestamptz NULL,
                "AuthorizedAtUtc" timestamptz NULL,
                "Version" integer NOT NULL,
                CONSTRAINT "PK_clinical_orders" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_orders_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_encounters" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_requesters" FOREIGN KEY ("RequestedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_assignees" FOREIGN KEY ("AssignedToIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_acceptors" FOREIGN KEY ("AcceptedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_completers" FOREIGN KEY ("CompletedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_orders_authorizers" FOREIGN KEY ("AuthorizedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_clinical_orders_version" CHECK ("Version" > 0),
                CONSTRAINT "CK_clinical_orders_quantity" CHECK ("MedicationQuantity" IS NULL OR "MedicationQuantity" >= 0)
            );
            CREATE UNIQUE INDEX "IX_clinical_orders_OrganizationId_OrderNumber" ON "vitacore"."clinical_orders" ("OrganizationId","OrderNumber");
            CREATE UNIQUE INDEX "IX_clinical_orders_OrganizationId_RequestedByIdentityId_IdempotencyKey" ON "vitacore"."clinical_orders" ("OrganizationId","RequestedByIdentityId","IdempotencyKey");
            CREATE INDEX "IX_clinical_orders_OrganizationId_BranchId_CategoryCode_StatusCode_CreatedAtUtc" ON "vitacore"."clinical_orders" ("OrganizationId","BranchId","CategoryCode","StatusCode","CreatedAtUtc");
            CREATE INDEX "IX_clinical_orders_EncounterId" ON "vitacore"."clinical_orders" ("EncounterId");
            CREATE INDEX "IX_clinical_orders_PatientId" ON "vitacore"."clinical_orders" ("PatientId");
            CREATE INDEX "IX_clinical_orders_BranchId" ON "vitacore"."clinical_orders" ("BranchId");
            CREATE INDEX "IX_clinical_orders_RequestedByIdentityId" ON "vitacore"."clinical_orders" ("RequestedByIdentityId");
            CREATE INDEX "IX_clinical_orders_AssignedToIdentityId" ON "vitacore"."clinical_orders" ("AssignedToIdentityId");
            CREATE INDEX "IX_clinical_orders_AcceptedByIdentityId" ON "vitacore"."clinical_orders" ("AcceptedByIdentityId");
            CREATE INDEX "IX_clinical_orders_CompletedByIdentityId" ON "vitacore"."clinical_orders" ("CompletedByIdentityId");
            CREATE INDEX "IX_clinical_orders_AuthorizedByIdentityId" ON "vitacore"."clinical_orders" ("AuthorizedByIdentityId");

            CREATE TABLE "vitacore"."clinical_order_status_events" (
                "Id" uuid NOT NULL,
                "CreatedAtUtc" timestamptz NOT NULL,
                "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL,
                "OrderId" uuid NOT NULL,
                "ActorIdentityId" uuid NOT NULL,
                "FromStatusCode" varchar(24) NOT NULL,
                "ToStatusCode" varchar(24) NOT NULL,
                "ActionCode" varchar(80) NOT NULL,
                "Reason" varchar(1000) NULL,
                "OrderVersion" integer NOT NULL,
                "OccurredAtUtc" timestamptz NOT NULL,
                CONSTRAINT "PK_clinical_order_status_events" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_order_status_events_orders" FOREIGN KEY ("OrderId") REFERENCES "vitacore"."clinical_orders" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_status_events_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_status_events_actors" FOREIGN KEY ("ActorIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_clinical_order_status_events_version" CHECK ("OrderVersion" > 0)
            );
            CREATE INDEX "IX_clinical_order_status_events_OrganizationId_OrderId_OccurredAtUtc" ON "vitacore"."clinical_order_status_events" ("OrganizationId","OrderId","OccurredAtUtc");
            CREATE INDEX "IX_clinical_order_status_events_OrderId" ON "vitacore"."clinical_order_status_events" ("OrderId");
            CREATE INDEX "IX_clinical_order_status_events_ActorIdentityId" ON "vitacore"."clinical_order_status_events" ("ActorIdentityId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."clinical_order_status_events";
            DROP TABLE IF EXISTS "vitacore"."clinical_orders";
            """);
    }
}
