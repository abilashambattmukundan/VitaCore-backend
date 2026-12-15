using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216040000_AccountsPayablePermissionCatalog")]
public sealed class AccountsPayablePermissionCatalog : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$
        BEGIN
          IF EXISTS (SELECT 1 FROM "vitacore"."organizations") THEN
            WITH permission_data("Code", "Description") AS (
              VALUES
                ('SUPPLIER_INVOICE.READ', 'Read branch supplier invoices and their matching status.'),
                ('SUPPLIER_INVOICE.CAPTURE', 'Capture and correct draft supplier invoices.'),
                ('SUPPLIER_INVOICE.MATCH', 'Run purchase-order and goods-receipt invoice matching.'),
                ('SUPPLIER_INVOICE.APPROVE', 'Approve fully matched supplier invoices independently.'),
                ('SUPPLIER_INVOICE.JOURNAL_HANDOFF', 'Create a balanced draft accounting journal from an approved supplier invoice.')
            )
            INSERT INTO "vitacore"."permissions" ("Id", "CreatedAtUtc", "UpdatedAtUtc", "Code", "Description")
            SELECT gen_random_uuid(), now(), NULL, "Code", "Description"
            FROM permission_data
            ON CONFLICT ("Code") DO NOTHING;

            INSERT INTO "vitacore"."role_permissions" ("RoleId", "PermissionId")
            SELECT r."Id", p."Id"
            FROM "vitacore"."roles" r
            CROSS JOIN "vitacore"."permissions" p
            WHERE r."Code" = 'ORGANIZATION_ADMIN'
              AND p."Code" IN (
                'SUPPLIER_INVOICE.READ',
                'SUPPLIER_INVOICE.CAPTURE',
                'SUPPLIER_INVOICE.MATCH',
                'SUPPLIER_INVOICE.APPROVE',
                'SUPPLIER_INVOICE.JOURNAL_HANDOFF'
              )
            ON CONFLICT ("RoleId", "PermissionId") DO NOTHING;
          END IF;
        END $$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "vitacore"."role_permissions"
        WHERE "PermissionId" IN (
          SELECT "Id" FROM "vitacore"."permissions"
          WHERE "Code" IN (
            'SUPPLIER_INVOICE.READ',
            'SUPPLIER_INVOICE.CAPTURE',
            'SUPPLIER_INVOICE.MATCH',
            'SUPPLIER_INVOICE.APPROVE',
            'SUPPLIER_INVOICE.JOURNAL_HANDOFF'
          )
        );
        DELETE FROM "vitacore"."permissions"
        WHERE "Code" IN (
          'SUPPLIER_INVOICE.READ',
          'SUPPLIER_INVOICE.CAPTURE',
          'SUPPLIER_INVOICE.MATCH',
          'SUPPLIER_INVOICE.APPROVE',
          'SUPPLIER_INVOICE.JOURNAL_HANDOFF'
        );
        """);
}
