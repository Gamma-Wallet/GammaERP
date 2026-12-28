using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Models.Units;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Fiscalisation;
using Gamma.Erp.Services.Posting;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

public sealed partial class DocumentService
{
    // ---------- Reversal: a posted document is never unposted or changed, it is corrected by a linked reversal ----------

    /// <summary>
    /// Reverses a posted document (the founder's rule): a new document of its type's reversal type, a copy with the from and to swapped on
    /// the document and on every line, linked to it (created from it, each line pointing at its original line), posted through its own
    /// configuration — all or nothing. With <paramref name="quantities"/> (line id → quantity) only those lines and quantities, where the type
    /// allows partial reversal; never more than is left after earlier reversals.
    /// </summary>
    public Task<DocumentDto> ReverseAsync(Guid id, IReadOnlyDictionary<Guid, decimal>? quantities, DateOnly postingDate, CancellationToken ct) =>
        ReverseAsync(id, quantities, null, postingDate, ct);

    /// <summary>The reversal, naming per line of a partial reversal which of its serial numbers come back.</summary>
    public async Task<DocumentDto> ReverseAsync(Guid id, IReadOnlyDictionary<Guid, decimal>? quantities, IReadOnlyDictionary<Guid, IReadOnlyList<string>>? serials, DateOnly postingDate, CancellationToken ct)
    {
        // The original is held before what is left of it is counted: two reversals of the same document at once (two people, the screen and
        // Claude) take turns, and the second counts what the first reversed, so together they never reverse more than was posted.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        await PostingLocks.HoldDocumentAsync(db, id, ct).ConfigureAwait(false);
        await CheckLatestRunAsync(id, ct).ConfigureAwait(false);
        if (_mode.ReversalUnder is null && await db.Set<Document>().AsNoTracking().AnyAsync(d => d.IdSup == id, ct).ConfigureAwait(false))
        {
            var sheet = await ReverseSheetAsync(id, postingDate, ct).ConfigureAwait(false);
            if (transaction is not null)
            {
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }

            return sheet;
        }

        var original = await WritableAsync(id, ct).ConfigureAwait(false);
        NotArchived(original);
        if (!original.Posted)
        {
            throw ValidationException.For("posted", $"{ErrorCodes.ReversalError}: only a posted document is reversed; an unposted one is changed.");
        }

        var type = await db.Set<DocumentType>().AsNoTracking().FirstAsync(t => t.Id == original.TypeId, ct).ConfigureAwait(false);
        // The reversal type that reverses this type (one at most: the database's unique index).
        if (await db.Set<DocumentType>().AsNoTracking().Where(t => t.ReversedDocumentTypeId == type.Id && t.Active && t.IsReversal).Select(t => (Guid?)t.Id)
                .FirstOrDefaultAsync(ct).ConfigureAwait(false) is not { } reversalType)
        {
            throw ValidationException.For("typeId", $"{ErrorCodes.NotConfiguredError}: no reversal type reverses this document type; set one first.");
        }

        if (quantities is not null && !type.AllowsPartialReversal)
        {
            throw ValidationException.For("quantities", $"{ErrorCodes.ReversalError}: documents of this type are only reversed whole.");
        }

        var lines = (await db.Set<Transaction>().AsNoTracking().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false)).OrderBy(Line).ToList();
        var reversed = await ReversedQuantitiesAsync(lines, ct).ConfigureAwait(false);
        if (quantities?.Keys.Except(lines.Select(l => l.Id)).Any() == true)
        {
            throw ValidationException.For("quantities", $"{ErrorCodes.ReversalError}: a line to reverse is not a line of the document.");
        }

