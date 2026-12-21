using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Schema;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// /health reports whether the database matches the code: "Schema out of date: …" lists what is missing or different. The result is kept for a minute,
/// so a health probe every few seconds does not read the catalogue each time.
/// </summary>
public sealed class SchemaHealthCheck(IServiceScopeFactory scopes) : IHealthCheck
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(1);
    private static (SchemaReport Report, DateTime At)? last;

    /// <summary>The last result (from the start-up check or a probe), or null.</summary>
    public static SchemaReport? Last => last?.Report;

    /// <summary>Keeps a result just computed (the start-up check, a repair).</summary>
    public static void Remember(SchemaReport report) => last = (report, DateTime.UtcNow);

    /// <summary>The database's state now (or within the last minute).</summary>
    public async Task<SchemaReport> CurrentAsync(CancellationToken ct)
    {
        if (last is { } kept && DateTime.UtcNow - kept.At < Keep)
        {
            return kept.Report;
        }

        await using var scope = scopes.CreateAsyncScope();
        var report = await SchemaCheck.CheckAsync(scope.ServiceProvider.GetRequiredService<ErpDbContext>(), ct).ConfigureAwait(false);
        Remember(report);
        return report;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            var report = await CurrentAsync(cancellationToken).ConfigureAwait(false);
            return report.UpToDate
                ? HealthCheckResult.Healthy(report.Extra.Count == 0 ? "Schema up to date." : $"Schema up to date ({report.Extra.Count} warnings).")
                : HealthCheckResult.Unhealthy($"Schema out of date: {string.Join("; ", report.Missing.Concat(report.Different).Take(20))}"
                    + (report.Missing.Count + report.Different.Count > 20 ? $"; and {report.Missing.Count + report.Different.Count - 20} more" : string.Empty));
        }
        catch (Npgsql.NpgsqlException e)
        {
            return HealthCheckResult.Unhealthy($"Database unreachable: {e.Message}");
        }
    }
}
