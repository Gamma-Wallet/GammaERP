using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261228103701_PayslipDetails : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "shown_on_payslip",
            schema: "employees",
            table: "tbl_employee_type_info",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "tbl_payslip_detail",
            schema: "employees",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                document_id = table.Column<Guid>(type: "uuid", nullable: false),
                employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: true),
                label = table.Column<string>(type: "text", nullable: false),
                value = table.Column<string>(type: "text", nullable: false),
                sort_order = table.Column<double>(type: "double precision", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                id_sup = table.Column<Guid>(type: "uuid", nullable: true),
                id_change = table.Column<Guid>(type: "uuid", nullable: true),
                active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_on = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tbl_payslip_detail", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_company_id",
                    column: x => x.company_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_document_id",
                    column: x => x.document_id,
                    principalSchema: "documents",
                    principalTable: "tbl_document",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_employee_id",
                    column: x => x.employee_id,
                    principalSchema: "employees",
                    principalTable: "tbl_employee",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_id_change",
                    column: x => x.id_change,
                    principalSchema: "employees",
                    principalTable: "tbl_payslip_detail",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "employees",
                    principalTable: "tbl_payslip_detail",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_payslip_detail_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_payslip_detail_document",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "document_id",
            filter: "active");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_company_id",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "company_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_created_by",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_employee_id",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "employee_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_id_change",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_id_sup",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_owner_id",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_payslip_detail_tenant_id",
            schema: "employees",
            table: "tbl_payslip_detail",
            column: "tenant_id");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "employees", "tbl_payslip_detail");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_payslip_detail",
            schema: "employees");

        migrationBuilder.DropColumn(
            name: "shown_on_payslip",
            schema: "employees",
            table: "tbl_employee_type_info");
    }
}
