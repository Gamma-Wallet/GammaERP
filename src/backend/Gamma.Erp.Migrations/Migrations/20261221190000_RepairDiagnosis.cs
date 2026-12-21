using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class RepairDiagnosis : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tbl_point_of_sale_setting_diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting",
            column: "diagnosis_product_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tbl_point_of_sale_setting_diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting",
            column: "diagnosis_product_id",
            principalSchema: "products",
            principalTable: "tbl_product",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tbl_point_of_sale_setting_diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting");

        migrationBuilder.DropIndex(
            name: "ix_tbl_point_of_sale_setting_diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting");

        migrationBuilder.DropColumn(
            name: "diagnosis_product_id",
            schema: "products",
            table: "tbl_point_of_sale_setting");
    }
}
