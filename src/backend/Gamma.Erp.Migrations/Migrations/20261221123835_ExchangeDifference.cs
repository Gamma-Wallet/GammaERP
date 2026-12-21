using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class ExchangeDifference : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "covered_amount",
            schema: "transactions",
            table: "tbl_transaction",
            type: "numeric(19,6)",
            precision: 19,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "exchange_gain_lcu",
            schema: "transactions",
            table: "tbl_transaction",
            type: "numeric(19,6)",
            precision: 19,
            scale: 6,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "exchange_loss_lcu",
            schema: "transactions",
            table: "tbl_transaction",
            type: "numeric(19,6)",
            precision: 19,
            scale: 6,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "covered_amount",
            schema: "transactions",
            table: "tbl_transaction");

        migrationBuilder.DropColumn(
            name: "exchange_gain_lcu",
            schema: "transactions",
            table: "tbl_transaction");

        migrationBuilder.DropColumn(
            name: "exchange_loss_lcu",
            schema: "transactions",
            table: "tbl_transaction");
    }
}
