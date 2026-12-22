using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gamma.Erp.Migrations.Migrations;

/// <summary>
/// Audit item 11 (2026-12-22): the API's own login no longer bypasses row-level security. The role <c>gamma_erp_free</c> and, on every table that has
/// <c>tenant_isolation</c>, the policy <c>tenant_free</c>: its members see rows without a company only while none is set on the connection. The login is
/// given the role, and its BYPASSRLS taken away, by <c>runtime-login</c> at the next start.
/// </summary>
public partial class RuntimeLoginWithoutBypass : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(RowLevelSecurity.FreeRoleSql());
        migrationBuilder.Sql($$"""
            DO $$
            DECLARE t record;
            BEGIN
              FOR t IN SELECT n.nspname AS s, c.relname AS r FROM pg_policy p JOIN pg_class c ON c.oid = p.polrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                       WHERE p.polname = 'tenant_isolation' LOOP
                EXECUTE format('DROP POLICY IF EXISTS {{RowLevelSecurity.FreePolicy}} ON %I.%I', t.s, t.r);
                EXECUTE format('CREATE POLICY {{RowLevelSecurity.FreePolicy}} ON %I.%I TO {{RowLevelSecurity.FreeRole}} '
                  || 'USING (NULLIF(current_setting(''{{TenantConnectionInterceptor.TenantSetting}}'', true), '''') IS NULL) '
                  || 'WITH CHECK (NULLIF(current_setting(''{{TenantConnectionInterceptor.TenantSetting}}'', true), '''') IS NULL)', t.s, t.r);
              END LOOP;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($$"""
            DO $$
            DECLARE t record;
            BEGIN
              FOR t IN SELECT n.nspname AS s, c.relname AS r FROM pg_policy p JOIN pg_class c ON c.oid = p.polrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                       WHERE p.polname = '{{RowLevelSecurity.FreePolicy}}' LOOP
                EXECUTE format('DROP POLICY {{RowLevelSecurity.FreePolicy}} ON %I.%I', t.s, t.r);
              END LOOP;
            END $$;
            """);
    }
}
