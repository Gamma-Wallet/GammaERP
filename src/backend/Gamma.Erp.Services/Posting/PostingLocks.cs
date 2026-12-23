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
    /// How long a posting waits for another posting of the same products or partners before it is refused as busy (nothing saved). Normally a
    /// wait lasts milliseconds; the limit only stops one posting that hangs from holding all the others. Set at start from Posting:WaitSeconds
    /// (1 to 300, default 10).
    /// </summary>
    public static TimeSpan WaitLimit { get; set; } = TimeSpan.FromSeconds(10);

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
    public static Task HoldDocumentAsync(ErpDbContext db, Guid document, CancellationToken ct) => HoldAsync(db, [Hold.Own($"document:{document}")], ct);

    /// <summary>
    /// Makes the company's hold on a product's stock the posting's own: for a place that lacks stock and is valued at the cost other places hold,
    /// which must not change meanwhile. Waits until the postings sharing it end; afterwards the other places' layers are read again. Rare: only
    /// when a place goes short. Two places going short at once may wait for each other; the database then stops one (ChangedError, nothing saved).
    /// </summary>
    public static Task HoldCompanyStockAsync(ErpDbContext db, Guid company, Guid product, CancellationToken ct) => HoldAsync(db, [Hold.Own(CompanyStock(company, product))], ct);

    /// <summary>
    /// The holds one posting takes one by one. Above it (an opening stock of thousands of products) the posting holds the whole company instead, because
    /// the database has room for a limited number of holds at once: every other posting of the company holds the company shared, so it waits its turn.
    /// </summary>
    private const int MostHolds = 1000;

    private static string CompanyPostings(Guid company) => $"company:{company}";

    // "stock~" sorts after every "stock:" key, so a posting takes its places' holds before the company's shared ones.
    private static string CompanyStock(Guid company, Guid product) => $"stock~{company}:{product}";

    private sealed record Hold(string Key, bool IsShared)
    {
        public static Hold Own(string key) => new(key, false);

        public static Hold Shared(string key) => new(key, true);
    }

    /// <summary>
    /// Holds what a posting reads and then writes, until the database transaction ends, so postings that share nothing run side by side and
    /// those that share something wait for each other instead of booking on what the other is changing. Per cost centre (the founder,
    /// 2026-12-22: a company may have a hundred bars posting at once): every product the lines move (with the ingredients of their recipes, at any
    /// depth) is held at each place the lines move it from or to (a cost centre, a staff member, a partner), and only shared for the company, so
    /// places never wait for each other; a place that runs short makes the company's hold its own (<see cref="HoldCompanyStockAsync"/>). The
    /// client's or supplier's open items are held when the document pays them. A posting with more than <see cref="MostHolds"/> holds the whole company. Taken in one fixed order, the company's shared holds last, so two
    /// postings never wait for each other for ever. Needs an open transaction.
    /// </summary>
    public static async Task HoldForPostingAsync(ErpDbContext db, Models.Documents.Document document, IEnumerable<Models.Transactions.Transaction> lines, bool paysOpenItems,
        CancellationToken ct) =>
        await HoldPostingsAsync(db, [document?.CompanyId ?? throw new ArgumentNullException(nameof(document))], [], await PostingKeysAsync(db, document, lines, paysOpenItems, ct).ConfigureAwait(false), ct)
            .ConfigureAwait(false);

    // The company's hold first, always: shared by an ordinary posting, its own for one with too many holds to take one by one.
    private static async Task HoldPostingsAsync(ErpDbContext db, IReadOnlyCollection<Guid> companies, IEnumerable<Hold> documents, List<Hold> keys, CancellationToken ct)
    {
        var whole = keys.Select(k => k.Key).Distinct(StringComparer.Ordinal).Take(MostHolds + 1).Count() > MostHolds;
        await HoldAsync(db, companies.Distinct().Select(c => whole ? Hold.Own(CompanyPostings(c)) : Hold.Shared(CompanyPostings(c))), ct).ConfigureAwait(false);
        await HoldAsync(db, whole ? documents : documents.Concat(keys), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Holds, all at once and in the one fixed order, what posting these documents together (a sheet and its journals, in one transaction) reads
    /// and writes: each document and what each posting holds. Taken one document after the other instead, two sheets sharing accounts' products
    /// or partners in another order could wait for each other; the database would then stop one. Each posting holds its own again later, which
    /// does not wait: the transaction holds it already. Needs an open transaction.
    /// </summary>
    public static async Task HoldForPostingsAsync(ErpDbContext db, IReadOnlyCollection<Guid> documents, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(documents);
        var held = documents.Select(d => Hold.Own($"document:{d}")).ToList();
        var keys = new List<Hold>();
        var rows = await db.Set<Models.Documents.Document>().AsNoTracking().Where(d => documents.Contains(d.Id)).ToListAsync(ct).ConfigureAwait(false);
        var typeIds = rows.Select(d => d.TypeId).Distinct().ToList();
        var paying = (await db.Set<DocumentType>().AsNoTracking().Where(t => typeIds.Contains(t.Id) && t.PaysOpenItems).Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var lines = (await db.Set<Models.Transactions.Transaction>().AsNoTracking().Where(t => t.DocumentId != null && documents.Contains(t.DocumentId.Value))
            .ToListAsync(ct).ConfigureAwait(false)).ToLookup(t => t.DocumentId!.Value);
        foreach (var document in rows)
        {
            keys.AddRange(await PostingKeysAsync(db, document, lines[document.Id], paying.Contains(document.TypeId), ct).ConfigureAwait(false));
        }

        await HoldPostingsAsync(db, [.. rows.Select(d => d.CompanyId)], held, keys, ct).ConfigureAwait(false);
    }

    private static async Task<List<Hold>> PostingKeysAsync(ErpDbContext db, Models.Documents.Document document, IEnumerable<Models.Transactions.Transaction> lines,
        bool paysOpenItems, CancellationToken ct)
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

        // Each product at the places its lines move it, the ingredients at the places of the lines that use them (a recipe's ingredients move where the
        // line does); the company's stock of each, shared.
        var places = lines.SelectMany(l => new[] { l.FromId ?? document.FromId, l.ToId ?? document.ToId }).Where(p => p is not null).Select(p => p!.Value).Distinct().ToList();
        var keys = products.SelectMany(p => places.Select(place => Hold.Own($"stock:{document.CompanyId}:{place}:{p}"))).ToList();
        keys.AddRange(products.Select(p => Hold.Shared(CompanyStock(document.CompanyId, p))));
        if (paysOpenItems)
        {
            keys.AddRange(new[] { document.FromId, document.ToId }.Where(p => p is not null).Select(p => Hold.Own($"open-items:{document.CompanyId}:{p}")));
        }

        return keys;
    }

    private static async Task HoldAsync(ErpDbContext db, IEnumerable<Hold> holds, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A posting hold needs an open database transaction.");
        }

        // A posting waits at most WaitLimit for another one (one that hangs must not hold every other behind it); past it the database refuses
        // with lock_not_available, which the user reads as BusyError, nothing saved. For the rest of this transaction only.
        var limit = "SET LOCAL lock_timeout = " + ((long)WaitLimit.TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        await db.Database.ExecuteSqlRawAsync(limit, ct).ConfigureAwait(false);
        // A key asked both ways is held as the posting's own.
        foreach (var hold in holds.GroupBy(h => h.Key, StringComparer.Ordinal).Select(g => g.All(h => h.IsShared) ? Hold.Shared(g.Key) : Hold.Own(g.Key))
                     .OrderBy(h => h.Key, StringComparer.Ordinal))
        {
            var key = hold.Key;
            if (hold.IsShared)
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({key}, 0))", ct).ConfigureAwait(false);
            }
            else
            {
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct).ConfigureAwait(false);
            }
        }
    }
}
