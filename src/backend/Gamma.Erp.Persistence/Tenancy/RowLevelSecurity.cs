using Microsoft.EntityFrameworkCore.Migrations;

namespace Gamma.Erp.Persistence.Tenancy;

/// <summary>Migration helpers that set up tenant isolation in PostgreSQL.</summary>
public static class RowLevelSecurity
{
    /// <summary>
    /// The role whose members read and write without a company only while none is set on the connection (<c>tenant_free</c>): the API's own login
    /// (ERP_APP_USER) for sign-in and a bank's message before its company is known. It replaces BYPASSRLS (audit item 11): a connection that has a
    /// company keeps it even after RESET ROLE, and making the login needs no superuser.
    /// </summary>
    public const string FreeRole = "gamma_erp_free";

    /// <summary>The name of the policy of <see cref="FreeRole"/>.</summary>
    public const string FreePolicy = "tenant_free";

    /// <summary>
    /// Creates the <c>gamma_erp_tenant</c> role (no login) that tenant requests switch to, and lets
    /// the connecting user switch to it. Needs a database user that may create roles.
    /// </summary>
    public static void CreateTenantRole(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.Sql(TenantRoleSql());
    }

    /// <summary>Lets the tenant role use a schema.</summary>
    public static void GrantSchema(MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql(GrantSchemaSql(schema));
    }

    /// <summary>
    /// Enables row-level security on a table with a <c>tenant_id</c> column: tenant requests can only
    /// read, add and change their own rows, never delete them (nothing is ever deleted: deleting is active = false).
    /// The table owner (migrations, setup, login) is not restricted.
    /// </summary>
    public static void EnableForTenantTable(
        MigrationBuilder migrationBuilder, string schema, string table, string privileges = "SELECT, INSERT, UPDATE")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);

        migrationBuilder.Sql($"""
            ALTER TABLE {schema}.{table} ENABLE ROW LEVEL SECURITY;
            {PolicySql(schema, table)}
            {FreePolicySql(schema, table)}
            GRANT {privileges} ON {schema}.{table} TO {TenantConnectionInterceptor.TenantRole};
            """);
    }

    /// <summary>Grants the tenant role access to a table that is shared by all tenants (no tenant_id).</summary>
    public static void GrantSharedTable(
        MigrationBuilder migrationBuilder, string schema, string table, string privileges = "SELECT")
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql($"GRANT {privileges} ON {schema}.{table} TO {TenantConnectionInterceptor.TenantRole};");
    }

    /// <summary>Lets the tenant role use the identity sequences of a schema (for bigint keys).</summary>
    public static void GrantSequences(MigrationBuilder migrationBuilder, string schema)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql(GrantSequencesSql(schema));
    }

    /// <summary>The SQL that creates the tenant role (if absent) and lets the connecting user switch to it.</summary>
    public static string TenantRoleSql() => $"""
        DO $$
        BEGIN
          IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{TenantConnectionInterceptor.TenantRole}') THEN
            CREATE ROLE {TenantConnectionInterceptor.TenantRole} NOLOGIN NOBYPASSRLS;
          END IF;
        END $$;
        GRANT {TenantConnectionInterceptor.TenantRole} TO CURRENT_USER;
        {FreeRoleSql()}
        """;

    /// <summary>The SQL that creates <see cref="FreeRole"/> (no login) when it is missing.</summary>
    public static string FreeRoleSql() => $"""
        DO $$
        BEGIN
          IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{FreeRole}') THEN
            CREATE ROLE {FreeRole} NOLOGIN NOBYPASSRLS;
          END IF;
        END $$;
        """;

    /// <summary>
    /// The SQL of the <c>tenant_free</c> policy: members of <see cref="FreeRole"/> see and write rows only while the connection has no company. With a
    /// company set, only <c>tenant_isolation</c> lets rows through. Made again when present, so it can run on any table.
    /// </summary>
    public static string FreePolicySql(string schema, string table) => $"""
        {FreeRoleSql()}
        DROP POLICY IF EXISTS {FreePolicy} ON {schema}.{table};
        CREATE POLICY {FreePolicy} ON {schema}.{table} TO {FreeRole}
          USING (NULLIF(current_setting('{TenantConnectionInterceptor.TenantSetting}', true), '') IS NULL)
          WITH CHECK (NULLIF(current_setting('{TenantConnectionInterceptor.TenantSetting}', true), '') IS NULL);
        """;

    /// <summary>The SQL that lets the tenant role use a schema.</summary>
    public static string GrantSchemaSql(string schema) => $"GRANT USAGE ON SCHEMA {schema} TO {TenantConnectionInterceptor.TenantRole};";

    /// <summary>The SQL of the <c>tenant_isolation</c> policy: a tenant reads, adds and changes only its own rows.</summary>
    public static string PolicySql(string schema, string table) => $"""
        CREATE POLICY tenant_isolation ON {schema}.{table}
          USING (tenant_id = NULLIF(current_setting('{TenantConnectionInterceptor.TenantSetting}', true), '')::uuid)
          WITH CHECK (tenant_id = NULLIF(current_setting('{TenantConnectionInterceptor.TenantSetting}', true), '')::uuid);
        """;

    /// <summary>The SQL that lets the tenant role use the identity sequences of a schema.</summary>
    public static string GrantSequencesSql(string schema) => $"GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA {schema} TO {TenantConnectionInterceptor.TenantRole};";
}
