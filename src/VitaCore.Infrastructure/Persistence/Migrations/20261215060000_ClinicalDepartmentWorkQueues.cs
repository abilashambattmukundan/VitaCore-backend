using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215060000_ClinicalDepartmentWorkQueues")]
public sealed class ClinicalDepartmentWorkQueues : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."clinical_departments" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "CreatedByIdentityId" uuid NOT NULL,
                "DepartmentCode" varchar(40) NOT NULL, "DisplayName" varchar(120) NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_clinical_departments" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_departments_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_departments_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_departments_creators" FOREIGN KEY ("CreatedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_clinical_departments_OrganizationId_BranchId_DepartmentCode"
                ON "vitacore"."clinical_departments" ("OrganizationId","BranchId","DepartmentCode");
            CREATE INDEX "IX_clinical_departments_BranchId" ON "vitacore"."clinical_departments" ("BranchId");
            CREATE INDEX "IX_clinical_departments_CreatedByIdentityId" ON "vitacore"."clinical_departments" ("CreatedByIdentityId");

            CREATE TABLE "vitacore"."clinical_department_memberships" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "DepartmentId" uuid NOT NULL,
                "ExternalIdentityId" uuid NOT NULL, "GrantedByIdentityId" uuid NOT NULL, "RevokedByIdentityId" uuid NULL,
                "IsActive" boolean NOT NULL, "GrantedAtUtc" timestamptz NOT NULL, "RevokedAtUtc" timestamptz NULL,
                CONSTRAINT "PK_clinical_department_memberships" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_department_memberships_departments" FOREIGN KEY ("DepartmentId") REFERENCES "vitacore"."clinical_departments" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_department_memberships_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_department_memberships_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_department_memberships_members" FOREIGN KEY ("ExternalIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_department_memberships_grantors" FOREIGN KEY ("GrantedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_department_memberships_revokers" FOREIGN KEY ("RevokedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT
            );
            CREATE UNIQUE INDEX "IX_clinical_department_memberships_DepartmentId_ExternalIdentityId"
                ON "vitacore"."clinical_department_memberships" ("DepartmentId","ExternalIdentityId");
            CREATE INDEX "IX_clinical_department_memberships_OrganizationId_BranchId_ExternalIdentityId_IsActive"
                ON "vitacore"."clinical_department_memberships" ("OrganizationId","BranchId","ExternalIdentityId","IsActive");
            CREATE INDEX "IX_clinical_department_memberships_BranchId" ON "vitacore"."clinical_department_memberships" ("BranchId");
            CREATE INDEX "IX_clinical_department_memberships_ExternalIdentityId" ON "vitacore"."clinical_department_memberships" ("ExternalIdentityId");
            CREATE INDEX "IX_clinical_department_memberships_GrantedByIdentityId" ON "vitacore"."clinical_department_memberships" ("GrantedByIdentityId");
            CREATE INDEX "IX_clinical_department_memberships_RevokedByIdentityId" ON "vitacore"."clinical_department_memberships" ("RevokedByIdentityId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."clinical_department_memberships";
            DROP TABLE IF EXISTS "vitacore"."clinical_departments";
            """);
    }
}
