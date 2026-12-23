using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Services.Banking;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>A posted document that should have gone to the tax system and has no fiscal receipt at all.</summary>
public sealed record NotSentDocument(Guid Id, Guid? CategoryId, string? Code, DateOnly? PostingDate, string? Party, decimal Total);

/// <summary>One page of <see cref="NotSentDocument"/>.</summary>
public sealed record NotSentPage(IReadOnlyList<NotSentDocument> Rows, int Total, int Page, int PageSize);

/// <summary>
/// Not sent (audit item 16, the founder 2026-12-22). A posted document is reported once its request's database work is done; if the server stops in between
/// (a crash, a restart, a deploy) the document stays posted with no receipt, so it never shows as Not fiscalised and Send again cannot reach it. This list
/// reads the database for such documents: the ones <see cref="PlanAsync"/> would report (a type marked Fiscalise, a cash move named in the codes, a reversal
/// of a bill that has its receipt), posted since the company's connection was first set, with no receipt. Send is a person's press and takes the normal path,
/// with the document's id as easyPos's docId, so it can never make a second fiscal bill. Nothing sends by itself.
/// </summary>
public sealed partial class EasyPosFiscalisation
{
    // A document posted this recently may still be on its way (its request is talking to easyPos): it is not listed yet.
    private static readonly TimeSpan InFlight = TimeSpan.FromMinutes(2);

    /// <summary>The working company's posted documents that have no fiscal receipt, newest first.</summary>
    public async Task<NotSentPage> NotSentAsync(int page, CancellationToken ct)
    {
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false)
            ?? throw ValidationException.For("company", "Fiskalizimi belongs to a company: choose one of its nodes.");
        const int size = 50;
        page = Math.Max(1, page);
        var rows = await NotSentQueryAsync(company, ct).ConfigureAwait(false);
        if (rows is null)
        {
            return new NotSentPage([], 0, page, size);
        }

        var total = await rows.CountAsync(ct).ConfigureAwait(false);
        var list = await rows.OrderByDescending(d => d.CreatedOn).Skip((page - 1) * size).Take(size)
            .Select(d => new { d.Id, d.Code, d.PostingDate, Party = d.ToName ?? d.FromName }).ToListAsync(ct).ConfigureAwait(false);
        var ids = list.Select(d => d.Id).ToList();
        var sums = await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.DocumentId != null && ids.Contains(t.DocumentId.Value))
            .GroupBy(t => t.DocumentId!.Value).Select(g => new { Id = g.Key, Sum = g.Sum(t => t.ValueVatLcu ?? 0) }).ToDictionaryAsync(g => g.Id, g => g.Sum, ct)
            .ConfigureAwait(false);
        // The category it opens in (any of its own; the screen's address needs one).
        var categories = (await db.Set<InterDocumentCategory>().AsNoTracking().Where(l => l.Active && ids.Contains(l.ElementId))
            .Select(l => new { l.ElementId, l.CategoryId }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(l => l.ElementId).ToDictionary(g => g.Key, g => (Guid?)g.Min(l => l.CategoryId));
        return new NotSentPage([.. list.Select(d => new NotSentDocument(d.Id, categories.GetValueOrDefault(d.Id), d.Code, d.PostingDate, d.Party,
            decimal.Round(Math.Abs(sums.GetValueOrDefault(d.Id)), 2, MidpointRounding.AwayFromZero)))], total, page, size);
    }

    /// <summary>Send (a person's press): reports one listed document now, as its posting would have.</summary>
    public async Task<FiscalReceiptDto> SendNotSentAsync(Guid documentId, CancellationToken ct)
    {
        var document = await db.Set<Document>().AsNoTracking().Where(d => d.Id == documentId && d.Active && d.Posted).Select(d => new { d.CompanyId, d.Code })
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        if (document is null || !nodes.Contains(document.CompanyId))
        {
            throw ValidationException.For("documentId", "There is no such posted document.");
        }

        var existing = await db.Set<FiscalReceipt>().AsNoTracking().FirstOrDefaultAsync(r => r.Active && r.DocumentId == documentId, ct).ConfigureAwait(false);
        if (existing is not null)
        {
            // Sent meanwhile (by its own request, or another press): show what it has.
            return Dto(existing, document.Code);
        }

        var done = await ReportPostedAsync([documentId], ct).ConfigureAwait(false);
        return done.Count > 0
            ? done[0]
            : throw ValidationException.For("documentId", "This document has nothing to report: check the company's Fiskalizimi connection and the document's type.");
    }

    private async Task<IQueryable<Document>?> NotSentQueryAsync(Guid company, CancellationToken ct)
    {
        var provider = await ProviderAsync(company, ct).ConfigureAwait(false);
        if (provider is null)
        {
            return null;
        }

        // Since the connection was first set: its oldest version (history copies keep the time they were written).
        var since = await db.Set<FiscalProvider>().AsNoTracking().Where(p => p.OwnerId == company && p.Kind == Kind).MinAsync(p => (DateTimeOffset?)p.CreatedOn, ct)
            .ConfigureAwait(false) ?? provider.CreatedOn;
        var sinceDay = DateOnly.FromDateTime(since.UtcDateTime);
        var until = time.GetUtcNow() - InFlight;
        var fiscalTypes = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.Fiscalise).Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false);
        var cash = provider.Codes?["cash"];
        var cashTypes = Ids(cash?["deposit"]).Concat(Ids(cash?["withdraw"])).Distinct().ToList();
        var receipts = db.Set<FiscalReceipt>().AsNoTracking().Where(r => r.Active);
        var links = db.Set<InterDocumentDocument>().AsNoTracking().Where(l => l.Active);
        return db.Set<Document>().AsNoTracking()
            .Where(d => d.Active && d.Posted && d.ArchiveReference == null && d.CompanyId == company && d.CreatedOn >= since && d.CreatedOn < until && (d.PostingDate == null || d.PostingDate >= sinceDay))
            .Where(d => !receipts.Any(r => r.DocumentId == d.Id))
            .Where(d => d.ReversedDocumentId != null
                ? receipts.Any(r => r.DocumentId == d.ReversedDocumentId && r.Operation == "Invoice")
                : fiscalTypes.Contains(d.TypeId) || (cashTypes.Contains(d.TypeId) && !links.Any(l => l.Document2Id == d.Id)));
    }
}
