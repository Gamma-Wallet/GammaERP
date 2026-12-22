using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <summary>
/// Reads that skip history (2026-12-22). Every change keeps the old row switched off, so tables that change with each posting fill with
/// inactive rows; these partial indexes hold only the rows the reads want: the open cost layers of a product unit (read for every stock line
/// a posting makes) and the active postings of a document. No table or row changes.
/// </summary>
public partial class ActiveRowIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE INDEX IF NOT EXISTS ix_product_cost_layer_open
                ON products.tbl_product_cost_layer (product_specific_unit_id, company_id) WHERE active AND quantity_left <> 0;
            CREATE INDEX IF NOT EXISTS ix_transaction_document_active
                ON transactions.tbl_transaction (document_id) WHERE active;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX IF EXISTS products.ix_product_cost_layer_open;
            DROP INDEX IF EXISTS transactions.ix_transaction_document_active;
            """);
    }
}
