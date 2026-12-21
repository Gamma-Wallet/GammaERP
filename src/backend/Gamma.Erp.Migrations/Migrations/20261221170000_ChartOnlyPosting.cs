using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class ChartOnlyPosting : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock",
            type: "uuid",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "chart_category_id",
            schema: "documents",
            table: "tbl_document_type",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_tbl_posting_lock_chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock",
            column: "chart_category_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_chart_category_id",
            schema: "documents",
            table: "tbl_document_type",
            column: "chart_category_id");

        migrationBuilder.AddForeignKey(
            name: "fk_tbl_document_type_chart_category_id",
            schema: "documents",
            table: "tbl_document_type",
            column: "chart_category_id",
            principalSchema: "charts",
            principalTable: "tbl_chart_category",
            principalColumn: "id",
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddForeignKey(
            name: "fk_tbl_posting_lock_chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock",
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
            name: "fk_tbl_document_type_chart_category_id",
            schema: "documents",
            table: "tbl_document_type");

        migrationBuilder.DropForeignKey(
            name: "fk_tbl_posting_lock_chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock");

        migrationBuilder.DropIndex(
            name: "ix_tbl_posting_lock_chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock");

        migrationBuilder.DropIndex(
            name: "ix_tbl_document_type_chart_category_id",
            schema: "documents",
            table: "tbl_document_type");

        migrationBuilder.DropColumn(
            name: "chart_category_id",
            schema: "documents",
            table: "tbl_posting_lock");

        migrationBuilder.DropColumn(
            name: "chart_category_id",
            schema: "documents",
            table: "tbl_document_type");
    }
}
