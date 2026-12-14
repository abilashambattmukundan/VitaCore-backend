using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215085000_AllergyCorrectionGovernance")]
public sealed class AllergyCorrectionGovernance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "EnteredInErrorByIdentityId",
            schema: "vitacore",
            table: "patient_allergy_statements",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "EnteredInErrorAtUtc",
            schema: "vitacore",
            table: "patient_allergy_statements",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EnteredInErrorReason",
            schema: "vitacore",
            table: "patient_allergy_statements",
            type: "character varying(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_patient_allergy_statements_EnteredInErrorByIdentityId",
            schema: "vitacore",
            table: "patient_allergy_statements",
            column: "EnteredInErrorByIdentityId");

        migrationBuilder.AddForeignKey(
            name: "FK_patient_allergy_statements_entered_in_error_by",
            schema: "vitacore",
            table: "patient_allergy_statements",
            column: "EnteredInErrorByIdentityId",
            principalSchema: "vitacore",
            principalTable: "external_identities",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_patient_allergy_statements_entered_in_error_by",
            schema: "vitacore",
            table: "patient_allergy_statements");
        migrationBuilder.DropIndex(
            name: "IX_patient_allergy_statements_EnteredInErrorByIdentityId",
            schema: "vitacore",
            table: "patient_allergy_statements");
        migrationBuilder.DropColumn(name: "EnteredInErrorByIdentityId", schema: "vitacore", table: "patient_allergy_statements");
        migrationBuilder.DropColumn(name: "EnteredInErrorAtUtc", schema: "vitacore", table: "patient_allergy_statements");
        migrationBuilder.DropColumn(name: "EnteredInErrorReason", schema: "vitacore", table: "patient_allergy_statements");
    }
}
