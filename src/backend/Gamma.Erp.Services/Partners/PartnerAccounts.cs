using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Partners.Dto;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Partners;

/// <summary>
/// The detailed account of a client or supplier: bills, payments, which covers which, and what the closing balance is made of. What a document is comes from the
/// configuration of its type: one that holds an open item is a bill, one that pays open items a payment, one that reverses is of the part of what it reverses.
/// A type with none of these is what the other types of its category are (an advance among the payments), else it goes with the journals.
/// </summary>
public sealed class PartnerAccounts(ErpDbContext db, Visibility visibility)
{
    private const string Client = "client";
    private const string Supplier = "supplier";
    private const string Others = "other";
    private const string Bill = "bill";
    private const string Payment = "payment";
    private const string Reversal = "reversal";
    private const decimal OldRounding = 0.05m;

    /// <summary>The account of one partner; null when there is no such partner.</summary>
    public async Task<PartnerAccountDto?> AccountAsync(Guid partnerId, DateOnly from, DateOnly to, string language, CancellationToken ct)
    {
        if (await db.Set<Partner>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == partnerId, ct).ConfigureAwait(false) is not { } partner)
        {
            return null;
        }

        var nodes = (await visibility.NodesAsync(ct).ConfigureAwait(false)).ToList();
        var balances = await (from b in db.Set<PartnerBalance>().AsNoTracking()
                              join d in db.Set<Document>().AsNoTracking() on b.DocumentId equals d.Id
                              where b.PartnerId == partnerId && d.Posted && d.OwnerId != null && nodes.Contains(d.OwnerId.Value) && d.PostingDate <= to
                              select new { Document = d, Debit = b.DebitLcu ?? 0, Credit = b.CreditLcu ?? 0 }).ToListAsync(ct).ConfigureAwait(false);
        var old = await (from d in db.Set<Document>().AsNoTracking()
                         where d.Active && d.Posted && d.ArchiveReference != null && d.OwnerId != null && nodes.Contains(d.OwnerId.Value) && d.PostingDate <= to
                             && (d.FromId == partnerId || d.ToId == partnerId || db.Set<Transaction>().Any(t => t.Active && t.DocumentId == d.Id && t.ElementId == partnerId))
                         orderby d.PostingDate, d.Code
                         select d).ToListAsync(ct).ConfigureAwait(false);
        var periods = await CurrencyHistory.PeriodsAsync(db, [.. balances.Select(b => b.Document.CompanyId).Concat(old.Select(d => d.CompanyId)).Distinct()], to, ct).ConfigureAwait(false);
        decimal At(decimal amount, DateOnly? day) => CurrencyHistory.Scale(amount, CurrencyHistory.FactorOn(periods, day));

        var documents = balances.GroupBy(b => b.Document.Id).Select(g => (g.First().Document, Debit: g.Sum(b => At(b.Debit, b.Document.PostingDate)), Credit: g.Sum(b => At(b.Credit, b.Document.PostingDate))))
            .OrderBy(d => d.Document.PostingDate).ThenBy(d => d.Document.Id).ToList();
        var codes = documents.ToDictionary(d => d.Document.Id, d => d.Document);
        var types = await db.Set<DocumentType>().AsNoTracking().ToDictionaryAsync(t => t.Id, ct).ConfigureAwait(false);
        var kinds = await KindsAsync(types, ct).ConfigureAwait(false);
        var standings = (await new OpenItems(db, visibility).StandingsAsync(to, partnerId, ct).ConfigureAwait(false)).Where(s => s.Item.PartnerId == partnerId && codes.ContainsKey(s.Item.Id))
            .ToDictionary(s => s.Item.Id);
        var covers = standings.Values.SelectMany(s => s.Payments.Select(p => (Bill: s.Item, Payment: p))).ToLookup(x => x.Payment.PaymentId);
        var undone = documents.Select(d => d.Document.ReversedDocumentId).OfType<Guid>().ToHashSet();

        // What a document moved, less what it took off bills (a payment, a revaluation): signed as the balance it leaves, received being credit.
        decimal Alone(Guid id, decimal moved) => moved + covers[id].Sum(x => x.Bill.Receivable ? x.Payment.Amount : -x.Payment.Amount);

