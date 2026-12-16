using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215120000_PatientFlowQueue")]
public sealed class PatientFlowQueue : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."patient_flow_queue_sequences" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "DepartmentId" uuid NOT NULL,
          "LastIssuedNumber" integer NOT NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_patient_flow_queue_sequences_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_sequences_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_sequences_department" FOREIGN KEY ("DepartmentId") REFERENCES "vitacore"."clinical_departments" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_patient_flow_queue_sequences_last_number" CHECK ("LastIssuedNumber" >= 0),
          CONSTRAINT "CK_patient_flow_queue_sequences_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_patient_flow_queue_sequences_OrganizationId_BranchId_DepartmentId" ON "vitacore"."patient_flow_queue_sequences" ("OrganizationId","BranchId","DepartmentId");
        CREATE INDEX "IX_patient_flow_queue_sequences_BranchId" ON "vitacore"."patient_flow_queue_sequences" ("BranchId");
        CREATE INDEX "IX_patient_flow_queue_sequences_DepartmentId" ON "vitacore"."patient_flow_queue_sequences" ("DepartmentId");

        CREATE TABLE "vitacore"."patient_flow_queue_entries" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "DepartmentId" uuid NOT NULL,
          "PatientId" uuid NOT NULL, "CreatedByIdentityId" uuid NOT NULL,
          "QueueNumber" integer NOT NULL, "Token" varchar(32) NOT NULL, "VisitTypeCode" varchar(32) NOT NULL,
          "IdempotencyKey" varchar(120) NOT NULL, "PriorityCode" varchar(16) NOT NULL, "StatusCode" varchar(32) NOT NULL,
          "CheckedInAtUtc" timestamptz NOT NULL, "CalledAtUtc" timestamptz NULL, "StartedAtUtc" timestamptz NULL,
          "CompletedAtUtc" timestamptz NULL, "CancelledAtUtc" timestamptz NULL, "PausedAtUtc" timestamptz NULL,
          "TotalPausedSeconds" integer NOT NULL DEFAULT 0,
          "Version" integer NOT NULL,
          CONSTRAINT "FK_patient_flow_queue_entries_department" FOREIGN KEY ("DepartmentId") REFERENCES "vitacore"."clinical_departments" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_entries_patient" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_entries_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_entries_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_entries_creator" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_patient_flow_queue_entries_status" CHECK ("StatusCode" IN ('WAITING','CALLED','IN_CONSULTATION','PAUSED','COMPLETED','CANCELLED')),
          CONSTRAINT "CK_patient_flow_queue_entries_priority" CHECK ("PriorityCode" IN ('ROUTINE','PRIORITY','URGENT')),
          CONSTRAINT "CK_patient_flow_queue_entries_number" CHECK ("QueueNumber" > 0),
          CONSTRAINT "CK_patient_flow_queue_entries_paused_seconds" CHECK ("TotalPausedSeconds" >= 0),
          CONSTRAINT "CK_patient_flow_queue_entries_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_patient_flow_queue_entries_OrganizationId_BranchId_DepartmentId_Token" ON "vitacore"."patient_flow_queue_entries" ("OrganizationId","BranchId","DepartmentId","Token");
        CREATE UNIQUE INDEX "IX_patient_flow_queue_entries_OrganizationId_BranchId_CreatedByIdentityId_IdempotencyKey" ON "vitacore"."patient_flow_queue_entries" ("OrganizationId","BranchId","CreatedByIdentityId","IdempotencyKey");
        CREATE INDEX "IX_patient_flow_queue_entries_OrganizationId_BranchId_Departm~1" ON "vitacore"."patient_flow_queue_entries" ("OrganizationId","BranchId","DepartmentId","StatusCode","PriorityCode","CheckedInAtUtc");
        CREATE INDEX "IX_patient_flow_queue_entries_DepartmentId" ON "vitacore"."patient_flow_queue_entries" ("DepartmentId");
        CREATE INDEX "IX_patient_flow_queue_entries_PatientId" ON "vitacore"."patient_flow_queue_entries" ("PatientId");
        CREATE INDEX "IX_patient_flow_queue_entries_BranchId" ON "vitacore"."patient_flow_queue_entries" ("BranchId");
        CREATE INDEX "IX_patient_flow_queue_entries_CreatedByIdentityId" ON "vitacore"."patient_flow_queue_entries" ("CreatedByIdentityId");

        CREATE TABLE "vitacore"."patient_flow_queue_events" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "QueueEntryId" uuid NOT NULL,
          "ActorIdentityId" uuid NOT NULL, "EventCode" varchar(60) NOT NULL, "FromStatusCode" varchar(32) NULL,
          "ToStatusCode" varchar(32) NOT NULL, "FromPriorityCode" varchar(16) NULL, "ToPriorityCode" varchar(16) NULL,
          "Reason" varchar(1000) NULL, "OccurredAtUtc" timestamptz NOT NULL,
          CONSTRAINT "FK_patient_flow_queue_events_entry" FOREIGN KEY ("QueueEntryId") REFERENCES "vitacore"."patient_flow_queue_entries" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_events_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_events_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_flow_queue_events_actor" FOREIGN KEY ("ActorIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_patient_flow_queue_events_OrganizationId_BranchId_QueueEntryId_OccurredAtUtc" ON "vitacore"."patient_flow_queue_events" ("OrganizationId","BranchId","QueueEntryId","OccurredAtUtc");
        CREATE INDEX "IX_patient_flow_queue_events_QueueEntryId" ON "vitacore"."patient_flow_queue_events" ("QueueEntryId");
        CREATE INDEX "IX_patient_flow_queue_events_BranchId" ON "vitacore"."patient_flow_queue_events" ("BranchId");
        CREATE INDEX "IX_patient_flow_queue_events_ActorIdentityId" ON "vitacore"."patient_flow_queue_events" ("ActorIdentityId");

        CREATE OR REPLACE FUNCTION "vitacore"."reject_patient_flow_event_mutation"()
        RETURNS trigger LANGUAGE plpgsql
        AS 'BEGIN RAISE EXCEPTION ''Patient flow queue history is append-only''; END;';
        CREATE TRIGGER "TR_patient_flow_queue_events_immutable"
          BEFORE UPDATE OR DELETE ON "vitacore"."patient_flow_queue_events"
          FOR EACH ROW EXECUTE FUNCTION "vitacore"."reject_patient_flow_event_mutation"();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."patient_flow_queue_events";
        DROP TABLE IF EXISTS "vitacore"."patient_flow_queue_entries";
        DROP TABLE IF EXISTS "vitacore"."patient_flow_queue_sequences";
        DROP FUNCTION IF EXISTS "vitacore"."reject_patient_flow_event_mutation"();
        """);
}
