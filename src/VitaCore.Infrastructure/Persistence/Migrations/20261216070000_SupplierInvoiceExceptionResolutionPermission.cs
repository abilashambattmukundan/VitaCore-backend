using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261216070000_SupplierInvoiceExceptionResolutionPermission")]
public sealed class SupplierInvoiceExceptionResolutionPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DO $$
        BEGIN
          IF EXISTS (SELECT 1 FROM "vitacore"."organizations") THEN
            INSERT INTO "vitacore"."permissions" ("Id", "CreatedAtUtc", "UpdatedAtUtc", "Code", "Description")
            VALUES (gen_random_uuid(), now(), NULL, 'SUPPLIER_INVOICE.EXCEPTION_RESOLVE',
              'Resolve eligible supplier invoice match exceptions with a reason.')
            ON CONFLICT ("Code") DO NOTHING;

            INSERT INTO "vitacore"."role_permissions" ("RoleId", "PermissionId")
            SELECT r."Id", p."Id"
            FROM "vitacore"."roles" r
            CROSS JOIN "vitacore"."permissions" p
            WHERE r."Code" = 'ORGANIZATION_ADMIN'
              AND p."Code" = 'SUPPLIER_INVOICE.EXCEPTION_RESOLVE'
            ON CONFLICT ("RoleId", "PermissionId") DO NOTHING;
          END IF;
        END $$;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM "vitacore"."role_permissions"
        WHERE "PermissionId" IN (SELECT "Id" FROM "vitacore"."permissions"
          WHERE "Code" = 'SUPPLIER_INVOICE.EXCEPTION_RESOLVE');
        DELETE FROM "vitacore"."permissions" WHERE "Code" = 'SUPPLIER_INVOICE.EXCEPTION_RESOLVE';
        """);
}