        var copies = new List<TransactionDto>();
        var errors = new Dictionary<string, string>();
        var lineIds = lines.Select(l => l.Id).ToList();
        var numbers = (await db.Set<TransactionSerial>().AsNoTracking().Where(s => lineIds.Contains(s.TransactionId)).OrderBy(s => s.Id).ToListAsync(ct).ConfigureAwait(false)).ToLookup(s => s.TransactionId);
        var back = await (from c in db.Set<Transaction>().AsNoTracking() join s in db.Set<TransactionSerial>().AsNoTracking() on c.Id equals s.TransactionId
                          where c.IdSup != null && lineIds.Contains(c.IdSup.Value) && c.Posted select new { Line = c.IdSup!.Value, s.Serial }).ToListAsync(ct).ConfigureAwait(false);
        foreach (var line in lines)
        {
            var left = (line.Quantity ?? 0) - reversed.GetValueOrDefault(line.Id);
            // A line not named takes what is left of it, as the dialog shows it; 0 leaves the line out.
            var take = quantities is not null && quantities.TryGetValue(line.Id, out var typed) ? typed : left;
            if (take <= 0)
            {
                continue;
            }

            if (take > left)
            {
                errors[$"quantities.{line.Id}"] = $"{ErrorCodes.ReversalError}: line {line.Code} has {left.ToString("0.###", CultureInfo.InvariantCulture)} left to reverse.";
                continue;
            }

            // The serial numbers that come back: all that are left, or those named when only some of the line is reversed.
            var open = numbers[line.Id].Where(s => back.All(b => b.Line != line.Id || b.Serial != s.Serial)).ToList();
            var named = serials?.GetValueOrDefault(line.Id);
            var comingBack = named is null ? open : [.. open.Where(s => named.Contains(s.Serial))];
            if (open.Count > 0 && comingBack.Count != take)
            {
                errors[$"serials.{line.Id}"] = $"{ErrorCodes.ReversalError}: line {line.Code} reverses {take.ToString("0.###", CultureInfo.InvariantCulture)}: name that many of its serial numbers.";
                continue;
            }

            var share = line.Quantity is > 0 ? take / line.Quantity.Value : 1;
            copies.Add(new TransactionDto
            {
                Serials = [.. comingBack.Select(s => new TransactionSerialDto(s.Serial, s.PartNumber))],
                IdSup = line.Id, TypeId = line.TypeId, TypeConfId = line.TypeConfId, Name = line.Name.Values, ElementId = line.ElementId, ElementName = line.ElementName,
                ReferenceNumber = line.ReferenceNumber, ReferenceDocumentTypeId = line.ReferenceDocumentTypeId, Lot = line.Lot, LotExpiryDate = line.LotExpiryDate,
                ElementTypeId = line.ElementTypeId, UnitId = line.UnitId, UnitName = line.UnitName, Price = line.Price, Discount = line.Discount, Quantity = take,
                VatGroupId = line.VatGroupId, CurrencyId = line.CurrencyId, ExchangeRate = line.ExchangeRate,
                FromId = line.ToId, FromName = line.ToName, ToId = line.FromId, ToName = line.FromName, Debit = line.Credit * share, Credit = line.Debit * share,
                CoveredAmount = line.CoveredAmount * share, ExchangeGainLcu = Share(line.ExchangeGainLcu, share), ExchangeLossLcu = Share(line.ExchangeLossLcu, share),
            });
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        if (copies.Count == 0)
        {
            throw ValidationException.For("quantities", $"{ErrorCodes.ReversalError}: nothing is left to reverse.");
        }

        // easyPos takes back a whole bill only (the founder, 2026-12-23); what an earlier partial reversal left is still reversed, all of it.
        var taken = copies.ToDictionary(c => c.IdSup!.Value, c => c.Quantity ?? 0);
        if (lines.Any(l => (l.Quantity ?? 0) - reversed.GetValueOrDefault(l.Id) > taken.GetValueOrDefault(l.Id)) && await ReversedWholeAsync(id, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("quantities", $"{ErrorCodes.ReversalError}: a bill sent to easyPos is reversed in full; make a new bill for what the customer keeps.");
        }

        var categories = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.TypeId == reversalType).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        DocumentDto reversal;
        using (Within(_mode with { Reversing = original }))
        {
            reversal = await SaveAsync(new DocumentDto
            {
                TypeId = reversalType, IdSup = _mode.ReversalUnder, CategoryIds = categories, DocumentDate = postingDate, PostingDate = postingDate,
                FromId = original.ToId, FromName = original.ToName, ToId = original.FromId, ToName = original.FromName, CreatedFromIds = [original.Id], Transactions = copies,
            }, ct).ConfigureAwait(false);
        }

        await CancelRunAsync(id, ct).ConfigureAwait(false);
        if (_mode.ReversalUnder is not null)
        {
            return reversal;
        }

        reversal = await PostAsync(reversal.Id!.Value, ct).ConfigureAwait(false);
        // The company's draft of this sale follows it: what is left of the sale, or nothing.
        var done = await ReversedQuantitiesAsync(lines, ct).ConfigureAwait(false);
        foreach (var line in lines)
        {
            line.Quantity = (line.Quantity ?? 0) - done.GetValueOrDefault(line.Id);
        }

        await new GroupPurchaseService(db, request, clock).AfterReversalAsync(original, [.. lines.Where(l => l.Quantity > 0)], ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        return reversal;
    }

    /// <summary>Whether the document is a bill reported through easyPos (also by a connection switched off since), which takes back whole bills only.</summary>
    private Task<bool> ReversedWholeAsync(Guid id, CancellationToken ct) =>
        (from r in db.Set<FiscalReceipt>().AsNoTracking().IgnoreQueryFilters()
         join p in db.Set<FiscalProvider>().AsNoTracking() on r.FiscalProviderId equals p.Id
         where r.Active && r.DocumentId == id && r.Operation == "Invoice" && p.Kind == EasyPosFiscalisation.Kind
         select r.Id).AnyAsync(ct);

    /// <summary>
    /// What is left to reverse of each line of a posted document the user sees: its quantity, the serial numbers not yet back, and whether it can only be
    /// reversed all at once.
    /// </summary>
    public async Task<IReadOnlyList<ReversibleLineDto>> ReversibleAsync(Guid id, CancellationToken ct)
    {
        if (await Entities.ElementAsync(id, ct).ConfigureAwait(false) is null)
        {
            return [];
        }

        var lines = await db.Set<Transaction>().AsNoTracking().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false);
        var reversed = await ReversedQuantitiesAsync(lines, ct).ConfigureAwait(false);
        var lineIds = lines.Select(l => l.Id).ToList();
        var numbers = (await db.Set<TransactionSerial>().AsNoTracking().Where(s => lineIds.Contains(s.TransactionId)).OrderBy(s => s.Id).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(s => s.TransactionId);
        var back = (await (from c in db.Set<Transaction>().AsNoTracking() join s in db.Set<TransactionSerial>().AsNoTracking() on c.Id equals s.TransactionId
                           where c.IdSup != null && lineIds.Contains(c.IdSup.Value) && c.Posted select new { Line = c.IdSup!.Value, s.Serial }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(b => b.Line, b => b.Serial);
        var whole = await ReversedWholeAsync(id, ct).ConfigureAwait(false);
        return [.. lines.Select(l => new ReversibleLineDto(l.Id, (l.Quantity ?? 0) - reversed.GetValueOrDefault(l.Id),
            [.. numbers[l.Id].Select(s => s.Serial).Where(s => !back[l.Id].Contains(s))], whole))];
    }

    /// <summary>The documents linked to an opportunity, those the user sees (the opportunity's own visibility is checked by the caller).</summary>
    public async Task<IReadOnlyList<OpportunityDocumentDto>> OpportunityDocumentsAsync(Guid opportunityId, string language, CancellationToken ct)
    {
        var rows = await db.Set<Document>().AsNoTracking().Where(d => d.Active && d.OpportunityId == opportunityId).OrderBy(d => d.DocumentDate).ThenBy(d => d.Code)
            .ToListAsync(ct).ConfigureAwait(false);
        var typeIds = rows.Select(d => d.TypeId).Distinct().ToList();
        var types = await db.Set<DocumentType>().AsNoTracking().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name.In(language), ct).ConfigureAwait(false);
        var seen = new List<OpportunityDocumentDto>();
        foreach (var row in rows)
        {
            if (await Entities.ElementAsync(row.Id, ct).ConfigureAwait(false) is { } element)
            {
                seen.Add(new OpportunityDocumentDto(row.Id, row.Code, types.GetValueOrDefault(row.TypeId), row.DocumentDate, row.Posted,
                    element.CategoryIds.Select(c => (Guid?)c).FirstOrDefault()));
            }
        }

        return seen;
    }

    /// <summary>How much of each line posted reversals have taken back, by the line's id.</summary>
    private async Task<Dictionary<Guid, decimal>> ReversedQuantitiesAsync(IReadOnlyList<Transaction> lines, CancellationToken ct)
    {
        var lineIds = lines.Select(l => (Guid?)l.Id).ToList();
        return (await (from t in db.Set<Transaction>().AsNoTracking() join d in db.Set<Document>().AsNoTracking() on t.DocumentId equals d.Id
                       where lineIds.Contains(t.IdSup) && d.Posted select new { t.IdSup, t.Quantity }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(t => t.IdSup!.Value).ToDictionary(g => g.Key, g => g.Sum(t => t.Quantity ?? 0));
    }
}
