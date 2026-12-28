using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261228094336_TotalSign : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "total_sign",
            schema: "transactions",
            table: "tbl_inter_document_type_transaction_type",
            type: "integer",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "total_sign",
            schema: "transactions",
            table: "tbl_inter_document_type_transaction_type");
    }
}
