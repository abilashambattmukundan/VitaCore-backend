using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215100000_AdmissionBedManagement")]
public sealed class AdmissionBedManagement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."hospital_wards" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "CreatedByIdentityId" uuid NOT NULL,
          "WardCode" varchar(40) NOT NULL, "DisplayName" varchar(120) NOT NULL, "IsActive" boolean NOT NULL,
          CONSTRAINT "FK_hospital_wards_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_wards_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_wards_creator" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX "IX_hospital_wards_OrganizationId_BranchId_WardCode" ON "vitacore"."hospital_wards" ("OrganizationId","BranchId","WardCode");
        CREATE INDEX "IX_hospital_wards_BranchId" ON "vitacore"."hospital_wards" ("BranchId");
        CREATE INDEX "IX_hospital_wards_CreatedByIdentityId" ON "vitacore"."hospital_wards" ("CreatedByIdentityId");

        CREATE TABLE "vitacore"."hospital_beds" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "WardId" uuid NOT NULL,
          "CreatedByIdentityId" uuid NOT NULL, "BedCode" varchar(48) NOT NULL, "RoomNumber" varchar(32) NOT NULL,
          "BedTypeCode" varchar(32) NOT NULL, "StatusCode" varchar(24) NOT NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_hospital_beds_ward" FOREIGN KEY ("WardId") REFERENCES "vitacore"."hospital_wards" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_beds_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_beds_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_beds_creator" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_hospital_beds_status" CHECK ("StatusCode" IN ('AVAILABLE','OCCUPIED','CLEANING','MAINTENANCE','RESERVED')),
          CONSTRAINT "CK_hospital_beds_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_hospital_beds_OrganizationId_BranchId_BedCode" ON "vitacore"."hospital_beds" ("OrganizationId","BranchId","BedCode");
        CREATE INDEX "IX_hospital_beds_OrganizationId_BranchId_WardId_StatusCode" ON "vitacore"."hospital_beds" ("OrganizationId","BranchId","WardId","StatusCode");
        CREATE INDEX "IX_hospital_beds_WardId" ON "vitacore"."hospital_beds" ("WardId");
        CREATE INDEX "IX_hospital_beds_BranchId" ON "vitacore"."hospital_beds" ("BranchId");
        CREATE INDEX "IX_hospital_beds_CreatedByIdentityId" ON "vitacore"."hospital_beds" ("CreatedByIdentityId");

        CREATE TABLE "vitacore"."patient_admissions" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
          "WardId" uuid NOT NULL, "BedId" uuid NOT NULL, "AdmittedByIdentityId" uuid NOT NULL,
          "AdmissionNumber" varchar(48) NOT NULL, "AdmissionReason" varchar(1000) NOT NULL,
          "IdempotencyKey" varchar(120) NOT NULL, "StatusCode" varchar(32) NOT NULL,
          "AdmittedAtUtc" timestamptz NOT NULL, "DischargeRequestedByIdentityId" uuid NULL,
          "DischargeRequestedAtUtc" timestamptz NULL, "DischargeReason" varchar(1000) NULL,
          "DischargedByIdentityId" uuid NULL, "DischargedAtUtc" timestamptz NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_patient_admissions_patient" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_ward" FOREIGN KEY ("WardId") REFERENCES "vitacore"."hospital_wards" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_bed" FOREIGN KEY ("BedId") REFERENCES "vitacore"."hospital_beds" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_admitter" FOREIGN KEY ("AdmittedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_discharge_requester" FOREIGN KEY ("DischargeRequestedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admissions_discharger" FOREIGN KEY ("DischargedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_patient_admissions_status" CHECK ("StatusCode" IN ('ADMITTED','DISCHARGE_PENDING','DISCHARGED')),
          CONSTRAINT "CK_patient_admissions_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_patient_admissions_OrganizationId_BranchId_AdmissionNumber" ON "vitacore"."patient_admissions" ("OrganizationId","BranchId","AdmissionNumber");
        CREATE UNIQUE INDEX "IX_patient_admissions_OrganizationId_AdmittedByIdentityId_IdempotencyKey" ON "vitacore"."patient_admissions" ("OrganizationId","AdmittedByIdentityId","IdempotencyKey");
        CREATE INDEX "IX_patient_admissions_OrganizationId_BranchId_PatientId_StatusCode" ON "vitacore"."patient_admissions" ("OrganizationId","BranchId","PatientId","StatusCode");
        CREATE INDEX "IX_patient_admissions_WardId" ON "vitacore"."patient_admissions" ("WardId");
        CREATE INDEX "IX_patient_admissions_BranchId" ON "vitacore"."patient_admissions" ("BranchId");
        CREATE INDEX "IX_patient_admissions_AdmittedByIdentityId" ON "vitacore"."patient_admissions" ("AdmittedByIdentityId");
        CREATE INDEX "IX_patient_admissions_DischargeRequestedByIdentityId" ON "vitacore"."patient_admissions" ("DischargeRequestedByIdentityId");
        CREATE INDEX "IX_patient_admissions_DischargedByIdentityId" ON "vitacore"."patient_admissions" ("DischargedByIdentityId");
        CREATE UNIQUE INDEX "IX_patient_admissions_OrganizationId_BranchId_PatientId" ON "vitacore"."patient_admissions" ("OrganizationId","BranchId","PatientId") WHERE "StatusCode" IN ('ADMITTED','DISCHARGE_PENDING');
        CREATE UNIQUE INDEX "IX_patient_admissions_BedId" ON "vitacore"."patient_admissions" ("BedId") WHERE "StatusCode" IN ('ADMITTED','DISCHARGE_PENDING');

        CREATE TABLE "vitacore"."patient_admission_events" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "AdmissionId" uuid NOT NULL,
          "ActorIdentityId" uuid NOT NULL, "EventCode" varchar(60) NOT NULL, "FromStatusCode" varchar(32) NULL,
          "ToStatusCode" varchar(32) NOT NULL, "FromWardId" uuid NULL, "FromBedId" uuid NULL,
          "ToWardId" uuid NULL, "ToBedId" uuid NULL, "Reason" varchar(1000) NULL, "OccurredAtUtc" timestamptz NOT NULL,
          CONSTRAINT "FK_patient_admission_events_admission" FOREIGN KEY ("AdmissionId") REFERENCES "vitacore"."patient_admissions" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_actor" FOREIGN KEY ("ActorIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_from_ward" FOREIGN KEY ("FromWardId") REFERENCES "vitacore"."hospital_wards" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_from_bed" FOREIGN KEY ("FromBedId") REFERENCES "vitacore"."hospital_beds" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_to_ward" FOREIGN KEY ("ToWardId") REFERENCES "vitacore"."hospital_wards" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_patient_admission_events_to_bed" FOREIGN KEY ("ToBedId") REFERENCES "vitacore"."hospital_beds" ("Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_patient_admission_events_OrganizationId_BranchId_AdmissionId_OccurredAtUtc" ON "vitacore"."patient_admission_events" ("OrganizationId","BranchId","AdmissionId","OccurredAtUtc");
        CREATE INDEX "IX_patient_admission_events_AdmissionId" ON "vitacore"."patient_admission_events" ("AdmissionId");
        CREATE INDEX "IX_patient_admission_events_BranchId" ON "vitacore"."patient_admission_events" ("BranchId");
        CREATE INDEX "IX_patient_admission_events_ActorIdentityId" ON "vitacore"."patient_admission_events" ("ActorIdentityId");
        CREATE INDEX "IX_patient_admission_events_FromWardId" ON "vitacore"."patient_admission_events" ("FromWardId");
        CREATE INDEX "IX_patient_admission_events_FromBedId" ON "vitacore"."patient_admission_events" ("FromBedId");
        CREATE INDEX "IX_patient_admission_events_ToWardId" ON "vitacore"."patient_admission_events" ("ToWardId");
        CREATE INDEX "IX_patient_admission_events_ToBedId" ON "vitacore"."patient_admission_events" ("ToBedId");

        CREATE TABLE "vitacore"."hospital_bed_status_events" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "BedId" uuid NOT NULL,
          "ActorIdentityId" uuid NOT NULL, "FromStatusCode" varchar(24) NOT NULL,
          "ToStatusCode" varchar(24) NOT NULL, "Reason" varchar(1000) NULL, "OccurredAtUtc" timestamptz NOT NULL,
          CONSTRAINT "FK_hospital_bed_status_events_bed" FOREIGN KEY ("BedId") REFERENCES "vitacore"."hospital_beds" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_bed_status_events_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_bed_status_events_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_hospital_bed_status_events_actor" FOREIGN KEY ("ActorIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
        );
        CREATE INDEX "IX_hospital_bed_status_events_OrganizationId_BranchId_BedId_OccurredAtUtc" ON "vitacore"."hospital_bed_status_events" ("OrganizationId","BranchId","BedId","OccurredAtUtc");
        CREATE INDEX "IX_hospital_bed_status_events_BedId" ON "vitacore"."hospital_bed_status_events" ("BedId");
        CREATE INDEX "IX_hospital_bed_status_events_BranchId" ON "vitacore"."hospital_bed_status_events" ("BranchId");
        CREATE INDEX "IX_hospital_bed_status_events_ActorIdentityId" ON "vitacore"."hospital_bed_status_events" ("ActorIdentityId");

        CREATE OR REPLACE FUNCTION "vitacore"."reject_adt_event_mutation"()
        RETURNS trigger LANGUAGE plpgsql AS $
        BEGIN
          RAISE EXCEPTION 'ADT event history is append-only';
        END;
        $;
        CREATE TRIGGER "TR_patient_admission_events_immutable"
          BEFORE UPDATE OR DELETE ON "vitacore"."patient_admission_events"
          FOR EACH ROW EXECUTE FUNCTION "vitacore"."reject_adt_event_mutation"();
        CREATE TRIGGER "TR_hospital_bed_status_events_immutable"
          BEFORE UPDATE OR DELETE ON "vitacore"."hospital_bed_status_events"
          FOR EACH ROW EXECUTE FUNCTION "vitacore"."reject_adt_event_mutation"();
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."hospital_bed_status_events";
        DROP TABLE IF EXISTS "vitacore"."patient_admission_events";
        DROP TABLE IF EXISTS "vitacore"."patient_admissions";
        DROP TABLE IF EXISTS "vitacore"."hospital_beds";
        DROP TABLE IF EXISTS "vitacore"."hospital_wards";
        DROP FUNCTION IF EXISTS "vitacore"."reject_adt_event_mutation"();
        """);
}
