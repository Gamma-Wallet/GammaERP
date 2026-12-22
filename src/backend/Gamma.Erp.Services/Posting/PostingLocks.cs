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

    /// <summary>
    /// Holds a document for its posting until the database transaction ends: a second posting of the same document (a double click, the screen
    /// and Claude at once) waits, then finds it posted. Needs an open transaction.
    /// </summary>
    public static Task HoldDocumentAsync(ErpDbContext db, Guid document, CancellationToken ct) => HoldAsync(db, [$"document:{document}"], ct);

    /// <summary>
    /// Holds what a posting reads and then writes, until the database transaction ends, so postings that share nothing run side by side and
    /// those that share something wait for each other instead of booking on what the other is changing: the stock and cost layers of every product
    /// the lines move in the company, with the ingredients of their recipes (at any depth), and the client's or supplier's open items when the
    /// document pays them. Taken in one fixed order, so two postings never wait for each other for ever. Needs an open transaction.
    /// </summary>
    public static async Task HoldForPostingAsync(ErpDbContext db, Models.Documents.Document document, IEnumerable<Models.Transactions.Transaction> lines, bool paysOpenItems,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(document);
        var elements = lines.Where(l => l.ElementId is not null).Select(l => l.ElementId!.Value).Distinct().ToList();
        var products = (await db.Set<Models.Products.Product>().AsNoTracking().Where(p => elements.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false))
            .ToHashSet();
        var next = products.ToList();
        while (next.Count > 0)
        {
            var components = await db.Set<Models.Products.ProductRecipe>().AsNoTracking().Where(r => r.Active && next.Contains(r.ProductId)).Select(r => r.ComponentId)
                .Distinct().ToListAsync(ct).ConfigureAwait(false);
            next = components.Where(products.Add).ToList();
        }

        var keys = products.Select(p => $"stock:{document.CompanyId}:{p}").ToList();
        if (paysOpenItems)
        {
            keys.AddRange(new[] { document.FromId, document.ToId }.Where(p => p is not null).Select(p => $"open-items:{document.CompanyId}:{p}"));
        }

        await HoldAsync(db, keys, ct).ConfigureAwait(false);
    }

    private static async Task HoldAsync(ErpDbContext db, IEnumerable<string> keys, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A posting hold needs an open database transaction.");
        }

        foreach (var key in keys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct).ConfigureAwait(false);
        }
    }
}
