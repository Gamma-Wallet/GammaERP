using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class PackUpdates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tbl_pack_update",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "text", nullable: false),
                country = table.Column<string>(type: "text", nullable: false),
                added = table.Column<int>(type: "integer", nullable: false),
                changed = table.Column<int>(type: "integer", nullable: false),
                switched_off = table.Column<int>(type: "integer", nullable: false),
                left_out = table.Column<int>(type: "integer", nullable: false),
                report = table.Column<string>(type: "jsonb", nullable: true),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                id_sup = table.Column<Guid>(type: "uuid", nullable: true),
                id_change = table.Column<Guid>(type: "uuid", nullable: true),
                active = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                created_on = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tbl_pack_update", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_pack_update_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_pack_update_id_change",
                    column: x => x.id_change,
                    principalSchema: "platform",
                    principalTable: "tbl_pack_update",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_pack_update_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "platform",
                    principalTable: "tbl_pack_update",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_pack_update_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_pack_update_created_by",
            schema: "platform",
            table: "tbl_pack_update",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_pack_update_id_change",
            schema: "platform",
            table: "tbl_pack_update",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_pack_update_id_sup",
            schema: "platform",
            table: "tbl_pack_update",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_pack_update_owner_id",
            schema: "platform",
            table: "tbl_pack_update",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_pack_update_tenant_id",
            schema: "platform",
            table: "tbl_pack_update",
            column: "tenant_id");

        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "platform", "tbl_pack_update");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_pack_update",
            schema: "platform");
    }
}
