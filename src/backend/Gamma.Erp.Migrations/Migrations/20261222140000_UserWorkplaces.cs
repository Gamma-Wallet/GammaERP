using System;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <inheritdoc />
public partial class UserWorkplaces : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "tbl_user_workplace",
            schema: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                sign_in = table.Column<string>(type: "text", nullable: false),
                cost_center_id = table.Column<Guid>(type: "uuid", nullable: false),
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
                table.PrimaryKey("pk_tbl_user_workplace", x => x.id);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_cost_center_id",
                    column: x => x.cost_center_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_created_by",
                    column: x => x.created_by,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_id_change",
                    column: x => x.id_change,
                    principalSchema: "users",
                    principalTable: "tbl_user_workplace",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_id_sup",
                    column: x => x.id_sup,
                    principalSchema: "users",
                    principalTable: "tbl_user_workplace",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_owner_id",
                    column: x => x.owner_id,
                    principalSchema: "cost_centers",
                    principalTable: "tbl_cost_center",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_tbl_user_workplace_user_id",
                    column: x => x.user_id,
                    principalSchema: "users",
                    principalTable: "tbl_user",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_cost_center_id",
            schema: "users",
            table: "tbl_user_workplace",
            column: "cost_center_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_created_by",
            schema: "users",
            table: "tbl_user_workplace",
            column: "created_by");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_id_change",
            schema: "users",
            table: "tbl_user_workplace",
            column: "id_change");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_id_sup",
            schema: "users",
            table: "tbl_user_workplace",
            column: "id_sup");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_owner_id",
            schema: "users",
            table: "tbl_user_workplace",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_tenant_id",
            schema: "users",
            table: "tbl_user_workplace",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ix_tbl_user_workplace_user_id",
            schema: "users",
            table: "tbl_user_workplace",
            column: "user_id");

        RowLevelSecurity.EnableForTenantTable(migrationBuilder, "users", "tbl_user_workplace");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "tbl_user_workplace",
            schema: "users");
    }
}
