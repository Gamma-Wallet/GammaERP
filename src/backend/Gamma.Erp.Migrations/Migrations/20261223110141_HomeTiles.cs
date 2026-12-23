using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class HomeTiles : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tbl_home_tile",
            schema: "platform",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "text", nullable: true),
                name = table.Column<string>(type: "jsonb", nullable: true),
                menu_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                document_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                partner_category_id = table.Column<Guid>(type: "uuid", nullable: true),
                query = table.Column<string>(type: "text", nullable: true),
                count = table.Column<string>(type: "text", nullable: true),
                icon = table.Column<string>(type: "text", nullable: true),
                sort_order = table.Column<double>(type: "double precision", nullable: false),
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
                table.PrimaryKey("pk_tbl_home_tile", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_document_category_id",
                    column: x => x.document_category_id,
                    principalSchema: "documents",
                    principalTable: "tbl_document_category",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_document_type_id",
                    column: x => x.document_type_id,
                    principalSchema: "documents",
                    principalTable: "tbl_document_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_id_change",
                    column: x => x.id_change,
                    principalSchema: "platform",
                    principalTable: "tbl_home_tile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "platform",
                    principalTable: "tbl_home_tile",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_menu_id",
                    column: x => x.menu_id,
                    principalSchema: "platform",
                    principalTable: "tbl_menu",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_home_tile_partner_category_id",
                    column: x => x.partner_category_id,
                    principalSchema: "partners",
                    principalTable: "tbl_partner_category",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_created_by",
            schema: "platform",
            table: "tbl_home_tile",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_document_category_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "document_category_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_document_type_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_id_change",
            schema: "platform",
            table: "tbl_home_tile",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_id_sup",
            schema: "platform",
            table: "tbl_home_tile",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_menu_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "menu_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_owner_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_partner_category_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "partner_category_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_home_tile_tenant_id",
            schema: "platform",
            table: "tbl_home_tile",
            column: "tenant_id");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "platform", "tbl_home_tile");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_home_tile",
            schema: "platform");
    }
}