        var rows = new List<(string Part, PartnerAccountRowDto Row)>();
        var (receivedAlone, paidAlone, other) = (0m, 0m, 0m);
        foreach (var (document, debit, credit) in documents)
        {
            var (part, kind) = PlaceOf(document, credit > debit, partnerId, types, kinds, codes);
            var before = document.PostingDate < from;
            decimal? paid = null, open = null;
            string? status = null;
            var late = 0;
            IReadOnlyList<PartnerMatchDto> matches = [];
            if (standings.TryGetValue(document.Id, out var standing))
            {
                var isOpen = Math.Round(standing.Item.OpenInCurrency, 2) > 0;
                (paid, open) = (standing.Payments.Sum(p => p.Amount), standing.Item.Open);
                late = isOpen ? standing.Item.DaysOverdue : 0;
                status = isOpen ? late > 0 ? "overdue" : "open" : standing.Payments.Count == 0 && standing.Reversed != 0 ? "reversed" : "paid";
                // A payment made where the user does not see is counted, not named.
                matches = [.. standing.Payments.Select(p => new PartnerMatchDto(p.PaymentId, codes.GetValueOrDefault(p.PaymentId)?.Code, p.Date, p.Amount))];
            }
            else if (kind == Payment && !undone.Contains(document.Id))
            {
                matches = [.. covers[document.Id].Select(x => new PartnerMatchDto(x.Bill.Id, x.Bill.Code, x.Bill.Date, x.Payment.Amount))];
                var alone = Alone(document.Id, debit - credit);
                open = Math.Abs(alone);
                status = Math.Round(alone, 2) == 0 ? "matched" : matches.Count > 0 ? "partlyMatched" : "withoutInvoice";
                if (part == Client)
                {
                    receivedAlone -= alone;
                }
                else
                {
                    paidAlone += alone;
                }
            }
            else
            {
                // A reversed payment and its reversal undo each other; a reversal of a bill is already in what the bill has open.
                status = kind == Payment ? "reversed" : null;
                other += kind == Reversal && document.ReversedDocumentId is { } reversed && standings.ContainsKey(reversed) ? 0 : Alone(document.Id, debit - credit);
            }

            if (!before || status is "open" or "overdue" or "withoutInvoice" or "partlyMatched")
            {
                rows.Add((part, new PartnerAccountRowDto(document.Id, document.Code, kind, types.GetValueOrDefault(document.TypeId)?.Name.In(language), document.PostingDate, document.ExternalNumber,
                    kind == Bill ? document.DueDate : null, debit, credit, paid, open, status, late, before, matches)));
            }
        }

        var opening = documents.Where(d => d.Document.PostingDate < from).Sum(d => d.Debit - d.Credit);
        var closing = documents.Sum(d => d.Debit - d.Credit);
        var (toReceive, toPay) = (standings.Values.Where(s => s.Item.Receivable).Sum(s => s.Item.Open), standings.Values.Where(s => !s.Item.Receivable).Sum(s => s.Item.Open));
        var parts = new[] { Client, Supplier, Others }.Select(part =>
        {
            var own = rows.Where(r => r.Part == part).Select(r => r.Row).ToList();
            return new PartnerAccountPartDto(part, own.Where(r => !r.Before).Sum(r => r.Debit), own.Where(r => !r.Before).Sum(r => r.Credit), own);
        }).ToList();

