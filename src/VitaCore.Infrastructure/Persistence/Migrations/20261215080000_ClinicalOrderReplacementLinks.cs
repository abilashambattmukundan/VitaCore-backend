using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215080000_ClinicalOrderReplacementLinks")]
public sealed class ClinicalOrderReplacementLinks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "vitacore"."clinical_orders"
                ADD COLUMN "SupersedesOrderId" uuid NULL,
                ADD COLUMN "ReplacementReason" varchar(1000) NULL;
            ALTER TABLE "vitacore"."clinical_orders"
                ADD CONSTRAINT "FK_clinical_orders_supersedes"
                FOREIGN KEY ("SupersedesOrderId") REFERENCES "vitacore"."clinical_orders" ("Id") ON DELETE RESTRICT;
            CREATE UNIQUE INDEX "IX_clinical_orders_SupersedesOrderId"
                ON "vitacore"."clinical_orders" ("SupersedesOrderId");
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX IF EXISTS "vitacore"."IX_clinical_orders_SupersedesOrderId";
            ALTER TABLE "vitacore"."clinical_orders" DROP CONSTRAINT IF EXISTS "FK_clinical_orders_supersedes";
            ALTER TABLE "vitacore"."clinical_orders"
                DROP COLUMN IF EXISTS "ReplacementReason",
                DROP COLUMN IF EXISTS "SupersedesOrderId";
            """);
    }
}
