using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261228112650_CalculationRules : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "calculation",
            schema: "transactions",
            table: "tbl_transaction",
            type: "text",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "tbl_calculation_rate",
            schema: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: false),
                name = table.Column<string>(type: "jsonb", nullable: true),
                valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                value = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: true),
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
                table.PrimaryKey("pk_tbl_calculation_rate", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_id_change",
                    column: x => x.id_change,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rate",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tbl_calculation_rate_band",
            schema: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                rate_id = table.Column<Guid>(type: "uuid", nullable: false),
                from_amount = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                value = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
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
                table.PrimaryKey("pk_tbl_calculation_rate_band", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_band_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_band_id_change",
                    column: x => x.id_change,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rate_band",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_band_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rate_band",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rate_band_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "tbl_calculation_rule",
            schema: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                transaction_type_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<Guid>(type: "uuid", nullable: false),
                employee_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                valid_from = table.Column<DateOnly>(type: "date", nullable: false),
                formula = table.Column<string>(type: "text", nullable: true),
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
                table.PrimaryKey("pk_tbl_calculation_rule", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_document_type_id",
                    column: x => x.document_type_id,
                    principalSchema: "documents",
                    principalTable: "tbl_document_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_employee_type_id",
                    column: x => x.employee_type_id,
                    principalSchema: "employees",
                    principalTable: "tbl_employee_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_id_change",
                    column: x => x.id_change,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rule",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "documents",
                    principalTable: "tbl_calculation_rule",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_product_id",
                    column: x => x.product_id,
                    principalSchema: "products",
                    principalTable: "tbl_product",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_calculation_rule_transaction_type_id",
                    column: x => x.transaction_type_id,
                    principalSchema: "transactions",
                    principalTable: "tbl_transaction_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_created_by",
            schema: "documents",
            table: "tbl_calculation_rate",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_id_change",
            schema: "documents",
            table: "tbl_calculation_rate",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_id_sup",
            schema: "documents",
            table: "tbl_calculation_rate",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_owner_id",
            schema: "documents",
            table: "tbl_calculation_rate",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_tenant_id",
            schema: "documents",
            table: "tbl_calculation_rate",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ux_calculation_rate_day",
            schema: "documents",
            table: "tbl_calculation_rate",
            columns: new[] { "owner_id", "code", "valid_from" },
            unique: true,
            filter: "active");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_band_created_by",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_band_id_change",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_band_id_sup",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_band_owner_id",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rate_band_tenant_id",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ux_calculation_rate_band_from",
            schema: "documents",
            table: "tbl_calculation_rate_band",
            columns: new[] { "rate_id", "from_amount" },
            unique: true,
            filter: "active");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_created_by",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_document_type_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_employee_type_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "employee_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_id_change",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_id_sup",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_owner_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_product_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "product_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_tenant_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_calculation_rule_transaction_type_id",
            schema: "documents",
            table: "tbl_calculation_rule",
            column: "transaction_type_id");

        migrationBuilder.CreateIndex(
            name: "ux_calculation_rule_day",
            schema: "documents",
            table: "tbl_calculation_rule",
            columns: new[] { "owner_id", "document_type_id", "product_id", "employee_type_id", "valid_from" },
            unique: true,
            filter: "active")
            .Annotation("Npgsql:NullsDistinct", false);
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "documents", "tbl_calculation_rate");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "documents", "tbl_calculation_rate_band");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "documents", "tbl_calculation_rule");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_calculation_rate",
            schema: "documents");

        migrationBuilder.DropTable(
            name: "tbl_calculation_rate_band",
            schema: "documents");

        migrationBuilder.DropTable(
            name: "tbl_calculation_rule",
            schema: "documents");

        migrationBuilder.DropColumn(
            name: "calculation",
            schema: "transactions",
            table: "tbl_transaction");
    }
}
