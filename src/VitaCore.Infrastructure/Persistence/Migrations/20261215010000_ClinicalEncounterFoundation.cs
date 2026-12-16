using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215010000_ClinicalEncounterFoundation")]
public sealed class ClinicalEncounterFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."clinical_encounters" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "EncounterNumber" varchar(40) NOT NULL, "EncounterType" varchar(60) NOT NULL, "Reason" varchar(500) NOT NULL,
                "OccurredAtUtc" timestamptz NOT NULL, "StatusCode" varchar(24) NOT NULL,
                "CompletedAtUtc" timestamptz NULL, "CancelledAtUtc" timestamptz NULL,
                CONSTRAINT "PK_clinical_encounters" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_encounters_patients_PatientId" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_encounters_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_encounters_branches_BranchId" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_clinical_encounters_OrganizationId_EncounterNumber" ON "vitacore"."clinical_encounters" ("OrganizationId","EncounterNumber");
            CREATE INDEX "IX_clinical_encounters_OrganizationId_BranchId_PatientId_OccurredAtUtc" ON "vitacore"."clinical_encounters" ("OrganizationId","BranchId","PatientId","OccurredAtUtc");
            CREATE INDEX "IX_clinical_encounters_BranchId" ON "vitacore"."clinical_encounters" ("BranchId");
            CREATE INDEX "IX_clinical_encounters_PatientId" ON "vitacore"."clinical_encounters" ("PatientId");

            CREATE TABLE "vitacore"."clinical_observations" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "EncounterId" uuid NOT NULL, "RecordedByIdentityId" uuid NOT NULL,
                "Code" varchar(80) NOT NULL, "Display" varchar(160) NOT NULL, "NumericValue" numeric NULL,
                "TextValue" varchar(500) NULL, "Unit" varchar(40) NULL, "EffectiveAtUtc" timestamptz NOT NULL,
                CONSTRAINT "PK_clinical_observations" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_observations_encounters_EncounterId" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_observations_identities_RecordedByIdentityId" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_clinical_observations_OrganizationId_EncounterId_EffectiveAtUtc" ON "vitacore"."clinical_observations" ("OrganizationId","EncounterId","EffectiveAtUtc");
            CREATE INDEX "IX_clinical_observations_EncounterId" ON "vitacore"."clinical_observations" ("EncounterId");
            CREATE INDEX "IX_clinical_observations_RecordedByIdentityId" ON "vitacore"."clinical_observations" ("RecordedByIdentityId");

            CREATE TABLE "vitacore"."clinical_notes" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "EncounterId" uuid NOT NULL, "AuthoredByIdentityId" uuid NOT NULL,
                "SignedByIdentityId" uuid NULL, "NoteType" varchar(60) NOT NULL, "Subjective" varchar(20000) NULL,
                "Objective" varchar(20000) NULL, "Assessment" varchar(20000) NULL, "Plan" varchar(20000) NULL,
                "StatusCode" varchar(20) NOT NULL, "SignedAtUtc" timestamptz NULL,
                CONSTRAINT "PK_clinical_notes" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_notes_encounters_EncounterId" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_notes_authors_AuthoredByIdentityId" FOREIGN KEY ("AuthoredByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_notes_signers_SignedByIdentityId" FOREIGN KEY ("SignedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_clinical_notes_OrganizationId_EncounterId_CreatedAtUtc" ON "vitacore"."clinical_notes" ("OrganizationId","EncounterId","CreatedAtUtc");
            CREATE INDEX "IX_clinical_notes_EncounterId" ON "vitacore"."clinical_notes" ("EncounterId");
            CREATE INDEX "IX_clinical_notes_AuthoredByIdentityId" ON "vitacore"."clinical_notes" ("AuthoredByIdentityId");
            CREATE INDEX "IX_clinical_notes_SignedByIdentityId" ON "vitacore"."clinical_notes" ("SignedByIdentityId");

            CREATE TABLE "vitacore"."clinical_diagnoses" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "EncounterId" uuid NOT NULL, "RecordedByIdentityId" uuid NOT NULL,
                "CodingSystem" varchar(60) NOT NULL, "Code" varchar(80) NOT NULL, "Display" varchar(240) NOT NULL,
                "CategoryCode" varchar(40) NOT NULL, "IsPrimary" boolean NOT NULL,
                CONSTRAINT "PK_clinical_diagnoses" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_diagnoses_encounters_EncounterId" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_diagnoses_authors_RecordedByIdentityId" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_clinical_diagnoses_OrganizationId_EncounterId_IsPrimary" ON "vitacore"."clinical_diagnoses" ("OrganizationId","EncounterId","IsPrimary");
            CREATE INDEX "IX_clinical_diagnoses_EncounterId" ON "vitacore"."clinical_diagnoses" ("EncounterId");
            CREATE INDEX "IX_clinical_diagnoses_RecordedByIdentityId" ON "vitacore"."clinical_diagnoses" ("RecordedByIdentityId");

            CREATE TABLE "vitacore"."clinical_medication_plans" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "EncounterId" uuid NOT NULL, "AuthoredByIdentityId" uuid NOT NULL,
                "MedicationDisplay" varchar(240) NOT NULL, "MedicationCode" varchar(80) NULL, "Dose" varchar(100) NULL,
                "Route" varchar(80) NULL, "Frequency" varchar(100) NULL, "Duration" varchar(100) NULL,
                "Quantity" numeric NULL, "Instructions" varchar(2000) NULL, "StatusCode" varchar(20) NOT NULL,
                CONSTRAINT "PK_clinical_medication_plans" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_medication_plans_encounters_EncounterId" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_medication_plans_authors_AuthoredByIdentityId" FOREIGN KEY ("AuthoredByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_clinical_medication_plans_OrganizationId_EncounterId" ON "vitacore"."clinical_medication_plans" ("OrganizationId","EncounterId");
            CREATE INDEX "IX_clinical_medication_plans_EncounterId" ON "vitacore"."clinical_medication_plans" ("EncounterId");
            CREATE INDEX "IX_clinical_medication_plans_AuthoredByIdentityId" ON "vitacore"."clinical_medication_plans" ("AuthoredByIdentityId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."clinical_medication_plans";
            DROP TABLE IF EXISTS "vitacore"."clinical_diagnoses";
            DROP TABLE IF EXISTS "vitacore"."clinical_notes";
            DROP TABLE IF EXISTS "vitacore"."clinical_observations";
            DROP TABLE IF EXISTS "vitacore"."clinical_encounters";
            """);
    }
}