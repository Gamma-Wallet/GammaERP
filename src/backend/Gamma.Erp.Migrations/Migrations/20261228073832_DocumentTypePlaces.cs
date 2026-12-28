using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class _20261228073832_DocumentTypePlaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tbl_document_type_place",
            schema: "documents",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                document_type_id = table.Column<Guid>(type: "uuid", nullable: true),
                is_to = table.Column<bool>(type: "boolean", nullable: false),
                cost_center_id = table.Column<Guid>(type: "uuid", nullable: true),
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
                table.PrimaryKey("pk_tbl_document_type_place", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_cost_center_id",
                    column: x => x.cost_center_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_document_type_id",
                    column: x => x.document_type_id,
                    principalSchema: "documents",
                    principalTable: "tbl_document_type",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_id_change",
                    column: x => x.id_change,
                    principalSchema: "documents",
                    principalTable: "tbl_document_type_place",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "documents",
                    principalTable: "tbl_document_type_place",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_document_type_place_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_cost_center_id",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "cost_center_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_created_by",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_document_type_id",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "document_type_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_id_change",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_id_sup",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_owner_id",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_document_type_place_tenant_id",
            schema: "documents",
            table: "tbl_document_type_place",
            column: "tenant_id");
        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "documents", "tbl_document_type_place");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_document_type_place",
            schema: "documents");
    }
}
