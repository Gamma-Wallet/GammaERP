using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <summary>
/// The company settings Activity, Ownership % and Consolidation method get the codes the engine finds them by (ACTIVITY, OWNERSHIP_SHARE,
/// CONSOLIDATION_METHOD), so a company may rename and translate them. Databases made before carry them without a code: matched once by their
/// English name, only where the code is still empty.
/// </summary>
public partial class CompanySettingCodes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE cost_centers.tbl_cost_center_type_info SET code = 'ACTIVITY' WHERE code IS NULL AND name->>'en' = 'Activity';
            UPDATE cost_centers.tbl_cost_center_type_info SET code = 'OWNERSHIP_SHARE' WHERE code IS NULL AND name->>'en' = 'Ownership %';
            UPDATE cost_centers.tbl_cost_center_type_info SET code = 'CONSOLIDATION_METHOD' WHERE code IS NULL AND name->>'en' = 'Consolidation method';
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            UPDATE cost_centers.tbl_cost_center_type_info SET code = NULL WHERE code IN ('ACTIVITY', 'OWNERSHIP_SHARE', 'CONSOLIDATION_METHOD');
            """);
    }
}
