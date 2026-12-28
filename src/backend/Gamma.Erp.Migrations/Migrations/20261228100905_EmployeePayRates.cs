using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261228100905_EmployeePayRates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tbl_employee_pay_rate",
            schema: "employees",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                company_id = table.Column<Guid>(type: "uuid", nullable: false),
                employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<Guid>(type: "uuid", nullable: false),
                unit_id = table.Column<Guid>(type: "uuid", nullable: false),
                rate = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                valid_from = table.Column<DateOnly>(type: "date", nullable: false),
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
                table.PrimaryKey("pk_tbl_employee_pay_rate", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_company_id",
                    column: x => x.company_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_employee_id",
                    column: x => x.employee_id,
                    principalSchema: "employees",
                    principalTable: "tbl_employee",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_id_change",
                    column: x => x.id_change,
                    principalSchema: "employees",
                    principalTable: "tbl_employee_pay_rate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "employees",
                    principalTable: "tbl_employee_pay_rate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_product_id",
                    column: x => x.product_id,
                    principalSchema: "products",
                    principalTable: "tbl_product",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_employee_pay_rate_unit_id",
                    column: x => x.unit_id,
                    principalSchema: "units",
                    principalTable: "tbl_unit",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_created_by",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_employee_id",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "employee_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_id_change",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_id_sup",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_owner_id",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_product_id",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_tenant_id",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_employee_pay_rate_unit_id",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            column: "unit_id");

        migrationBuilder.CreateIndex(
            name: "ux_employee_pay_rate_day",
            schema: "employees",
            table: "tbl_employee_pay_rate",
            columns: new[] { "company_id", "employee_id", "product_id", "unit_id", "valid_from" },
            unique: true,
            filter: "active");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "employees", "tbl_employee_pay_rate");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_employee_pay_rate",
            schema: "employees");
    }
}