        var oldRows = await OldAsync(old, from, partnerId, types, kinds, At, language, ct).ConfigureAwait(false);
        return new PartnerAccountDto(partnerId, partner.Code, partner.Name.In(language), from, to, opening, closing, parts, oldRows, new PartnerMatchingDto(toReceive, toPay, receivedAlone,
            paidAlone, other, closing - (toReceive - toPay - receivedAlone + paidAlone + other), closing));
    }

    /// <summary>The bills and payments of the system used before in the period, matched as they were there.</summary>
    private async Task<IReadOnlyList<PartnerOldRowDto>> OldAsync(List<Document> old, DateOnly from, Guid partnerId, Dictionary<Guid, DocumentType> types, Dictionary<Guid, string> kinds,
        Func<decimal, DateOnly?, decimal> at, string language, CancellationToken ct)
    {
        if (old.Count == 0)
        {
            return [];
        }

        var ids = old.Select(d => (Guid?)d.Id).ToList();
        var byId = old.ToDictionary(d => d.Id);
        var places = old.ToDictionary(d => d.Id, d => PlaceOf(d, false, partnerId, types, kinds, byId));
        var totals = (await db.Set<DocumentTotal>().AsNoTracking().Where(t => t.Active && ids.Contains(t.DocumentId)).Select(t => new { Id = t.DocumentId!.Value, Total = t.ValueVatLcu ?? 0, t.ExchangeRate })
            .ToListAsync(ct).ConfigureAwait(false)).ToLookup(t => t.Id);
        var payments = old.Where(d => places[d.Id].Kind == Payment).Select(d => (Guid?)d.Id).ToList();
        var lines = (await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.ElementId == partnerId && payments.Contains(t.DocumentId))
            .Select(t => new { Payment = t.DocumentId!.Value, Bill = t.Description, Amount = t.ValueVatLcu ?? 0, Covered = t.CoveredAmount ?? 0 }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.Payment);
        var links = await db.Set<InterDocumentDocument>().AsNoTracking().Where(l => l.Active && payments.Contains(l.Document2Id) && ids.Contains(l.Document1Id))
            .Select(l => new { Bill = l.Document1Id!.Value, Payment = l.Document2Id!.Value }).ToListAsync(ct).ConfigureAwait(false);

        // What a line took off a bill is at the bill's own rate, as the bill's total is.
        var covers = links.SelectMany(l => lines[l.Payment].Where(t => t.Bill?.In(TranslatedText.DefaultLanguage) == byId[l.Bill].ArchiveReference)
            .Select(t => (l.Bill, l.Payment, t.Amount, Covered: at(t.Covered * (totals[l.Bill].FirstOrDefault()?.ExchangeRate ?? 1), byId[l.Bill].PostingDate)))).ToList();
        var (ofBill, ofPayment) = (covers.ToLookup(c => c.Bill), covers.ToLookup(c => c.Payment));
        decimal Total(Document d) => at(totals[d.Id].Sum(t => t.Total), d.PostingDate);
        var reversals = old.Where(d => d.ReversedDocumentId is not null).ToLookup(d => d.ReversedDocumentId!.Value);
        var companies = old.Select(d => d.CompanyId).Distinct().ToList();
        var known = payments.Count > 0 || await db.Set<Document>().AnyAsync(d => d.ArchiveReference != null && companies.Contains(d.CompanyId) && db.Set<DocumentType>().Any(t => t.Id == d.TypeId && t.PaysOpenItems), ct).ConfigureAwait(false);
        return [.. old.Where(d => d.PostingDate >= from).Select(d =>
        {
            var (part, kind) = places[d.Id];
            var type = types.GetValueOrDefault(d.TypeId)?.Name.In(language);
            if (kind == Payment)
            {
                var own = lines[d.Id].ToList();
                var amount = at(own.Sum(l => l.Amount), d.PostingDate);
                var alone = amount - at(ofPayment[d.Id].Sum(c => c.Amount), d.PostingDate);
                IReadOnlyList<PartnerMatchDto> bills = [.. ofPayment[d.Id].Select(c => new PartnerMatchDto(c.Bill, byId[c.Bill].Code, byId[c.Bill].PostingDate, at(c.Amount, d.PostingDate)))];
                return new PartnerOldRowDto(d.Id, d.Code, part, kind, type, d.PostingDate, d.ExternalNumber, null, amount, null, alone,
                    Math.Round(alone, 2) == 0 ? "matched" : bills.Count > 0 ? "partlyMatched" : "withoutInvoice", bills);
            }

            var back = kind == Reversal;
            var total = back ? -Math.Abs(Total(d)) : Total(d);
            if (!known)
            {
                return new PartnerOldRowDto(d.Id, d.Code, part, kind, type, d.PostingDate, d.ExternalNumber, d.DueDate, total, null, null, null, []);
            }

            var paid = ofBill[d.Id].Sum(c => c.Covered);
            // A reversal takes off its bill what was not settled on the reversal itself.
            var taken = reversals[d.Id].Sum(r => Math.Abs(Total(r)) - Math.Abs(ofBill[r.Id].Sum(c => c.Covered)));
            var open = back && d.ReversedDocumentId is not null ? (decimal?)null : total - paid - taken;
            // A total worked out again from the lines can be a cent off the one that was paid.
            var status = open is not { } left ? null : back ? left < -OldRounding ? "open" : "paid" : left > OldRounding ? "open" : ofBill[d.Id].Any() || taken == 0 ? "paid" : "reversed";
            return new PartnerOldRowDto(d.Id, d.Code, part, kind, type, d.PostingDate, d.ExternalNumber, back ? null : d.DueDate, total, paid, open is { } o ? status == "open" ? o : 0 : null, status,
                [.. ofBill[d.Id].Select(c => new PartnerMatchDto(c.Payment, byId[c.Payment].Code, byId[c.Payment].PostingDate, c.Covered))]);
        })];
    }

    /// <summary>Which part of the account a document is of, and what it is there.</summary>
    private static (string Part, string Kind) PlaceOf(Document document, bool isCredit, Guid partner, Dictionary<Guid, DocumentType> types, Dictionary<Guid, string> kinds,
        Dictionary<Guid, Document> documents)
    {
        if (types.GetValueOrDefault(document.TypeId) is { IsReversal: true } reversal)
        {
            // Of the part of what it reverses: that document itself, else its type, with the sides the other way round.
            if (document.ReversedDocumentId is { } id && documents.TryGetValue(id, out var original) && original.Id != document.Id)
            {
                return (PlaceOf(original, !isCredit, partner, types, kinds, documents).Part, Reversal);
            }

            var turned = kinds.GetValueOrDefault(reversal.ReversedDocumentTypeId ?? Guid.Empty, Others);
            return (PartOf(turned, document.ToId == partner, document.FromId == partner, !isCredit), Reversal);
        }

        var kind = kinds.GetValueOrDefault(document.TypeId, Others);
        return (PartOf(kind, document.FromId == partner, document.ToId == partner, isCredit), kind);
    }

    /// <summary>A bill to the partner and money from them: as client; a bill from them and money to them: as supplier. A partner on neither side goes by the balance it moved.</summary>
    private static string PartOf(string kind, bool isFrom, bool isTo, bool isCredit) => kind switch
    {
        Bill => isTo || (!isFrom && !isCredit) ? Client : Supplier,
        Payment => isFrom || (!isTo && isCredit) ? Client : Supplier,
        _ => Others,
    };

    /// <summary>What the documents of each type are: a bill, a payment or neither.</summary>
    private async Task<Dictionary<Guid, string>> KindsAsync(Dictionary<Guid, DocumentType> types, CancellationToken ct)
    {
        var links = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.Active).Select(l => new { l.TypeId, l.CategoryId }).ToListAsync(ct).ConfigureAwait(false);
        var categoriesOf = links.ToLookup(l => l.TypeId, l => l.CategoryId);
        static string? Own(DocumentType type) => type.HoldsOpenItem ? Bill : type.PaysOpenItems ? Payment : null;
        // A sheet's journals (types under another) say nothing of their category: it holds journals of every kind.
        var ofCategory = links.Where(l => types.TryGetValue(l.TypeId, out var t) && t.IdSup is null && Own(t) is not null).GroupBy(l => l.CategoryId)
            .ToDictionary(g => g.Key, g => g.Select(l => Own(types[l.TypeId])!).Distinct().ToList());
        return types.Values.ToDictionary(t => t.Id, t => Own(t)
            ?? (t.IdSup is null && categoriesOf[t.Id].SelectMany(c => ofCategory.GetValueOrDefault(c) ?? []).Distinct().ToList() is [{ } only] ? only : Others));
    }
}
