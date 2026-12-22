using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Posting;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Posting;

/// <summary>
/// The chart a posting group line writes (<see cref="ScenarioConf.ChartCategoryId"/>), settled when the line is saved (screen, Excel import, Claude):
/// empty stands for the company's statutory chart. A line with a fixed account writes that account's chart: given or not, the chart is the account's,
/// and the company's statutory chart is kept as empty. A line taking its account from the document writes the statutory chart only. A chart the
/// company fills through its account mapping is never written directly (it would hold the entries twice). Only the company's charts and its group's.
/// </summary>
public static class PostingGroupCharts
{
    /// <summary>The company's group: the root of its tree (the corporate) when that is not the company itself.</summary>
    public static async Task<Guid?> GroupOfAsync(ErpDbContext db, Guid company, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var parents = await db.Set<CostCenter>().AsNoTracking().ToDictionaryAsync(c => c.Id, c => c.IdSup, ct).ConfigureAwait(false);
        var root = company;
        for (var steps = 0; parents.TryGetValue(root, out var parent) && parent is { } p && steps < 1000; steps++)
        {
            root = p;
        }

        return root == company ? null : root;
    }

    /// <summary>Settles the line's chart in place, or adds why not to <paramref name="errors"/> under <paramref name="key"/>.</summary>
    public static async Task SettleAsync(ErpDbContext db, Guid company, ScenarioConf line, Dictionary<string, string> errors, string key, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(errors);
        var group = await GroupOfAsync(db, company, ct).ConfigureAwait(false);
        var owners = group is { } g ? new[] { company, g } : [company];
        var charts = await db.Set<ChartCategory>().AsNoTracking().Where(k => k.Active && k.OwnerId != null && owners.Contains(k.OwnerId.Value))
            .Select(k => new { k.Id, k.Code, k.IsStatutory, k.OwnerId }).ToListAsync(ct).ConfigureAwait(false);
        if (line.ChartCategoryId is { } named && charts.All(c => c.Id != named))
        {
            errors[key] = $"{ErrorCodes.NotConfiguredError}: the chart is neither the company's nor its group's.";
            return;
        }

        if (line.ChartId is { } account)
        {
            var ofAccount = await db.Set<InterChartCategory>().AsNoTracking().Where(c => c.Active && c.ElementId == account).Select(c => c.CategoryId).ToListAsync(ct).ConfigureAwait(false);
            var candidates = charts.Where(c => ofAccount.Contains(c.Id)).ToList();
            if (line.ChartCategoryId is { } chosen && candidates.All(c => c.Id != chosen))
            {
                errors[key] = $"{ErrorCodes.NotConfiguredError}: the account is not of the chosen chart.";
                return;
            }

            line.ChartCategoryId ??= candidates.Count == 1 ? candidates[0].Id : candidates.FirstOrDefault(c => c.OwnerId == company && c.IsStatutory)?.Id;
        }

        var chart = charts.FirstOrDefault(c => c.Id == line.ChartCategoryId);
        if (chart is null || (chart.OwnerId == company && chart.IsStatutory))
        {
            line.ChartCategoryId = null;
            return;
        }

        if (line.ChartId is null)
        {
            errors[key] = $"{ErrorCodes.NotConfiguredError}: a line taking its account from the document writes the company's statutory chart only; leave the chart empty.";
            return;
        }

        var mapped = await (from m in db.Set<InterChartChart>().AsNoTracking()
                            join c in db.Set<InterChartCategory>().AsNoTracking() on m.Chart2Id equals c.ElementId
                            where m.OwnerId == company && m.Active && m.Chart1Id != null && c.Active && c.CategoryId == chart.Id
                            select m.Id).AnyAsync(ct).ConfigureAwait(false);
        if (mapped)
        {
            errors[key] = $"{ErrorCodes.MappingError}: the company fills the chart {chart.Code} through its account mapping, so a posting group line cannot write it directly.";
        }
    }
}
