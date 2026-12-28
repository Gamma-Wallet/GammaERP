using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class PastBills : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // IF EXISTS: a database made by 0.1.5-gamma has no fiscal tables yet; its schema repair (SCHEMA_REPAIR=true) adds them after the migrations.
        migrationBuilder.Sql("ALTER TABLE IF EXISTS payments.tbl_fiscal_receipt ALTER COLUMN fiscal_provider_id DROP NOT NULL;");

        migrationBuilder.AddColumn<string>(
            name: "archive_reference",
            schema: "documents",
            table: "tbl_document",
            type: "text",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ux_document_archive_reference",
            schema: "documents",
            table: "tbl_document",
            columns: new[] { "archive_reference", "company_id", "type_id" },
            unique: true,
            filter: "active AND archive_reference IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ux_document_archive_reference",
            schema: "documents",
            table: "tbl_document");

        migrationBuilder.DropColumn(
            name: "archive_reference",
            schema: "documents",
            table: "tbl_document");

        migrationBuilder.AlterColumn<Guid>(
            name: "fiscal_provider_id",
            schema: "payments",
            table: "tbl_fiscal_receipt",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
            oldClrType: typeof(Guid),
            oldType: "uuid",
            oldNullable: true);
    }
}
