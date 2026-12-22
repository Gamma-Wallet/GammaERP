using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class PostingGroupCharts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "group_rate",
            schema: "charts",
            table: "tbl_chart_value",
            type: "numeric(28,10)",
            precision: 28,
            scale: 10,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tbl_scenario_conf_chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf",
            column: "chart_category_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tbl_scenario_conf_chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf",
            column: "chart_category_id",
            principalSchema: "charts",
            principalTable: "tbl_chart_category",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tbl_scenario_conf_chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf");

        migrationBuilder.DropIndex(
            name: "ix_tbl_scenario_conf_chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf");

        migrationBuilder.DropColumn(
            name: "chart_category_id",
            schema: "posting",
            table: "tbl_scenario_conf");

        migrationBuilder.DropColumn(
            name: "group_rate",
            schema: "charts",
            table: "tbl_chart_value");
    }
}
