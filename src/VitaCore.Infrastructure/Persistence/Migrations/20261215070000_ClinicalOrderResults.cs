using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215070000_ClinicalOrderResults")]
public sealed class ClinicalOrderResults : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE "vitacore"."clinical_order_results" (
                "Id" uuid NOT NULL, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
                "OrganizationId" uuid NOT NULL, "BranchId" uuid NOT NULL, "PatientId" uuid NOT NULL,
                "EncounterId" uuid NOT NULL, "OrderId" uuid NOT NULL, "RecordedByIdentityId" uuid NOT NULL,
                "SupersedesResultId" uuid NULL, "ResultTypeCode" varchar(32) NOT NULL,
                "StatusCode" varchar(32) NOT NULL, "Display" varchar(240) NOT NULL,
                "ResultCode" varchar(100) NULL, "Value" varchar(120) NULL, "Unit" varchar(40) NULL,
                "InterpretationCode" varchar(40) NULL, "Summary" varchar(4000) NULL,
                "SourceCode" varchar(40) NOT NULL, "SourceReference" varchar(256) NULL,
                "AmendmentReason" varchar(1000) NULL, "ObservedAtUtc" timestamptz NULL,
                "RecordedAtUtc" timestamptz NOT NULL, "Version" integer NOT NULL,
                CONSTRAINT "PK_clinical_order_results" PRIMARY KEY ("Id"),
                CONSTRAINT "FK_clinical_order_results_orders" FOREIGN KEY ("OrderId") REFERENCES "vitacore"."clinical_orders" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_patients" FOREIGN KEY ("PatientId") REFERENCES "vitacore"."patients" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_encounters" FOREIGN KEY ("EncounterId") REFERENCES "vitacore"."clinical_encounters" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_organizations" FOREIGN KEY ("OrganizationId") REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_branches" FOREIGN KEY ("BranchId") REFERENCES "vitacore"."branches" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_recorders" FOREIGN KEY ("RecordedByIdentityId") REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "FK_clinical_order_results_supersedes" FOREIGN KEY ("SupersedesResultId") REFERENCES "vitacore"."clinical_order_results" ("Id") ON DELETE RESTRICT,
                CONSTRAINT "CK_clinical_order_results_status" CHECK ("StatusCode" IN ('PRELIMINARY','FINAL','AMENDED','ENTERED_IN_ERROR')),
                CONSTRAINT "CK_clinical_order_results_type" CHECK ("ResultTypeCode" IN ('VALUE','REPORT','IMAGE_REFERENCE','NOTE')),
                CONSTRAINT "CK_clinical_order_results_version" CHECK ("Version" > 0)
            );
            CREATE INDEX "IX_clinical_order_results_OrganizationId_BranchId_OrderId_RecordedAtUtc"
                ON "vitacore"."clinical_order_results" ("OrganizationId","BranchId","OrderId","RecordedAtUtc");
            CREATE INDEX "IX_clinical_order_results_OrderId" ON "vitacore"."clinical_order_results" ("OrderId");
            CREATE INDEX "IX_clinical_order_results_BranchId" ON "vitacore"."clinical_order_results" ("BranchId");
            CREATE INDEX "IX_clinical_order_results_PatientId" ON "vitacore"."clinical_order_results" ("PatientId");
            CREATE INDEX "IX_clinical_order_results_EncounterId" ON "vitacore"."clinical_order_results" ("EncounterId");
            CREATE INDEX "IX_clinical_order_results_RecordedByIdentityId" ON "vitacore"."clinical_order_results" ("RecordedByIdentityId");
            CREATE UNIQUE INDEX "IX_clinical_order_results_SupersedesResultId" ON "vitacore"."clinical_order_results" ("SupersedesResultId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP TABLE IF EXISTS "vitacore"."clinical_order_results";""");
    }
}
