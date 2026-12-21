using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class CamtStatements : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "kind",
            schema: "documents",
            table: "tbl_bank_statement_format",
            type: "text",
            nullable: false,
            defaultValue: "csv");

        migrationBuilder.AddColumn<decimal>(
            name: "opening_balance",
            schema: "documents",
            table: "tbl_bank_statement",
            type: "numeric(19,6)",
            precision: 19,
            scale: 6,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "kind",
            schema: "documents",
            table: "tbl_bank_statement_format");

        migrationBuilder.DropColumn(
            name: "opening_balance",
            schema: "documents",
            table: "tbl_bank_statement");
    }
}
