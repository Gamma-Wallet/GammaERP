using Gamma.Erp.Persistence.Tenancy;
using Npgsql;

namespace Gamma.Erp.Persistence.Schema;

/// <summary>What the database's catalogue holds for the code's schemas, read in a few queries.</summary>
internal sealed class LiveSchema
{
    internal sealed record Column(string Type, bool NotNull);

    internal sealed record Table(Dictionary<string, Column> Columns, bool RowSecurity, bool Policy, HashSet<string> Privileges);

    /// <summary>Schema name → whether the tenant role may use it.</summary>
    public Dictionary<string, bool> Schemas { get; } = new(StringComparer.Ordinal);

    public Dictionary<(string Schema, string Table), Table> Tables { get; } = [];

    /// <summary>Names of keys and foreign keys, per schema.</summary>
    public HashSet<(string Schema, string Name)> Constraints { get; } = [];

    /// <summary>Names of indexes, per schema.</summary>
    public HashSet<(string Schema, string Name)> Indexes { get; } = [];

    /// <summary>Sequence → whether the tenant role may use it.</summary>
    public Dictionary<(string Schema, string Name), bool> Sequences { get; } = [];

    public bool TenantRoleExists { get; private set; }

    public static async Task<LiveSchema> ReadAsync(NpgsqlConnection connection, string[] schemas, CancellationToken ct)
    {
        var live = new LiveSchema();
        var role = TenantConnectionInterceptor.TenantRole;
        live.TenantRoleExists = await ScalarAsync(connection, "SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @role)", schemas, role, ct).ConfigureAwait(false);
        var granted = live.TenantRoleExists;

        await ReadAsync(connection, granted
                ? "SELECT nspname, has_schema_privilege(@role, nspname, 'USAGE') FROM pg_namespace WHERE nspname = ANY(@schemas)"
                : "SELECT nspname, false FROM pg_namespace WHERE nspname = ANY(@schemas)",
            schemas, role, r => live.Schemas[r.GetString(0)] = r.GetBoolean(1), ct).ConfigureAwait(false);

        await ReadAsync(connection, $"""
            SELECT n.nspname, c.relname, c.relrowsecurity,
                   EXISTS (SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polname = 'tenant_isolation'),
                   {(granted ? "has_table_privilege(@role, c.oid, 'SELECT'), has_table_privilege(@role, c.oid, 'INSERT'), has_table_privilege(@role, c.oid, 'UPDATE')" : "false, false, false")}
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND n.nspname = ANY(@schemas)
            """, schemas, role, r =>
            {
                var privileges = new HashSet<string>(StringComparer.Ordinal);
                if (r.GetBoolean(4)) privileges.Add("SELECT");
                if (r.GetBoolean(5)) privileges.Add("INSERT");
                if (r.GetBoolean(6)) privileges.Add("UPDATE");
                live.Tables[(r.GetString(0), r.GetString(1))] = new Table(new Dictionary<string, Column>(StringComparer.Ordinal), r.GetBoolean(2), r.GetBoolean(3), privileges);
            }, ct).ConfigureAwait(false);

        await ReadAsync(connection, """
            SELECT n.nspname, c.relname, a.attname, format_type(a.atttypid, a.atttypmod), a.attnotnull
            FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND a.attnum > 0 AND NOT a.attisdropped AND n.nspname = ANY(@schemas)
            """, schemas, role, r =>
            {
                if (live.Tables.TryGetValue((r.GetString(0), r.GetString(1)), out var table))
                {
                    table.Columns[r.GetString(2)] = new Column(r.GetString(3), r.GetBoolean(4));
                }
            }, ct).ConfigureAwait(false);

        await ReadAsync(connection, "SELECT n.nspname, c.conname FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace WHERE n.nspname = ANY(@schemas)",
            schemas, role, r => live.Constraints.Add((r.GetString(0), r.GetString(1))), ct).ConfigureAwait(false);

        await ReadAsync(connection, "SELECT n.nspname, c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relkind IN ('i', 'I') AND n.nspname = ANY(@schemas)",
            schemas, role, r => live.Indexes.Add((r.GetString(0), r.GetString(1))), ct).ConfigureAwait(false);

        await ReadAsync(connection, $"""
            SELECT n.nspname, c.relname, {(granted ? "has_sequence_privilege(@role, c.oid, 'USAGE')" : "false")}
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relkind = 'S' AND n.nspname = ANY(@schemas)
            """, schemas, role, r => live.Sequences[(r.GetString(0), r.GetString(1))] = r.GetBoolean(2), ct).ConfigureAwait(false);

        return live;
    }

    private static async Task<bool> ScalarAsync(NpgsqlConnection connection, string sql, string[] schemas, string role, CancellationToken ct)
    {
        await using var command = Command(connection, sql, schemas, role);
        return (bool)(await command.ExecuteScalarAsync(ct).ConfigureAwait(false) ?? false);
    }

    private static async Task ReadAsync(NpgsqlConnection connection, string sql, string[] schemas, string role, Action<NpgsqlDataReader> row, CancellationToken ct)
    {
        await using var command = Command(connection, sql, schemas, role);
        await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            row(reader);
        }
    }

    private static NpgsqlCommand Command(NpgsqlConnection connection, string sql, string[] schemas, string role)
    {
        var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("schemas", schemas);
        command.Parameters.AddWithValue("role", role);
        return command;
    }
}
