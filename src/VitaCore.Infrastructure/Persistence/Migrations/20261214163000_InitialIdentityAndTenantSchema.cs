using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Infrastructure.Persistence.Migrations;
[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261214163000_InitialIdentityAndTenantSchema")]
public sealed class InitialIdentityAndTenantSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE SCHEMA IF NOT EXISTS "vitacore";
            CREATE TABLE "vitacore"."organizations" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "Name" character varying(200) NOT NULL, "Slug" character varying(80) NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_organizations" PRIMARY KEY ("Id"));
            CREATE UNIQUE INDEX "IX_organizations_Slug" ON "vitacore"."organizations" ("Slug");

            CREATE TABLE "vitacore"."external_identities" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "IssuerTenantId" character varying(128) NOT NULL, "SubjectObjectId" character varying(128) NOT NULL,
                "DisplayName" character varying(200) NULL, "Email" character varying(320) NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_external_identities" PRIMARY KEY ("Id"));
            CREATE UNIQUE INDEX "IX_external_identities_IssuerTenantId_SubjectObjectId" ON "vitacore"."external_identities" ("IssuerTenantId", "SubjectObjectId");

            CREATE TABLE "vitacore"."permissions" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "Code" character varying(120) NOT NULL, "Description" character varying(300) NOT NULL,
                CONSTRAINT "PK_permissions" PRIMARY KEY ("Id"));
            CREATE UNIQUE INDEX "IX_permissions_Code" ON "vitacore"."permissions" ("Code");

            CREATE TABLE "vitacore"."platform_operators" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "IssuerTenantId" character varying(128) NOT NULL, "SubjectObjectId" character varying(128) NOT NULL,
                "RoleCode" character varying(60) NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_platform_operators" PRIMARY KEY ("Id"));
            CREATE UNIQUE INDEX "IX_platform_operators_IssuerTenantId_SubjectObjectId" ON "vitacore"."platform_operators" ("IssuerTenantId", "SubjectObjectId");

            CREATE TABLE "vitacore"."branches" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "OrganizationId" uuid NOT NULL, "Name" character varying(200) NOT NULL, "Code" character varying(40) NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_branches" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_branches_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT);
            CREATE UNIQUE INDEX "IX_branches_OrganizationId_Code" ON "vitacore"."branches" ("OrganizationId", "Code");

            CREATE TABLE "vitacore"."roles" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "OrganizationId" uuid NOT NULL, "Code" character varying(80) NOT NULL, "Name" character varying(120) NOT NULL,
                CONSTRAINT "PK_roles" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_roles_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT);
            CREATE UNIQUE INDEX "IX_roles_OrganizationId_Code" ON "vitacore"."roles" ("OrganizationId", "Code");

            CREATE TABLE "vitacore"."role_permissions" (
                "RoleId" uuid NOT NULL, "PermissionId" uuid NOT NULL,
                CONSTRAINT "PK_role_permissions" PRIMARY KEY ("RoleId", "PermissionId"),
                CONSTRAINT "FK_role_permissions_roles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "vitacore"."roles" ("Id") ON DELETE CASCADE,
                CONSTRAINT "FK_role_permissions_permissions_PermissionId" FOREIGN KEY ("PermissionId") REFERENCES "vitacore"."permissions" ("Id") ON DELETE RESTRICT);
            CREATE INDEX "IX_role_permissions_PermissionId" ON "vitacore"."role_permissions" ("PermissionId");

            CREATE TABLE "vitacore"."organization_memberships" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "ExternalIdentityId" uuid NOT NULL, "OrganizationId" uuid NOT NULL, "RoleId" uuid NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_organization_memberships" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_organization_memberships_external_identities_ExternalIdentityId" FOREIGN KEY ("ExternalIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_organization_memberships_organizations_OrganizationId" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_organization_memberships_roles_RoleId" FOREIGN KEY ("RoleId") REFERENCES "vitacore"."roles" ("Id") ON DELETE RESTRICT);
            CREATE UNIQUE INDEX "IX_organization_memberships_ExternalIdentityId_OrganizationId" ON "vitacore"."organization_memberships" ("ExternalIdentityId", "OrganizationId");
            CREATE INDEX "IX_organization_memberships_OrganizationId" ON "vitacore"."organization_memberships" ("OrganizationId");
            CREATE INDEX "IX_organization_memberships_RoleId" ON "vitacore"."organization_memberships" ("RoleId");

            CREATE TABLE "vitacore"."branch_memberships" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "OrganizationMembershipId" uuid NOT NULL, "BranchId" uuid NOT NULL, "IsActive" boolean NOT NULL,
                CONSTRAINT "PK_branch_memberships" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_branch_memberships_organization_memberships_OrganizationMembershipId" FOREIGN KEY ("OrganizationMembershipId") REFERENCES "vitacore"."organization_memberships" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_branch_memberships_branches_BranchId" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT);
            CREATE UNIQUE INDEX "IX_branch_memberships_OrganizationMembershipId_BranchId" ON "vitacore"."branch_memberships" ("OrganizationMembershipId", "BranchId");
            CREATE INDEX "IX_branch_memberships_BranchId" ON "vitacore"."branch_memberships" ("BranchId");

            CREATE TABLE "vitacore"."audit_events" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamp with time zone NOT NULL, "UpdatedAtUtc" timestamp with time zone NULL,
                "ActorIdentityId" uuid NULL, "OrganizationId" uuid NULL, "Action" character varying(120) NOT NULL,
                "ResourceType" character varying(120) NOT NULL, "ResourceId" character varying(160) NULL,
                "Outcome" character varying(40) NOT NULL, "CorrelationId" character varying(100) NULL,
                CONSTRAINT "PK_audit_events" PRIMARY KEY ("Id"));
            CREATE INDEX "IX_audit_events_OrganizationId_CreatedAtUtc" ON "vitacore"."audit_events" ("OrganizationId", "CreatedAtUtc");
            CREATE INDEX "IX_audit_events_ActorIdentityId" ON "vitacore"."audit_events" ("ActorIdentityId");
            """);
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE IF EXISTS "vitacore"."audit_events";
            DROP TABLE IF EXISTS "vitacore"."branch_memberships";
            DROP TABLE IF EXISTS "vitacore"."organization_memberships";
            DROP TABLE IF EXISTS "vitacore"."role_permissions";
            DROP TABLE IF EXISTS "vitacore"."roles";
            DROP TABLE IF EXISTS "vitacore"."branches";
            DROP TABLE IF EXISTS "vitacore"."platform_operators";
            DROP TABLE IF EXISTS "vitacore"."permissions";
            DROP TABLE IF EXISTS "vitacore"."external_identities";
            DROP TABLE IF EXISTS "vitacore"."organizations";
            """);
    }
}
