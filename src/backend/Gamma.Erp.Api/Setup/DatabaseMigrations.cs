using System.Globalization;
using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Schema;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Api.Setup;

/// <summary>What the database has applied and what this version of the code still needs.</summary>
public sealed record MigrationStatus(bool Enabled, bool OutOfDate, IReadOnlyList<string> Applied, IReadOnlyList<string> Missing);

/// <summary>What a run did: the backup, the migrations applied, and the schema check after them.</summary>
public sealed record MigrationRun(string? Backup, IReadOnlyList<string> Applied, bool UpToDate, IReadOnlyList<string> StillMissing, IReadOnlyList<string> Log);

/// <summary>
/// Running the database migrations a server lacks from the ERP itself (MCP <c>apply_migrations</c>), for a server that does not migrate when it starts
/// (MIGRATE_ON_START=false). Off unless the server sets MCP_MIGRATIONS=true, because a migration changes the database for every company on it.
/// A run backs the database up first (pg_dump to BACKUP_DIR, /data/backups by default) and is refused if the backup fails; then it applies the
/// missing migrations, checks the schema against the code and refreshes the statistics. While migrations are missing the ERP answers only the
/// administrator's database tools (<see cref="OutOfDate"/>). Runs on a connection of its own, with the database owner's rights, never a company's.
/// </summary>
public sealed class DatabaseMigrations(IServiceScopeFactory scopes, IConfiguration configuration)
{
    /// <summary>The server setting that allows runs from the ERP.</summary>
    public const string Setting = "MCP_MIGRATIONS";

    /// <summary>The owner's connection (ConnectionStrings__ErpOwner), given to the API only when it runs migrations from the ERP and connects with a runtime login.</summary>
    public const string OwnerConnection = "ErpOwner";

    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>Whether migrations are missing (set at start and after every run): the ERP then answers only the database tools.</summary>
    public static bool OutOfDate { get; private set; }

    /// <summary>Whether this server allows runs from the ERP.</summary>
    public bool Enabled => string.Equals(configuration[Setting], "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Notes at start whether migrations are missing.</summary>
    public async Task<IReadOnlyList<string>> CheckAtStartAsync(CancellationToken ct)
    {
        var status = await StatusAsync(ct).ConfigureAwait(false);
        return status.Missing;
    }

    /// <summary>The migrations applied and those missing.</summary>
    public async Task<MigrationStatus> StatusAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct).ConfigureAwait(false)).ToList();
        var missing = (await db.Database.GetPendingMigrationsAsync(ct).ConfigureAwait(false)).ToList();
        OutOfDate = missing.Count > 0;
        return new MigrationStatus(Enabled, OutOfDate, applied, missing);
    }

    /// <summary>Backs up, applies the missing migrations, checks the schema. <paramref name="backup"/> false: the administrator has a backup of their own.</summary>
    public async Task<MigrationRun> ApplyAsync(bool backup, CancellationToken ct)
    {
        if (!Enabled)
        {
            throw new InvalidOperationException($"This server does not run migrations from the ERP: set {Setting}=true on the server, or let it migrate when it starts (MIGRATE_ON_START=true).");
        }

        if (!await OneAtATime.WaitAsync(TimeSpan.Zero, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("The migrations are already running.");
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            // The API may run with a login that owns no table (ERP_APP_USER): a migration runs as the owner, whose connection the entrypoint hands over.
            if (configuration.GetConnectionString(OwnerConnection) is { Length: > 0 } owner)
            {
                db.Database.SetConnectionString(owner);
            }

            var missing = (await db.Database.GetPendingMigrationsAsync(ct).ConfigureAwait(false)).ToList();
            using var log = new StringWriter(CultureInfo.InvariantCulture);
            string? file = null;
            if (missing.Count == 0)
            {
                OutOfDate = false;
                return new MigrationRun(null, [], (await SchemaCheck.CheckAsync(db, ct).ConfigureAwait(false)).UpToDate, [], ["No migration is missing."]);
            }

            if (backup)
            {
                file = await SchemaCheckCommand.BackupAsync(db, configuration["BACKUP_DIR"] ?? "/data/backups", log, ct, "migrations").ConfigureAwait(false);
                if (file is null)
                {
                    throw new InvalidOperationException($"The backup failed, so nothing was changed. {log.ToString().Trim()}");
                }
            }

            db.Database.SetCommandTimeout(TimeSpan.FromMinutes(30));
            await db.Database.MigrateAsync(ct).ConfigureAwait(false);
            var report = await SchemaCheck.CheckAsync(db, ct).ConfigureAwait(false);
            SchemaHealthCheck.Remember(report);
            if (report.UpToDate)
            {
                await SchemaCheck.AnalyzeAsync(db, ct).ConfigureAwait(false);
            }

            OutOfDate = (await db.Database.GetPendingMigrationsAsync(ct).ConfigureAwait(false)).Any();
            var lines = log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            return new MigrationRun(file, missing, report.UpToDate, [.. report.Missing.Concat(report.Different).Select(i => i.ToString())], lines);
        }
        finally
        {
            OneAtATime.Release();
        }
    }
}
