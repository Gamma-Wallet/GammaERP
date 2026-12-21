using System.Diagnostics;
using System.Globalization;
using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Schema;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// Compares the database with the code after an update: <c>schema-check [--repair [--backup-dir &lt;dir&gt; | --no-backup]] [--no-analyze]</c>.
/// Lists what the database lacks and exits with 1, so the container refuses to start instead of failing on the first screen that needs a missing column.
/// With <c>--repair</c> (the entrypoint passes it when SCHEMA_REPAIR=true) it first backs the database up with pg_dump, then adds only what is missing,
/// in one transaction, and checks again. A column the code may leave empty that the database requires is relaxed (DROP NOT NULL);
/// a type that differs is never changed: it is listed and the start is refused.
/// When the database is up to date it refreshes the statistics (ANALYZE).
/// </summary>
public static class SchemaCheckCommand
{
    public const string Name = "schema-check";

    /// <summary>Runs the check; the result is the process's exit code (0 up to date, 1 out of date, 2 usage or backup error).</summary>
    public static async Task<int> RunAsync(ErpDbContext db, IReadOnlyList<string> args, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        var list = args.ToList();
        string? Option(string name) => list.IndexOf($"--{name}") is var at and >= 0 && at + 1 < list.Count ? list[at + 1] : null;
        var (repair, noBackup, analyze) = (list.Contains("--repair"), list.Contains("--no-backup"), !list.Contains("--no-analyze"));

        var report = await SchemaCheck.CheckAsync(db, ct).ConfigureAwait(false);
        await WriteAsync(report, output, ct).ConfigureAwait(false);
        if ((report.Missing.Count > 0 || report.Different.Any(i => i.Kind == "nullability")) && repair)
        {
            if (!noBackup)
            {
                var folder = Option("backup-dir") ?? "/data/backups";
                var file = await BackupAsync(db, folder, output, ct).ConfigureAwait(false);
                if (file is null)
                {
                    await output.WriteLineAsync("Schema repair refused: the backup failed, so nothing was changed.", ct).ConfigureAwait(false);
                    return 2;
                }
            }

            try
            {
                var statements = await SchemaCheck.RepairAsync(db, report, ct).ConfigureAwait(false);
                await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Schema repair: {statements.Count} statements run in one transaction."), ct).ConfigureAwait(false);
            }
            catch (NpgsqlException e)
            {
                await output.WriteLineAsync($"Schema repair failed and nothing was kept: {e.Message}", ct).ConfigureAwait(false);
                return 1;
            }

            report = await SchemaCheck.CheckAsync(db, ct).ConfigureAwait(false);
            await output.WriteLineAsync("After the repair:", ct).ConfigureAwait(false);
            await WriteAsync(report, output, ct).ConfigureAwait(false);
        }

        SchemaHealthCheck.Remember(report);
        if (!report.UpToDate)
        {
            await output.WriteLineAsync(repair
                ? "The database is out of date and could not be repaired completely: the ERP does not start."
                : "The database is out of date: the ERP does not start. Bring it up to date, or start once with SCHEMA_REPAIR=true to add what is missing.", ct).ConfigureAwait(false);
            return 1;
        }

        if (analyze)
        {
            var watch = Stopwatch.StartNew();
            await SchemaCheck.AnalyzeAsync(db, ct).ConfigureAwait(false);
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Statistics refreshed (ANALYZE, {watch.Elapsed.TotalSeconds:0.0} s)."), ct).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task WriteAsync(SchemaReport report, TextWriter output, CancellationToken ct)
    {
        foreach (var (title, issues) in new[] { ("Missing in the database", report.Missing), ("Different from the code", report.Different), ("Warning, in the database only or looser", report.Extra) })
        {
            if (issues.Count == 0)
            {
                continue;
            }

            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{title} ({issues.Count}):"), ct).ConfigureAwait(false);
            foreach (var issue in issues)
            {
                await output.WriteLineAsync($"  {issue}", ct).ConfigureAwait(false);
            }
        }

        if (report.UpToDate)
        {
            await output.WriteLineAsync("Schema check: the database matches the code.", ct).ConfigureAwait(false);
        }

        await output.FlushAsync(ct).ConfigureAwait(false);
    }

    // pg_dump of the whole database before anything is added; the password goes through the environment, never the command line.
    internal static async Task<string?> BackupAsync(ErpDbContext db, string folder, TextWriter output, CancellationToken ct, string prefix = "schema-repair")
    {
        var connection = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{prefix}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.dump"));
        var start = new ProcessStartInfo("pg_dump")
        {
            ArgumentList = { "--format=custom", "--file", file, "--host", connection.Host ?? "localhost", "--port", connection.Port.ToString(CultureInfo.InvariantCulture),
                "--username", connection.Username ?? string.Empty, "--dbname", connection.Database ?? string.Empty },
            RedirectStandardError = true, UseShellExecute = false,
        };
        start.Environment["PGPASSWORD"] = connection.Password ?? string.Empty;
        try
        {
            using var process = Process.Start(start) ?? throw new InvalidOperationException("pg_dump did not start.");
            var errors = await process.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
            await process.WaitForExitAsync(ct).ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                await output.WriteLineAsync($"Backup failed (pg_dump exit {process.ExitCode}): {errors.Trim()}", ct).ConfigureAwait(false);
                return null;
            }
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            await output.WriteLineAsync($"Backup failed: pg_dump could not be run ({e.Message}).", ct).ConfigureAwait(false);
            return null;
        }

        await output.WriteLineAsync($"Backup written: {file}", ct).ConfigureAwait(false);
        return file;
    }
}
