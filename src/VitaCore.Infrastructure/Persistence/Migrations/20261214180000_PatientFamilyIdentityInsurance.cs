using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261214180000_PatientFamilyIdentityInsurance")]
public sealed class PatientFamilyIdentityInsurance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."patient_families" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "FamilyNumber" varchar(40) NOT NULL, "DisplayName" varchar(160) NOT NULL,
                "IsActive" boolean NOT NULL, CONSTRAINT "PK_patient_families" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_families_organizations_OrganizationId" FOREIGN KEY ("OrganizationId")
                    REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_patient_families_OrganizationId_FamilyNumber" ON "vitacore"."patient_families" ("OrganizationId","FamilyNumber");
            CREATE INDEX "IX_patient_families_OrganizationId" ON "vitacore"."patient_families" ("OrganizationId");

            CREATE TABLE "vitacore"."patient_family_members" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "FamilyId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "RelationshipCode" varchar(40) NOT NULL, "IsPrimaryContact" boolean NOT NULL,
                CONSTRAINT "PK_patient_family_members" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_family_members_patient_families_FamilyId" FOREIGN KEY ("FamilyId")
                    REFERENCES "vitacore"."patient_families" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_family_members_patients_PatientId" FOREIGN KEY ("PatientId")
                    REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_family_members_organizations_OrganizationId" FOREIGN KEY ("OrganizationId")
                    REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_patient_family_members_FamilyId_PatientId" ON "vitacore"."patient_family_members" ("FamilyId","PatientId");
            CREATE INDEX "IX_patient_family_members_PatientId" ON "vitacore"."patient_family_members" ("PatientId");
            CREATE INDEX "IX_patient_family_members_OrganizationId" ON "vitacore"."patient_family_members" ("OrganizationId");

            CREATE TABLE "vitacore"."patient_representative_authorizations" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "PatientId" uuid NOT NULL, "RepresentativePatientId" uuid NOT NULL,
                "AuthorityCode" varchar(60) NOT NULL, "ScopeCode" varchar(100) NOT NULL, "EvidenceReference" varchar(160) NOT NULL,
                "GrantedAtUtc" timestamptz NOT NULL, "ExpiresAtUtc" timestamptz NULL, "RevokedAtUtc" timestamptz NULL,
                CONSTRAINT "PK_patient_representative_authorizations" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_representative_authorizations_patients_PatientId" FOREIGN KEY ("PatientId")
                    REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_representative_authorizations_patients_RepresentativePatientId" FOREIGN KEY ("RepresentativePatientId")
                    REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_representative_authorizations_organizations_OrganizationId" FOREIGN KEY ("OrganizationId")
                    REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_patient_representative_authorizations_OrganizationId_PatientId_RepresentativePatientId_ScopeCode"
                ON "vitacore"."patient_representative_authorizations" ("OrganizationId","PatientId","RepresentativePatientId","ScopeCode");
            CREATE INDEX "IX_patient_representative_authorizations_RepresentativePatientId"
                ON "vitacore"."patient_representative_authorizations" ("RepresentativePatientId");
            CREATE INDEX "IX_patient_representative_authorizations_PatientId"
                ON "vitacore"."patient_representative_authorizations" ("PatientId");

            CREATE TABLE "vitacore"."patient_identity_references" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "PatientId" uuid NOT NULL, "ProviderCode" varchar(80) NOT NULL,
                "ProviderSubjectReference" varchar(256) NOT NULL, "VerificationRequestReference" varchar(160) NOT NULL,
                "VerificationStatus" varchar(30) NOT NULL, "VerifiedAtUtc" timestamptz NULL,
                "ProviderTransactionReference" varchar(160) NULL,
                CONSTRAINT "PK_patient_identity_references" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_patient_identity_references_patients_PatientId" FOREIGN KEY ("PatientId")
                    REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_patient_identity_references_organizations_OrganizationId" FOREIGN KEY ("OrganizationId")
                    REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_patient_identity_references_OrganizationId_ProviderCode_ProviderSubjectReference"
                ON "vitacore"."patient_identity_references" ("OrganizationId","ProviderCode","ProviderSubjectReference");
            CREATE INDEX "IX_patient_identity_references_PatientId" ON "vitacore"."patient_identity_references" ("PatientId");

            CREATE TABLE "vitacore"."insurance_coverages" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "PatientId" uuid NULL, "FamilyId" uuid NULL,
                "CoverageOrder" varchar(20) NOT NULL, "PayerCode" varchar(80) NOT NULL,
                "CoverageVaultReference" varchar(256) NOT NULL, "EffectiveFrom" date NOT NULL,
                "EffectiveTo" date NULL, "VerificationStatus" varchar(30) NOT NULL,
                CONSTRAINT "PK_insurance_coverages" PRIMARY KEY ("Id"),
                CONSTRAINT "CK_insurance_coverages_single_owner" CHECK (("PatientId" IS NOT NULL AND "FamilyId" IS NULL) OR ("PatientId" IS NULL AND "FamilyId" IS NOT NULL)),
                CONSTRAINT "FK_insurance_coverages_patients_PatientId" FOREIGN KEY ("PatientId")
                    REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_insurance_coverages_patient_families_FamilyId" FOREIGN KEY ("FamilyId")
                    REFERENCES "vitacore"."patient_families" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_insurance_coverages_organizations_OrganizationId" FOREIGN KEY ("OrganizationId")
                    REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT
            );
            CREATE INDEX "IX_insurance_coverages_OrganizationId_PatientId_CoverageOrder"
                ON "vitacore"."insurance_coverages" ("OrganizationId","PatientId","CoverageOrder");
            CREATE INDEX "IX_insurance_coverages_OrganizationId_FamilyId_CoverageOrder"
                ON "vitacore"."insurance_coverages" ("OrganizationId","FamilyId","CoverageOrder");
            CREATE INDEX "IX_insurance_coverages_PatientId" ON "vitacore"."insurance_coverages" ("PatientId");
            CREATE INDEX "IX_insurance_coverages_FamilyId" ON "vitacore"."insurance_coverages" ("FamilyId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."insurance_coverages";
            DROP TABLE IF EXISTS "vitacore"."patient_identity_references";
            DROP TABLE IF EXISTS "vitacore"."patient_representative_authorizations";
            DROP TABLE IF EXISTS "vitacore"."patient_family_members";
            DROP TABLE IF EXISTS "vitacore"."patient_families";
            """);
    }
}
