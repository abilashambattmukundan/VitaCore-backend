using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215130000_WorkforceShiftAttendance")]
public sealed class WorkforceShiftAttendance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."staff_profiles" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "ExternalIdentityId" uuid NOT NULL,
          "EmployeeNumber" varchar(40) NOT NULL, "DisplayName" varchar(160) NOT NULL,
          "JobTitle" varchar(120) NOT NULL, "EmploymentType" varchar(24) NOT NULL,
          "JoinedOn" date NOT NULL, "StatusCode" varchar(24) NOT NULL,
          CONSTRAINT "FK_staff_profiles_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_staff_profiles_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_staff_profiles_identity" FOREIGN KEY ("ExternalIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_staff_profiles_status" CHECK ("StatusCode" IN ('ACTIVE','ON_LEAVE','INACTIVE')),
          CONSTRAINT "CK_staff_profiles_employment_type" CHECK ("EmploymentType" IN ('FULL_TIME','PART_TIME','CONTRACT','TEMPORARY'))
        );
        CREATE UNIQUE INDEX "IX_staff_profiles_OrganizationId_BranchId_EmployeeNumber" ON "vitacore"."staff_profiles" ("OrganizationId","BranchId","EmployeeNumber");
        CREATE UNIQUE INDEX "IX_staff_profiles_OrganizationId_BranchId_ExternalIdentityId" ON "vitacore"."staff_profiles" ("OrganizationId","BranchId","ExternalIdentityId");
        CREATE INDEX "IX_staff_profiles_BranchId" ON "vitacore"."staff_profiles" ("BranchId");
        CREATE INDEX "IX_staff_profiles_ExternalIdentityId" ON "vitacore"."staff_profiles" ("ExternalIdentityId");

        CREATE TABLE "vitacore"."shift_templates" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "ShiftCode" varchar(32) NOT NULL,
          "DisplayName" varchar(100) NOT NULL, "StartsAt" time without time zone NOT NULL,
          "EndsAt" time without time zone NOT NULL, "DepartmentCode" varchar(60) NULL, "IsActive" boolean NOT NULL,
          CONSTRAINT "FK_shift_templates_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_shift_templates_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_shift_templates_time" CHECK ("StartsAt" <> "EndsAt")
        );
        CREATE UNIQUE INDEX "IX_shift_templates_OrganizationId_BranchId_ShiftCode" ON "vitacore"."shift_templates" ("OrganizationId","BranchId","ShiftCode");
        CREATE INDEX "IX_shift_templates_BranchId" ON "vitacore"."shift_templates" ("BranchId");

        CREATE TABLE "vitacore"."shift_assignments" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "StaffProfileId" uuid NOT NULL,
          "ShiftTemplateId" uuid NOT NULL, "ShiftDate" date NOT NULL, "AssignedByIdentityId" uuid NOT NULL,
          "StatusCode" varchar(24) NOT NULL, "CancellationReason" varchar(1000) NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_shift_assignments_staff" FOREIGN KEY ("StaffProfileId") REFERENCES "vitacore"."staff_profiles" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_shift_assignments_template" FOREIGN KEY ("ShiftTemplateId") REFERENCES "vitacore"."shift_templates" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_shift_assignments_actor" FOREIGN KEY ("AssignedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_shift_assignments_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_shift_assignments_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_shift_assignments_status" CHECK ("StatusCode" IN ('SCHEDULED','CANCELLED')),
          CONSTRAINT "CK_shift_assignments_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_shift_assignments_OrganizationId_BranchId_StaffProfileId_ShiftDate" ON "vitacore"."shift_assignments" ("OrganizationId","BranchId","StaffProfileId","ShiftDate");
        CREATE INDEX "IX_shift_assignments_AssignedByIdentityId" ON "vitacore"."shift_assignments" ("AssignedByIdentityId");
        CREATE INDEX "IX_shift_assignments_BranchId" ON "vitacore"."shift_assignments" ("BranchId");
        CREATE INDEX "IX_shift_assignments_ShiftTemplateId" ON "vitacore"."shift_assignments" ("ShiftTemplateId");
        CREATE INDEX "IX_shift_assignments_StaffProfileId" ON "vitacore"."shift_assignments" ("StaffProfileId");

        CREATE TABLE "vitacore"."attendance_records" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "StaffProfileId" uuid NOT NULL,
          "ShiftAssignmentId" uuid NOT NULL, "AttendanceDate" date NOT NULL, "RecordedByIdentityId" uuid NOT NULL,
          "IdempotencyKey" varchar(120) NOT NULL, "SourceCode" varchar(24) NOT NULL, "StatusCode" varchar(24) NOT NULL,
          "CheckedInAtUtc" timestamptz NOT NULL, "CheckedOutAtUtc" timestamptz NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_attendance_records_staff" FOREIGN KEY ("StaffProfileId") REFERENCES "vitacore"."staff_profiles" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_attendance_records_assignment" FOREIGN KEY ("ShiftAssignmentId") REFERENCES "vitacore"."shift_assignments" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_attendance_records_actor" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_attendance_records_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_attendance_records_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_attendance_records_status" CHECK ("StatusCode" IN ('PRESENT','LATE','ABSENT')),
          CONSTRAINT "CK_attendance_records_checkout" CHECK ("CheckedOutAtUtc" IS NULL OR "CheckedOutAtUtc" >= "CheckedInAtUtc"),
          CONSTRAINT "CK_attendance_records_version" CHECK ("Version" > 0)
        );
        CREATE UNIQUE INDEX "IX_attendance_records_OrganizationId_BranchId_RecordedByIdentityId_IdempotencyKey" ON "vitacore"."attendance_records" ("OrganizationId","BranchId","RecordedByIdentityId","IdempotencyKey");
        CREATE UNIQUE INDEX "IX_attendance_records_OrganizationId_BranchId_ShiftAssignmentId" ON "vitacore"."attendance_records" ("OrganizationId","BranchId","ShiftAssignmentId");
        CREATE INDEX "IX_attendance_records_BranchId" ON "vitacore"."attendance_records" ("BranchId");
        CREATE INDEX "IX_attendance_records_RecordedByIdentityId" ON "vitacore"."attendance_records" ("RecordedByIdentityId");
        CREATE INDEX "IX_attendance_records_ShiftAssignmentId" ON "vitacore"."attendance_records" ("ShiftAssignmentId");
        CREATE INDEX "IX_attendance_records_StaffProfileId" ON "vitacore"."attendance_records" ("StaffProfileId");

        CREATE TABLE "vitacore"."workforce_leave_requests" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "StaffProfileId" uuid NOT NULL,
          "LeaveTypeCode" varchar(32) NOT NULL, "StartsOn" date NOT NULL, "EndsOn" date NOT NULL,
          "Reason" varchar(1000) NOT NULL, "RequestedByIdentityId" uuid NOT NULL, "StatusCode" varchar(24) NOT NULL,
          "RequestedAtUtc" timestamptz NOT NULL, "ReviewedByIdentityId" uuid NULL, "ReviewedAtUtc" timestamptz NULL,
          "ReviewReason" varchar(1000) NULL, "Version" integer NOT NULL,
          CONSTRAINT "FK_workforce_leave_requests_staff" FOREIGN KEY ("StaffProfileId") REFERENCES "vitacore"."staff_profiles" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_workforce_leave_requests_requester" FOREIGN KEY ("RequestedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_workforce_leave_requests_reviewer" FOREIGN KEY ("ReviewedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_workforce_leave_requests_org" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_workforce_leave_requests_branch" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_workforce_leave_requests_status" CHECK ("StatusCode" IN ('PENDING','APPROVED','REJECTED')),
          CONSTRAINT "CK_workforce_leave_requests_dates" CHECK ("EndsOn" >= "StartsOn"),
          CONSTRAINT "CK_workforce_leave_requests_version" CHECK ("Version" > 0)
        );
        CREATE INDEX "IX_workforce_leave_requests_OrganizationId_BranchId_StaffProfileId_StartsOn_EndsOn" ON "vitacore"."workforce_leave_requests" ("OrganizationId","BranchId","StaffProfileId","StartsOn","EndsOn");
        CREATE INDEX "IX_workforce_leave_requests_BranchId" ON "vitacore"."workforce_leave_requests" ("BranchId");
        CREATE INDEX "IX_workforce_leave_requests_RequestedByIdentityId" ON "vitacore"."workforce_leave_requests" ("RequestedByIdentityId");
        CREATE INDEX "IX_workforce_leave_requests_ReviewedByIdentityId" ON "vitacore"."workforce_leave_requests" ("ReviewedByIdentityId");
        CREATE INDEX "IX_workforce_leave_requests_StaffProfileId" ON "vitacore"."workforce_leave_requests" ("StaffProfileId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."workforce_leave_requests";
        DROP TABLE IF EXISTS "vitacore"."attendance_records";
        DROP TABLE IF EXISTS "vitacore"."shift_assignments";
        DROP TABLE IF EXISTS "vitacore"."shift_templates";
        DROP TABLE IF EXISTS "vitacore"."staff_profiles";
        """);
}
