using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216030000_AccountingBaseCurrency")]
public sealed class AccountingBaseCurrency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE "vitacore"."accounting_base_currencies" (
          "Id" uuid PRIMARY KEY, "CreatedAtUtc" timestamptz NOT NULL, "UpdatedAtUtc" timestamptz NULL,
          "OrganizationId" uuid NOT NULL, "BaseCurrencyCode" varchar(3) NOT NULL,
          "ConfiguredByIdentityId" uuid NOT NULL, "ConfiguredAtUtc" timestamptz NOT NULL,
          "Version" integer NOT NULL,
          CONSTRAINT "FK_accounting_base_currencies_org" FOREIGN KEY ("OrganizationId")
            REFERENCES "vitacore"."organizations" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "FK_accounting_base_currencies_actor" FOREIGN KEY ("ConfiguredByIdentityId")
            REFERENCES "vitacore"."external_identities" ("Id") ON DELETE RESTRICT,
          CONSTRAINT "CK_accounting_base_currencies_version" CHECK ("Version" > 0),
          CONSTRAINT "CK_accounting_base_currencies_code" CHECK ("BaseCurrencyCode" ~ '^[A-Z]{3}$')
        );
        CREATE UNIQUE INDEX "IX_accounting_base_currencies_OrganizationId"
          ON "vitacore"."accounting_base_currencies" ("OrganizationId");
        CREATE INDEX "IX_accounting_base_currencies_ConfiguredByIdentityId"
          ON "vitacore"."accounting_base_currencies" ("ConfiguredByIdentityId");
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE IF EXISTS "vitacore"."accounting_base_currencies";
        """);
}
