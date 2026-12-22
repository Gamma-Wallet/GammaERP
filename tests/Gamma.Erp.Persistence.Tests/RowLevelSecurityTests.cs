using AwesomeAssertions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Gamma.Erp.Persistence.Tests;

/// <summary>
/// Tenant isolation across the whole schema (audit item 28): every table with a tenant_id has row-level security, both policies and no delete for the
/// tenant role; a company never reads or changes another's rows; the free role reads without a company only while none is set.
/// </summary>
public sealed class RowLevelSecurityTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:16-alpine").Build();
    private readonly Guid _a = Guid.CreateVersion7();
    private readonly Guid _b = Guid.CreateVersion7();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        await using var context = Context(null);
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    private ErpDbContext Context(Guid? tenantId)
    {
        var tenant = new TenantContext();
        if (tenantId is { } id)
        {
            tenant.Set(id, null);
        }

        var options = PersistenceExtensions.Configure(new DbContextOptionsBuilder<ErpDbContext>(), _db.GetConnectionString())
            .AddInterceptors(new TenantConnectionInterceptor(tenant), new HistoryInterceptor(tenant, TimeProvider.System));
        return new ErpDbContext((DbContextOptions<ErpDbContext>)options.Options);
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_db.GetConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private const string TenantTables = """
        SELECT quote_ident(c.table_schema) || '.' || quote_ident(c.table_name) FROM information_schema.columns c
        JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
        WHERE c.column_name = 'tenant_id' AND c.table_schema NOT IN ('pg_catalog', 'information_schema')
        """;

    [Fact]
    public async Task Every_table_with_a_tenant_id_has_row_level_security_on()
    {
        var off = await ListAsync($"""
            SELECT x.name FROM ({TenantTables}) AS x(name)
            JOIN pg_class k ON k.oid = x.name::regclass WHERE NOT k.relrowsecurity
            """);
        (await ListAsync(TenantTables)).Should().HaveCountGreaterThan(100, "the sweep must see the schema");
        off.Should().BeEmpty();
    }

    [Theory]
    [InlineData("tenant_isolation")]
    [InlineData(RowLevelSecurity.FreePolicy)]
    public async Task Every_table_with_a_tenant_id_has_the_policy(string policy)
    {
        var missing = await ListAsync($"""
            SELECT x.name FROM ({TenantTables}) AS x(name)
            WHERE NOT EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname || '.' || p.tablename = x.name AND p.policyname = '{policy}')
            """);
        missing.Should().BeEmpty();
    }

    [Fact]
    public async Task The_tenant_role_may_delete_from_no_table()
    {
        var deletable = await ListAsync($"""
            SELECT x.name FROM ({TenantTables}) AS x(name)
            WHERE has_table_privilege('{TenantConnectionInterceptor.TenantRole}', x.name, 'DELETE')
            """);
        deletable.Should().BeEmpty("nothing is ever deleted: deleting is active = false");
    }

    private async Task<Guid> TypeOfAsync(Guid tenant, string code)
    {
        await using var context = Context(tenant);
        var type = new PartnerType { Code = code, Name = TranslatedText.English(code), IsElement = true };
        context.Add(type);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        return type.Id;
    }

    [Fact]
    public async Task A_company_reads_and_changes_only_its_own_rows()
    {
        var ct = TestContext.Current.CancellationToken;
        var mine = await TypeOfAsync(_a, "A");
        await TypeOfAsync(_b, "B");

        await using var b = Context(_b);
        (await b.Set<PartnerType>().Select(t => t.Code).ToListAsync(ct)).Should().Equal("B");
        (await b.Set<PartnerType>().IgnoreQueryFilters().AnyAsync(t => t.Id == mine, ct)).Should().BeFalse("another company's rows are not there at all");
        (await b.Database.ExecuteSqlAsync($"UPDATE partners.tbl_partner_type SET code = 'X' WHERE id = {mine}", ct)).Should().Be(0);

        await using var a = Context(_a);
        (await a.Set<PartnerType>().SingleAsync(t => t.Id == mine, ct)).Code.Should().Be("A");
    }

    [Fact]
    public async Task A_company_cannot_move_its_row_into_another()
    {
        var ct = TestContext.Current.CancellationToken;
        var own = await TypeOfAsync(_b, "B");
        await using var b = Context(_b);
        var move = () => b.Database.ExecuteSqlAsync($"UPDATE partners.tbl_partner_type SET tenant_id = {_a} WHERE id = {own}", ct);
        (await move.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("42501", "the policy's check refuses a row of another company");
    }

    [Fact]
    public async Task The_free_role_reads_every_company_only_while_none_is_set()
    {
        var ct = TestContext.Current.CancellationToken;
        await TypeOfAsync(_a, "A");
        await TypeOfAsync(_b, "B");

        // A login like the API's runtime one: a member of the free role, without BYPASSRLS.
        await using (var owner = new NpgsqlConnection(_db.GetConnectionString()))
        {
            await owner.OpenAsync(ct);
            await using var make = new NpgsqlCommand($"""
                CREATE ROLE rls_check LOGIN PASSWORD 'rls-check-only' NOBYPASSRLS;
                GRANT {RowLevelSecurity.FreeRole} TO rls_check; GRANT {TenantConnectionInterceptor.TenantRole} TO rls_check;
                GRANT USAGE ON SCHEMA partners TO rls_check; GRANT SELECT ON partners.tbl_partner_type TO rls_check;
                """, owner);
            await make.ExecuteNonQueryAsync(ct);
        }

        var login = new NpgsqlConnectionStringBuilder(_db.GetConnectionString()) { Username = "rls_check", Password = "rls-check-only" }.ConnectionString;
        await using var connection = new NpgsqlConnection(login);
        await connection.OpenAsync(ct);
        async Task<long> CountAsync(string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            return (long)(await command.ExecuteScalarAsync(ct))!;
        }

        (await CountAsync("SELECT count(*) FROM partners.tbl_partner_type")).Should().BeGreaterThanOrEqualTo(2, "no company is set: the free policy lets every row through");
        (await CountAsync($"SELECT count(*) FROM (SELECT set_config('{TenantConnectionInterceptor.TenantSetting}', '{_a}', false)) s")).Should().Be(1);
        (await CountAsync("SELECT count(*) FROM partners.tbl_partner_type")).Should().Be(1, "with a company set only its rows are seen");
    }
}
