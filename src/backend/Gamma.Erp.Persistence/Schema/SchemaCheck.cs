using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;

namespace Gamma.Erp.Persistence.Schema;

/// <summary>One thing the database and the code disagree on.</summary>
/// <param name="Kind">schema, table, column, type, nullability, key, index, foreign key, sequence, row security, policy, grant, role.</param>
/// <param name="Schema">The database schema.</param>
/// <param name="Table">The table, when the issue belongs to one.</param>
/// <param name="Name">The column, key, index, policy or sequence.</param>
/// <param name="Detail">What exactly differs.</param>
public sealed record SchemaIssue(string Kind, string Schema, string? Table, string? Name, string Detail)
{
    public override string ToString() =>
        $"{Kind}: {Schema}{(Table is null ? string.Empty : $".{Table}")}{(Name is null ? string.Empty : $".{Name}")}{(Detail.Length == 0 ? string.Empty : $" ({Detail})")}";
}

/// <summary>
/// The result of comparing the database with the code. <see cref="Missing"/>: the code needs it and the database lacks it (the repair can add it).
/// <see cref="Different"/>: it exists with another type (never changed automatically) or is required where the code may leave it empty (the repair relaxes it). <see cref="Extra"/>: in the database only (a warning).
/// </summary>
public sealed record SchemaReport(IReadOnlyList<SchemaIssue> Missing, IReadOnlyList<SchemaIssue> Different, IReadOnlyList<SchemaIssue> Extra)
{
    /// <summary>The database has everything the code needs.</summary>
    public bool UpToDate => Missing.Count == 0 && Different.Count == 0;
}

/// <summary>
/// Compares the live database with the code's model: tables, columns, types, nullability, keys, indexes, foreign keys, sequences, and the
/// tenant isolation (row-level security on, the <c>tenant_isolation</c> policy, the tenant role's grants). It reads the catalogue only.
/// <see cref="RepairAsync"/> adds what is missing, in one transaction, and never changes or drops anything.
/// </summary>
public static class SchemaCheck
{
    private const string Policy = "tenant_isolation";
    private static readonly string[] TenantPrivileges = ["SELECT", "INSERT", "UPDATE"];

    /// <summary>Compares the database the context points at with the code.</summary>
    public static async Task<SchemaReport> CheckAsync(ErpDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        var model = Relational(db);
        await using var connection = await OpenAsync(db, ct).ConfigureAwait(false);
        var live = await LiveSchema.ReadAsync(connection, model.Tables.Select(t => t.Schema ?? "public").Distinct().ToArray(), ct).ConfigureAwait(false);
        return Compare(model, live);
    }

