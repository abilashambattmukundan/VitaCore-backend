using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261214170000_PatientAndConsentFoundation")]
public sealed class PatientAndConsentFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."patients" (
                "Id" uuid NOT NULL,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "OrganizationId" uuid NOT NULL,
                "BranchId" uuid NOT NULL,
                "MedicalRecordNumber" character varying(40) NOT NULL,
                "GivenName" character varying(120) NOT NULL,
                "FamilyName" character varying(120) NOT NULL,
                "DateOfBirth" date NOT NULL,
                "PreferredName" character varying(120) NULL,
                "Phone" character varying(40) NULL,
                "Email" character varying(320) NULL,
                "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_patients" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patients_organizations_OrganizationId"
                    FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patients_branches_BranchId"
                    FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_patients_OrganizationId_MedicalRecordNumber"
                ON "vitacore"."patients" ("OrganizationId", "MedicalRecordNumber");
            CREATE INDEX "IX_patients_OrganizationId_BranchId"
                ON "vitacore"."patients" ("OrganizationId", "BranchId");
            CREATE INDEX "IX_patients_BranchId" ON "vitacore"."patients" ("BranchId");

            CREATE TABLE "vitacore"."patient_consents" (
                "Id" uuid NOT NULL,
                "CreatedAtUtc" timestamp with time zone NOT NULL,
                "UpdatedAtUtc" timestamp with time zone NULL,
                "OrganizationId" uuid NOT NULL,
                "PatientId" uuid NOT NULL,
                "ScopeCode" character varying(100) NOT NULL,
                "PurposeCode" character varying(100) NOT NULL,
                "GrantedAtUtc" timestamp with time zone NOT NULL,
                "ExpiresAtUtc" timestamp with time zone NULL,
                "RevokedAtUtc" timestamp with time zone NULL,
                "EvidenceReference" character varying(160) NULL,
                CONSTRAINT "PK_patient_consents" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_consents_patients_PatientId"
                    FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_consents_organizations_OrganizationId"
                    FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_patient_consents_OrganizationId_PatientId_ScopeCode_PurposeCode"
                ON "vitacore"."patient_consents" ("OrganizationId", "PatientId", "ScopeCode", "PurposeCode");
            CREATE INDEX "IX_patient_consents_PatientId" ON "vitacore"."patient_consents" ("PatientId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."patient_consents";
            DROP TABLE IF EXISTS "vitacore"."patients";
            """);
    }
}
