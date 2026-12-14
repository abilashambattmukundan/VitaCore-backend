using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Infrastructure.Persistence.Migrations;

[DbContext(typeof(VitaCoreDbContext))]
[Migration("20261215090000_ClinicalOrderResultAcknowledgements")]
public sealed class ClinicalOrderResultAcknowledgements : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "clinical_order_result_acknowledgements",
            schema: "vitacore",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                BranchId = table.Column<Guid>(type: "uuid", nullable: false),
                OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                ResultId = table.Column<Guid>(type: "uuid", nullable: false),
                AcknowledgedByIdentityId = table.Column<Guid>(type: "uuid", nullable: false),
                Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                AcknowledgedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_clinical_order_result_acknowledgements", x => x.Id);
                table.ForeignKey(
                    name: "FK_clinical_order_result_acknowledgements_organizations",
                    column: x => x.OrganizationId,
                    principalSchema: "vitacore",
                    principalTable: "organizations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_clinical_order_result_acknowledgements_branches",
                    column: x => x.BranchId,
                    principalSchema: "vitacore",
                    principalTable: "branches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_clinical_order_result_acknowledgements_orders",
                    column: x => x.OrderId,
                    principalSchema: "vitacore",
                    principalTable: "clinical_orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_clinical_order_result_acknowledgements_results",
                    column: x => x.ResultId,
                    principalSchema: "vitacore",
                    principalTable: "clinical_order_results",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_clinical_order_result_acknowledgements_identities",
                    column: x => x.AcknowledgedByIdentityId,
                    principalSchema: "vitacore",
                    principalTable: "external_identities",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_ResultId_AcknowledgedByIdentityId",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            columns: new[] { "ResultId", "AcknowledgedByIdentityId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_OrganizationId_BranchId_ResultId_AcknowledgedAtUtc",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            columns: new[] { "OrganizationId", "BranchId", "ResultId", "AcknowledgedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_AcknowledgedByIdentityId",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            column: "AcknowledgedByIdentityId");

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_BranchId",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            column: "BranchId");

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_OrderId",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            column: "OrderId");

        migrationBuilder.CreateIndex(
            name: "IX_clinical_order_result_acknowledgements_OrganizationId",
            schema: "vitacore",
            table: "clinical_order_result_acknowledgements",
            column: "OrganizationId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "clinical_order_result_acknowledgements",
            schema: "vitacore");
    }
}