    /// <summary>Refreshes the planner statistics of the whole database (after an update or a big import).</summary>
    public static async Task AnalyzeAsync(ErpDbContext db, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        await using var connection = await OpenAsync(db, ct).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("ANALYZE;", connection) { CommandTimeout = 0 };
        await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Adds what <paramref name="report"/> lists as missing (schemas, tables, columns, keys, indexes, foreign keys, sequences, row security, policies,
    /// grants) and lets a column the code may leave empty be empty (DROP NOT NULL: it only relaxes, no data changes), in one transaction: if any statement
    /// fails nothing is kept. A type that differs is left alone. Returns the statements run.
    /// </summary>
    public static async Task<IReadOnlyList<string>> RepairAsync(ErpDbContext db, SchemaReport report, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(report);
        var operations = Operations(db, report);
        var model = db.GetService<IDesignTimeModel>().Model;
        var sql = db.GetService<IMigrationsSqlGenerator>().Generate(operations, model).Select(c => c.CommandText).ToList();
        sql.AddRange(TenantStatements(report));
        sql.AddRange(report.Different.Where(i => i.Kind == "nullability")
            .Select(i => $"ALTER TABLE {i.Schema}.{i.Table} ALTER COLUMN \"{i.Name}\" DROP NOT NULL;"));
        if (sql.Count == 0)
        {
            return sql;
        }

        await using var connection = await OpenAsync(db, ct).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        foreach (var statement in sql)
        {
            await using var command = new NpgsqlCommand(statement, connection, transaction) { CommandTimeout = 0 };
            await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return sql;
    }

    private static IRelationalModel Relational(ErpDbContext db) => db.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    // A connection of its own, outside the context's tenant interceptor: the catalogue is read as the database owner.
    private static async Task<NpgsqlConnection> OpenAsync(ErpDbContext db, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(db.Database.GetConnectionString()
            ?? throw new InvalidOperationException("The context has no connection string."));
        await connection.OpenAsync(ct).ConfigureAwait(false);
        return connection;
    }

    private static bool IsTenantTable(ITable table) =>
        table.Columns.Any(c => c.PropertyMappings.Any(m => m.Property.Name == nameof(Row.TenantId)));

    private static SchemaReport Compare(IRelationalModel model, LiveSchema live)
    {
        var (missing, different, extra) = (new List<SchemaIssue>(), new List<SchemaIssue>(), new List<SchemaIssue>());
        var schemas = model.Tables.Select(t => t.Schema ?? "public").Distinct().Order(StringComparer.Ordinal).ToList();
        foreach (var schema in schemas.Where(s => !live.Schemas.ContainsKey(s)))
        {
            missing.Add(new SchemaIssue("schema", schema, null, null, string.Empty));
        }

        if (!live.TenantRoleExists)
        {
            missing.Add(new SchemaIssue("role", "-", null, TenantConnectionInterceptor.TenantRole, "the role tenant requests switch to"));
        }
        else
        {
            foreach (var schema in schemas.Where(s => live.Schemas.TryGetValue(s, out var usage) && !usage))
            {
                missing.Add(new SchemaIssue("grant", schema, null, null, $"USAGE on the schema for {TenantConnectionInterceptor.TenantRole}"));
            }
        }

        foreach (var table in model.Tables.OrderBy(t => t.Schema, StringComparer.Ordinal).ThenBy(t => t.Name, StringComparer.Ordinal))
        {
            var schema = table.Schema ?? "public";
            if (!live.Tables.TryGetValue((schema, table.Name), out var found))
            {
                missing.Add(new SchemaIssue("table", schema, table.Name, null, string.Empty));
                if (IsTenantTable(table))
                {
                    missing.Add(new SchemaIssue("row security", schema, table.Name, null, "new table"));
                    missing.Add(new SchemaIssue("policy", schema, table.Name, Policy, "new table"));
                    missing.Add(new SchemaIssue("grant", schema, table.Name, null, $"{string.Join(", ", TenantPrivileges)} for {TenantConnectionInterceptor.TenantRole}"));
                }

                continue;
            }

            foreach (var column in table.Columns)
            {
                if (!found.Columns.TryGetValue(column.Name, out var liveColumn))
                {
                    missing.Add(new SchemaIssue("column", schema, table.Name, column.Name, $"{column.StoreType}{(column.IsNullable ? string.Empty : " not null")}"));
                    continue;
                }

                if (!SameType(column.StoreType, liveColumn.Type))
                {
                    different.Add(new SchemaIssue("type", schema, table.Name, column.Name, $"the code has {column.StoreType}, the database {liveColumn.Type}"));
                }

                // A column the code may leave empty but the database refuses empty breaks saving; the other way round is only noted.
                if (column.IsNullable && liveColumn.NotNull)
                {
                    different.Add(new SchemaIssue("nullability", schema, table.Name, column.Name, "the code may leave it empty, the database requires it"));
                }
                else if (!column.IsNullable && !liveColumn.NotNull)
                {
                    extra.Add(new SchemaIssue("nullability", schema, table.Name, column.Name, "the code requires it, the database allows empty"));
                }
            }

            foreach (var name in found.Columns.Keys.Where(c => table.FindColumn(c) is null).Order(StringComparer.Ordinal))
            {
                extra.Add(new SchemaIssue("column", schema, table.Name, name, "in the database only"));
            }

            if (table.PrimaryKey is { } key && !live.Constraints.Contains((schema, key.Name)))
            {
                missing.Add(new SchemaIssue("key", schema, table.Name, key.Name, "primary key"));
            }

            foreach (var unique in table.UniqueConstraints.Where(u => !u.GetIsPrimaryKey() && !live.Constraints.Contains((schema, u.Name))))
            {
                missing.Add(new SchemaIssue("key", schema, table.Name, unique.Name, "unique"));
            }

            foreach (var index in table.Indexes.Where(i => !live.Indexes.Contains((schema, i.Name))))
            {
                missing.Add(new SchemaIssue("index", schema, table.Name, index.Name, string.Join(", ", index.Columns.Select(c => c.Name))));
            }

            foreach (var foreignKey in table.ForeignKeyConstraints.Where(f => !live.Constraints.Contains((schema, f.Name))))
            {
                missing.Add(new SchemaIssue("foreign key", schema, table.Name, foreignKey.Name, $"to {foreignKey.PrincipalTable.Schema}.{foreignKey.PrincipalTable.Name}"));
            }

            if (!IsTenantTable(table))
            {
                continue;
            }

            if (!found.RowSecurity)
            {
                missing.Add(new SchemaIssue("row security", schema, table.Name, null, "row-level security is off"));
            }

            if (!found.Policy)
            {
                missing.Add(new SchemaIssue("policy", schema, table.Name, Policy, string.Empty));
            }

            if (live.TenantRoleExists && TenantPrivileges.Except(found.Privileges, StringComparer.Ordinal).ToList() is { Count: > 0 } lacking)
            {
                missing.Add(new SchemaIssue("grant", schema, table.Name, null, $"{string.Join(", ", lacking)} for {TenantConnectionInterceptor.TenantRole}"));
            }
        }

        var modelTables = model.Tables.Select(t => (t.Schema ?? "public", t.Name)).ToHashSet();
        foreach (var (schema, table) in live.Tables.Keys.Where(k => !modelTables.Contains(k) && !k.Table.Contains("migrations_history", StringComparison.OrdinalIgnoreCase))
                     .Order())
        {
            extra.Add(new SchemaIssue("table", schema, table, null, "in the database only"));
        }

        foreach (var sequence in model.Sequences)
        {
            var schema = sequence.Schema ?? "public";
            if (!live.Sequences.TryGetValue((schema, sequence.Name), out _))
            {
                missing.Add(new SchemaIssue("sequence", schema, null, sequence.Name, string.Empty));
            }
        }

        if (live.TenantRoleExists)
        {
            foreach (var ((schema, name), usage) in live.Sequences.Where(s => !s.Value && schemas.Contains(s.Key.Schema)).OrderBy(s => s.Key))
            {
                missing.Add(new SchemaIssue("grant", schema, null, name, $"USAGE on the sequence for {TenantConnectionInterceptor.TenantRole}"));
            }
        }

        return new SchemaReport(missing, different, extra);
    }

    // The model writes types as EF does, the catalogue as PostgreSQL's format_type does: the same type can be spelt two ways.
    private static bool SameType(string? model, string live) => Normalise(model ?? string.Empty) == Normalise(live);

    private static string Normalise(string type)
    {
        var t = type.Trim().ToLowerInvariant().Replace(" without time zone", string.Empty, StringComparison.Ordinal);
        var (name, size) = t.IndexOf('(', StringComparison.Ordinal) is var at and >= 0 ? (t[..at].Trim(), t[at..].Replace(" ", string.Empty, StringComparison.Ordinal)) : (t, string.Empty);
        var array = name.EndsWith("[]", StringComparison.Ordinal);
        name = array ? name[..^2] : name;
        name = name switch
        {
            "varchar" => "character varying",
            "char" or "bpchar" => "character",
            "int" or "int4" => "integer",
            "int8" => "bigint",
            "int2" => "smallint",
            "bool" => "boolean",
            "float8" => "double precision",
            "float4" => "real",
            "decimal" => "numeric",
            "timestamptz" => "timestamp with time zone",
            "timetz" => "time with time zone",
            _ => name,
        };
        return string.Create(CultureInfo.InvariantCulture, $"{name}{size}{(array ? "[]" : string.Empty)}");
    }

    // The operations that add what is missing, taken from the code's own model (as the migrations would write them).
    private static List<MigrationOperation> Operations(ErpDbContext db, SchemaReport report)
    {
        var full = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, Relational(db));
        var creates = full.OfType<CreateTableOperation>().ToDictionary(c => (c.Schema ?? "public", c.Name));
        bool Missing(string kind, string schema, string? table, string? name = null) =>
            report.Missing.Any(i => i.Kind == kind && i.Schema == schema && i.Table == table && (name is null || i.Name == name));

        var schemas = report.Missing.Where(i => i.Kind == "schema").Select(i => new EnsureSchemaOperation { Name = i.Schema });
        var tables = new List<CreateTableOperation>();
        var after = new List<MigrationOperation>();
        foreach (var ((schema, name), create) in creates)
        {
            if (Missing("table", schema, name))
            {
                // Foreign keys come after every table exists, so the order of the new tables does not matter.
                after.AddRange(create.ForeignKeys.Select(f => new AddForeignKeyOperation
                {
                    Name = f.Name, Schema = f.Schema, Table = f.Table, Columns = f.Columns, PrincipalSchema = f.PrincipalSchema, PrincipalTable = f.PrincipalTable,
                    PrincipalColumns = f.PrincipalColumns, OnDelete = f.OnDelete, OnUpdate = f.OnUpdate,
                }));
                create.ForeignKeys.Clear();
                tables.Add(create);
                continue;
            }

            after.AddRange(create.Columns.Where(c => Missing("column", schema, name, c.Name)).Select(WithZeroDefault));
            if (create.PrimaryKey is { } key && Missing("key", schema, name, key.Name))
            {
                after.Add(key);
            }

            after.AddRange(create.UniqueConstraints.Where(u => Missing("key", schema, name, u.Name)));
            after.AddRange(create.ForeignKeys.Where(f => Missing("foreign key", schema, name, f.Name)));
        }

        var indexes = full.OfType<CreateIndexOperation>()
            .Where(i => Missing("table", i.Schema ?? "public", i.Table) || Missing("index", i.Schema ?? "public", i.Table, i.Name));
        // The differ writes some foreign keys inside the table, others as operations of their own (cycles between tables).
        after.AddRange(full.OfType<AddForeignKeyOperation>()
            .Where(f => Missing("table", f.Schema ?? "public", f.Table) || Missing("foreign key", f.Schema ?? "public", f.Table, f.Name)));
        var sequences = full.OfType<CreateSequenceOperation>().Where(s => Missing("sequence", s.Schema ?? "public", null, s.Name));

        // Added columns and keys first, then indexes, then the foreign keys (which may point at a column or key just added).
        return [.. schemas, .. sequences, .. tables, .. after.Where(o => o is not AddForeignKeyOperation), .. indexes, .. after.OfType<AddForeignKeyOperation>()];
    }

    // A required column added to a table that may already have rows gets the type's zero value as its default, as "dotnet ef migrations add" writes it.
    private static AddColumnOperation WithZeroDefault(AddColumnOperation column)
    {
        if (column.IsNullable || column.DefaultValue is not null || column.DefaultValueSql is not null || column.ComputedColumnSql is not null
            || column.FindAnnotation("Npgsql:ValueGenerationStrategy") is { Value: not null and not Npgsql.EntityFrameworkCore.PostgreSQL.Metadata.NpgsqlValueGenerationStrategy.None })
        {
            return column;
        }

        column.DefaultValue = column.ClrType == typeof(string) ? string.Empty
            : column.ClrType == typeof(byte[]) ? Array.Empty<byte>()
            : column.ClrType.IsValueType ? Activator.CreateInstance(column.ClrType)
            : null;
        return column;
    }

    // The tenant isolation, as the migrations set it up (RowLevelSecurity), for what is missing.
    private static IEnumerable<string> TenantStatements(SchemaReport report)
    {
        var role = TenantConnectionInterceptor.TenantRole;
        if (report.Missing.Any(i => i.Kind == "role"))
        {
            yield return RowLevelSecurity.TenantRoleSql();
        }

        foreach (var schema in report.Missing.Where(i => i.Kind is "schema" || (i.Kind == "grant" && i.Table is null && i.Name is null)).Select(i => i.Schema).Distinct())
        {
            yield return RowLevelSecurity.GrantSchemaSql(schema);
        }

        foreach (var issue in report.Missing.Where(i => i.Kind is "row security" or "policy" or "grant" && i.Table is not null))
        {
            yield return issue.Kind switch
            {
                "row security" => $"ALTER TABLE {issue.Schema}.{issue.Table} ENABLE ROW LEVEL SECURITY;",
                "policy" => RowLevelSecurity.PolicySql(issue.Schema, issue.Table!) + RowLevelSecurity.FreePolicySql(issue.Schema, issue.Table!),
                _ => $"GRANT {string.Join(", ", TenantPrivileges)} ON {issue.Schema}.{issue.Table} TO {role};",
            };
        }

        // Sequences: a missing grant, or a new table whose identity column made a new one.
        foreach (var schema in report.Missing.Where(i => (i.Kind == "grant" && i.Table is null && i.Name is not null) || i.Kind is "table" or "sequence")
                     .Select(i => i.Schema).Distinct())
        {
            yield return RowLevelSecurity.GrantSequencesSql(schema);
        }
    }
}
