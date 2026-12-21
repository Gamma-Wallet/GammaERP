using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class ChartRemap : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document",
            column: "remaps_chart_category_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tbl_document_remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document",
            column: "remaps_chart_category_id",
            principalSchema: "charts",
            principalTable: "tbl_chart_category",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "fk_tbl_document_remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document");

        migrationBuilder.DropIndex(
            name: "ix_tbl_document_remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document");

        migrationBuilder.DropColumn(
            name: "remaps_chart_category_id",
            schema: "documents",
            table: "tbl_document");
    }
}
