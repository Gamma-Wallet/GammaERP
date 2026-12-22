using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <summary>
/// Posting side by side (2026-12-22). The model makes every row's IdChange a concurrency token (no change to the tables). The database gets the
/// unique rows posting finds or adds: one specific product per product and unit, one stock row per holder and specific product. A database that
/// already holds two such rows keeps them and gets no index for that table (a notice says which): nothing is changed or removed by the update,
/// and posting is protected there by its holds and the concurrency token all the same.
/// </summary>
public partial class PostingConcurrency : Migration
{
    private static readonly (string Name, string Table, string Columns)[] Unique =
    [
        ("ux_product_specific_unit", "tbl_inter_product_specific_unit", "product_id, unit_id"),
        ("ux_cost_center_product_stock", "tbl_inter_cost_center_product_stock", "cost_center_id, product_specific_unit_id"),
        ("ux_employee_product_stock", "tbl_inter_employee_product_stock", "employee_id, product_specific_unit_id"),
        ("ux_partner_product_stock", "tbl_inter_partner_product_stock", "partner_id, product_specific_unit_id"),
    ];

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (name, table, columns) in Unique)
        {
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM products.{table} WHERE active GROUP BY {columns} HAVING count(*) > 1) THEN
                        RAISE NOTICE 'products.{table} holds duplicate active rows ({columns}): {name} is not made.';
                    ELSE
                        CREATE UNIQUE INDEX IF NOT EXISTS {name} ON products.{table} ({columns}) WHERE active;
                    END IF;
                END $$;
                """);
        }
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (name, _, _) in Unique)
        {
            migrationBuilder.Sql($"DROP INDEX IF EXISTS products.{name};");
        }
    }
}
