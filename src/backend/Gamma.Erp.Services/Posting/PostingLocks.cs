using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Posting;

/// <summary>
/// Closed periods (tbl_posting_lock, the company's rows): a lock with no chart closes every chart; a lock with a chart closes only that one, so a
/// chart (the group's) can stay open while the company's books are closed, or the other way round.
/// </summary>
public static class PostingLocks
{
    /// <summary>
    /// The last closed day for a document of the type: the latest lock with no chart or on a chart the document writes to. A type with its own
    /// chart writes there only; any other writes the statutory chart and the charts the company maps it to. No type: an ordinary posting.
    /// </summary>
    public static async Task<DateOnly?> ClosedUntilAsync(ErpDbContext db, Guid company, Guid? documentTypeId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var charts = await ChartsAsync(db, company, documentTypeId, ct).ConfigureAwait(false);
        return await db.Set<PostingLock>().AsNoTracking()
            .Where(l => l.OwnerId == company && l.Active && (l.ChartCategoryId == null || charts.Contains(l.ChartCategoryId.Value)))
            .Select(l => (DateOnly?)l.LockedUntil).MaxAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The last day closed on every chart (a lock with no chart), as year closing sets it.</summary>
    public static Task<DateOnly?> ClosedEverywhereUntilAsync(ErpDbContext db, Guid? company, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        return db.Set<PostingLock>().AsNoTracking().Where(l => l.OwnerId == company && l.Active && l.ChartCategoryId == null)
            .Select(l => (DateOnly?)l.LockedUntil).MaxAsync(ct);
    }

    /// <summary>The charts (chart categories) a document of the type writes to.</summary>
    public static async Task<List<Guid>> ChartsAsync(ErpDbContext db, Guid company, Guid? documentTypeId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        if (documentTypeId is { } type
            && await db.Set<DocumentType>().AsNoTracking().Where(d => d.Id == type).Select(d => d.ChartCategoryId).FirstOrDefaultAsync(ct).ConfigureAwait(false) is { } own)
        {
            return [own];
        }

        var statutory = await db.Set<ChartCategory>().AsNoTracking().Where(k => k.Active && k.IsStatutory).Select(k => k.Id).ToListAsync(ct).ConfigureAwait(false);
        var mapped = await (from m in db.Set<InterChartChart>().AsNoTracking()
                            join c in db.Set<InterChartCategory>().AsNoTracking() on m.Chart2Id equals c.ElementId
                            join k in db.Set<ChartCategory>().AsNoTracking() on c.CategoryId equals k.Id
                            where m.OwnerId == company && m.Active && c.Active && k.Active && !k.IsStatutory
                            select k.Id).Distinct().ToListAsync(ct).ConfigureAwait(false);
        return [.. statutory.Union(mapped)];
    }
}
