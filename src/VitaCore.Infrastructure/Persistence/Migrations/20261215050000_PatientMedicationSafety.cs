using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215050000_PatientMedicationSafety")]
public sealed class PatientMedicationSafety : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."patient_allergy_statements" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "RecordedByIdentityId" uuid NOT NULL, "VerifiedByIdentityId" uuid NULL,
                "SubstanceDisplay" varchar(240) NOT NULL, "SubstanceCodeSystem" varchar(80) NULL,
                "SubstanceCode" varchar(100) NULL, "Reaction" varchar(1000) NOT NULL,
                "SeverityCode" varchar(24) NOT NULL, "ClinicalStatusCode" varchar(24) NOT NULL,
                "VerificationStatusCode" varchar(24) NOT NULL, "SourceCode" varchar(40) NOT NULL,
                "OnsetAtUtc" timestamptz NULL, "RecordedAtUtc" timestamptz NOT NULL, "VerifiedAtUtc" timestamptz NULL,
                CONSTRAINT "PK_patient_allergy_statements" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_allergy_statements_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_statements_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_statements_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_statements_recorders" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_statements_verifiers" FOREIGN KEY ("VerifiedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_patient_allergy_verification" CHECK ("VerificationStatusCode" IN ('UNVERIFIED','VERIFIED','ENTERED_IN_ERROR')),
                CONSTRAINT "CK_patient_allergy_severity" CHECK ("SeverityCode" IN ('MILD','MODERATE','SEVERE','UNKNOWN')),
                CONSTRAINT "CK_patient_allergy_clinical_status" CHECK ("ClinicalStatusCode" IN ('ACTIVE','INACTIVE','RESOLVED'))
            );
            CREATE INDEX "IX_patient_allergy_statements_OrganizationId_BranchId_PatientId_VerificationStatusCode"
                ON "vitacore"."patient_allergy_statements" ("OrganizationId","BranchId","PatientId","VerificationStatusCode");
            CREATE INDEX "IX_patient_allergy_statements_BranchId" ON "vitacore"."patient_allergy_statements" ("BranchId");
            CREATE INDEX "IX_patient_allergy_statements_PatientId" ON "vitacore"."patient_allergy_statements" ("PatientId");
            CREATE INDEX "IX_patient_allergy_statements_RecordedByIdentityId" ON "vitacore"."patient_allergy_statements" ("RecordedByIdentityId");
            CREATE INDEX "IX_patient_allergy_statements_VerifiedByIdentityId" ON "vitacore"."patient_allergy_statements" ("VerifiedByIdentityId");

            CREATE TABLE "vitacore"."patient_allergy_reconciliations" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "RecordedByIdentityId" uuid NOT NULL, "ReviewedByIdentityId" uuid NULL,
                "StatusCode" varchar(40) NOT NULL, "SourceCode" varchar(40) NOT NULL,
                "SourceReference" varchar(256) NULL, "Notes" varchar(2000) NULL,
                "RecordedAtUtc" timestamptz NOT NULL, "ReviewedAtUtc" timestamptz NULL, "Version" integer NOT NULL,
                CONSTRAINT "PK_patient_allergy_reconciliations" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_allergy_reconciliations_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_reconciliations_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_reconciliations_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_reconciliations_recorders" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_allergy_reconciliations_reviewers" FOREIGN KEY ("ReviewedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_patient_allergy_reconciliation_status" CHECK ("StatusCode" IN ('RECONCILIATION_REQUIRED','REVIEWED_NO_KNOWN_ALLERGIES','ALLERGIES_RECORDED')),
                CONSTRAINT "CK_patient_allergy_reconciliation_version" CHECK ("Version" > 0)
            );
            CREATE INDEX "IX_patient_allergy_reconciliations_OrganizationId_BranchId_PatientId_RecordedAtUtc"
                ON "vitacore"."patient_allergy_reconciliations" ("OrganizationId","BranchId","PatientId","RecordedAtUtc");
            CREATE INDEX "IX_patient_allergy_reconciliations_BranchId" ON "vitacore"."patient_allergy_reconciliations" ("BranchId");
            CREATE INDEX "IX_patient_allergy_reconciliations_PatientId" ON "vitacore"."patient_allergy_reconciliations" ("PatientId");
            CREATE INDEX "IX_patient_allergy_reconciliations_RecordedByIdentityId" ON "vitacore"."patient_allergy_reconciliations" ("RecordedByIdentityId");
            CREATE INDEX "IX_patient_allergy_reconciliations_ReviewedByIdentityId" ON "vitacore"."patient_allergy_reconciliations" ("ReviewedByIdentityId");

            CREATE TABLE "vitacore"."patient_medication_reconciliations" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "RecordedByIdentityId" uuid NOT NULL, "ReviewedByIdentityId" uuid NULL,
                "StatusCode" varchar(32) NOT NULL, "SourceCode" varchar(40) NOT NULL,
                "SourceReference" varchar(256) NULL, "Notes" varchar(2000) NULL,
                "ReconciledAtUtc" timestamptz NOT NULL, "ReviewedAtUtc" timestamptz NULL, "Version" integer NOT NULL,
                CONSTRAINT "PK_patient_medication_reconciliations" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_medication_reconciliations_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_reconciliations_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_reconciliations_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_reconciliations_recorders" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_reconciliations_reviewers" FOREIGN KEY ("ReviewedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_patient_medication_reconciliation_status" CHECK ("StatusCode" IN ('UNKNOWN','RECONCILIATION_REQUIRED','REVIEWED_NO_CURRENT_MEDICATION','MEDICATIONS_RECORDED')),
                CONSTRAINT "CK_patient_medication_reconciliation_version" CHECK ("Version" > 0)
            );
            CREATE INDEX "IX_patient_medication_reconciliations_OrganizationId_BranchId_PatientId_ReconciledAtUtc"
                ON "vitacore"."patient_medication_reconciliations" ("OrganizationId","BranchId","PatientId","ReconciledAtUtc");
            CREATE INDEX "IX_patient_medication_reconciliations_BranchId" ON "vitacore"."patient_medication_reconciliations" ("BranchId");
            CREATE INDEX "IX_patient_medication_reconciliations_PatientId" ON "vitacore"."patient_medication_reconciliations" ("PatientId");
            CREATE INDEX "IX_patient_medication_reconciliations_RecordedByIdentityId" ON "vitacore"."patient_medication_reconciliations" ("RecordedByIdentityId");
            CREATE INDEX "IX_patient_medication_reconciliations_ReviewedByIdentityId" ON "vitacore"."patient_medication_reconciliations" ("ReviewedByIdentityId");

            CREATE TABLE "vitacore"."patient_medication_statements" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "ReconciliationId" uuid NOT NULL, "RecordedByIdentityId" uuid NOT NULL,
                "MedicationDisplay" varchar(240) NOT NULL, "MedicationCodeSystem" varchar(80) NULL,
                "MedicationCode" varchar(100) NULL, "StatusCode" varchar(24) NOT NULL,
                "SourceCode" varchar(40) NOT NULL, "Dose" varchar(100) NULL, "Route" varchar(80) NULL,
                "Frequency" varchar(100) NULL, "EffectiveFromUtc" timestamptz NULL, "EffectiveToUtc" timestamptz NULL,
                CONSTRAINT "PK_patient_medication_statements" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_medication_statements_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_statements_reconciliations" FOREIGN KEY ("ReconciliationId") REFERENCES "vitacore"."patient_medication_reconciliations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_statements_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_statements_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_medication_statements_recorders" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_patient_medication_statement_status" CHECK ("StatusCode" IN ('REPORTED','TAKING','NOT_TAKING','ON_HOLD','DISCONTINUED')),
                CONSTRAINT "CK_patient_medication_statement_dates" CHECK ("EffectiveToUtc" IS NULL OR "EffectiveFromUtc" IS NULL OR "EffectiveToUtc" >= "EffectiveFromUtc")
            );
            CREATE INDEX "IX_patient_medication_statements_OrganizationId_BranchId_PatientId_ReconciliationId"
                ON "vitacore"."patient_medication_statements" ("OrganizationId","BranchId","PatientId","ReconciliationId");
            CREATE INDEX "IX_patient_medication_statements_BranchId" ON "vitacore"."patient_medication_statements" ("BranchId");
            CREATE INDEX "IX_patient_medication_statements_ReconciliationId" ON "vitacore"."patient_medication_statements" ("ReconciliationId");
            CREATE INDEX "IX_patient_medication_statements_PatientId" ON "vitacore"."patient_medication_statements" ("PatientId");
            CREATE INDEX "IX_patient_medication_statements_RecordedByIdentityId" ON "vitacore"."patient_medication_statements" ("RecordedByIdentityId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."patient_medication_statements";
            DROP TABLE IF EXISTS "vitacore"."patient_allergy_reconciliations";
            DROP TABLE IF EXISTS "vitacore"."patient_medication_reconciliations";
            DROP TABLE IF EXISTS "vitacore"."patient_allergy_statements";
            """);
    }
}
