using System.Text.RegularExpressions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// The login the API runs with, kept apart from the owner of the tables (<c>runtime-login --connection-file &lt;path&gt;</c>, run by the entrypoint with
/// the owner's connection after the migrations, when the server sets ERP_APP_USER and ERP_APP_PASSWORD).
///
/// It makes the login when it is missing, sets its password, and gives it what the API needs and nothing more: to read, add, change and delete rows,
/// to use the sequences and functions, and to switch to the tenant role. It owns nothing, so it cannot change or drop a table, turn row-level security
/// off or grant rights; the tables, migrations, schema repairs and ANALYZE stay with the owner. It reads without a company (sign-in, a bank's message
/// before its company is known) through the <c>tenant_free</c> policy of <see cref="RowLevelSecurity.FreeRole"/>, only while no company is set on the
/// connection; it does not bypass row-level security (audit item 11), so a request that has a company sees that company's rows only, even after RESET ROLE.
/// Run at every start, so tables added by new migrations are granted too. The connection string for the API is written to the file, never printed.
/// </summary>
public static partial class RuntimeLoginCommand
{
    public const string Name = "runtime-login";
    public const string UserSetting = "ERP_APP_USER";
    public const string PasswordSetting = "ERP_APP_PASSWORD";

    [GeneratedRegex("^[a-z_][a-z0-9_]{0,62}$")]
    private static partial Regex RoleName();

    public static async Task<int> RunAsync(ErpDbContext db, IReadOnlyList<string> args, string? user, string? password, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        var at = args.ToList().IndexOf("--connection-file");
        var file = at >= 0 && at + 1 < args.Count ? args[at + 1] : null;
        if (file is null || string.IsNullOrEmpty(user) || string.IsNullOrEmpty(password))
        {
            await output.WriteLineAsync($"Usage: {Name} --connection-file <path>, with {UserSetting} and {PasswordSetting} set.", ct).ConfigureAwait(false);
            return 2;
        }

        if (!RoleName().IsMatch(user))
        {
            await output.WriteLineAsync($"{UserSetting}: lower-case letters, digits and _ only, starting with a letter or _.", ct).ConfigureAwait(false);
            return 2;
        }

        var owner = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        if (string.Equals(owner.Username, user, StringComparison.Ordinal))
        {
            await output.WriteLineAsync($"{UserSetting} must be a login of its own, not the owner of the tables ({owner.Username}).", ct).ConfigureAwait(false);
            return 2;
        }

        var tenantRole = TenantConnectionInterceptor.TenantRole;
        var freeRole = RowLevelSecurity.FreeRole;
        var secret = password.Replace("'", "''", StringComparison.Ordinal);
        var sql = $$"""
            DO $$
            DECLARE s text;
            BEGIN
              -- Two containers starting at once take turns here (audit item 30), so neither fails on a role the other is making.
              PERFORM pg_advisory_xact_lock(hashtext('gamma-erp-runtime-login'));
              IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{{user}}') THEN
                CREATE ROLE {{user}} LOGIN;
              END IF;
              ALTER ROLE {{user}} WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION;
              -- A login made before 2026-12-22 bypassed row-level security: take it away (changing it needs a superuser; a new login never had it).
              IF (SELECT rolbypassrls FROM pg_roles WHERE rolname = '{{user}}') THEN
                ALTER ROLE {{user}} WITH NOBYPASSRLS;
              END IF;
              EXECUTE format('GRANT CONNECT ON DATABASE %I TO {{user}}', current_database());
              GRANT {{tenantRole}} TO {{user}};
              GRANT {{freeRole}} TO {{user}};
              FOR s IN SELECT n.nspname FROM pg_namespace n
                       WHERE (n.nspowner = (SELECT oid FROM pg_roles WHERE rolname = current_user) OR n.nspname = 'public')
                         AND n.nspname NOT LIKE 'pg\_%' AND n.nspname <> 'information_schema' LOOP
                EXECUTE format('GRANT USAGE ON SCHEMA %I TO {{user}}', s);
                EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA %I TO {{user}}', s);
                EXECUTE format('GRANT USAGE, SELECT, UPDATE ON ALL SEQUENCES IN SCHEMA %I TO {{user}}', s);
                EXECUTE format('GRANT EXECUTE ON ALL FUNCTIONS IN SCHEMA %I TO {{user}}', s);
                EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO {{user}}', s);
                EXECUTE format('ALTER DEFAULT PRIVILEGES IN SCHEMA %I GRANT USAGE, SELECT, UPDATE ON SEQUENCES TO {{user}}', s);
              END LOOP;
            END $$;
            """;
        try
        {
            await db.Database.ExecuteSqlRawAsync(sql, ct).ConfigureAwait(false);
            // The password on its own, outside the block: a quoted literal (standard strings), whatever characters it holds.
            // The name is checked against RoleName and the quotes in the password are doubled, so the statement is safe as written.
            var setPassword = "ALTER ROLE " + user + " PASSWORD '" + secret + "'";
            await db.Database.ExecuteSqlRawAsync(setPassword, ct).ConfigureAwait(false);
        }
        catch (PostgresException e)
        {
            // Never the statement: it holds the password.
            await output.WriteLineAsync($"The runtime login could not be set up ({e.SqlState}: {e.MessageText}). The owner must be able to create roles; "
                + "taking BYPASSRLS away from a login made before 2026-12-22 needs a superuser owner, as the database container's own user is.", ct)
                .ConfigureAwait(false);
            return 1;
        }

        var runtime = new NpgsqlConnectionStringBuilder(owner.ConnectionString) { Username = user, Password = password };
        await File.WriteAllTextAsync(file, runtime.ConnectionString, ct).ConfigureAwait(false);
        await output.WriteLineAsync($"Runtime login {user} is ready: the API connects with it; the owner {owner.Username} keeps the tables.", ct).ConfigureAwait(false);
        return 0;
    }
}
