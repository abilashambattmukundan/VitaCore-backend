using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216050000_PurchaseOrderCurrency")]
public sealed class PurchaseOrderCurrency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "vitacore"."purchase_orders"
          ADD COLUMN "CurrencyCode" varchar(3) NULL,
          ADD CONSTRAINT "CK_purchase_orders_currency"
            CHECK ("CurrencyCode" IS NULL OR (char_length("CurrencyCode") = 3 AND "CurrencyCode" = upper("CurrencyCode")));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE "vitacore"."purchase_orders"
          DROP CONSTRAINT IF EXISTS "CK_purchase_orders_currency",
          DROP COLUMN IF EXISTS "CurrencyCode";
        """);
}
