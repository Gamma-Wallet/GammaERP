using System.Globalization;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>
/// A posted invoice not yet covered: Receivable when the client owes it, otherwise it is owed to the supplier. <c>Total</c> and <c>Open</c> are in the
/// company's currency (<c>Open</c> is what the invoice still carries there, revaluations and exchange differences included); <c>CurrencyId</c>,
/// <c>TotalInCurrency</c> and <c>OpenInCurrency</c> are in the invoice's own currency (the company's when it is written in it).
/// </summary>
public sealed record OpenItemDto(Guid Id, string? Code, DateOnly? Date, DateOnly? DueDate, Guid PartnerId, string? Partner, bool Receivable, decimal Total, decimal Open, int DaysOverdue,
    Guid? CurrencyId = null, decimal TotalInCurrency = 0, decimal OpenInCurrency = 0, string? CurrencyCode = null);

/// <summary>What a payment took off an invoice, in the company's currency.</summary>
public sealed record BillPaymentDto(Guid PaymentId, DateOnly? Date, decimal Amount);

/// <summary>An invoice, open or not, with the payments that cover it and what its reversals took back.</summary>
public sealed record BillStandingDto(OpenItemDto Item, IReadOnlyList<BillPaymentDto> Payments, decimal Reversed);

/// <summary>What one partner has open, by how late it is.</summary>
public sealed record AgeingRowDto(Guid PartnerId, string? Partner, bool Receivable, decimal NotDue, decimal Days30, decimal Days60, decimal Days90, decimal Over90, decimal Total);

/// <summary>
/// Which invoices are open, and payments closing them (the founder, 2026-11-02): a payment line names the internal code of the document it pays, by hand, and must cover all that
/// is open on it. Nothing is matched automatically, nothing closes in part. A payment line naming no document stays credit from the payer.
/// An invoice in another currency is open in its own currency (the founder's approval of the open-gaps plan, 2026-12-21): a payment covers it when what it pays
/// in that currency (its lines in another currency at the payment day's rate) equals what is open there, and the company-currency difference between what the
/// invoice still carries and what the payment brings is the exchange gain or loss, written on the payment line for its scenario to post.
/// </summary>
public sealed class OpenItems(ErpDbContext db, Visibility visibility)
{
    /// <summary>The invoices open on a day, of one partner or all.</summary>
    public async Task<IReadOnlyList<OpenItemDto>> ListAsync(DateOnly asOf, Guid? partnerId, CancellationToken ct) =>
        [.. (await StandingsAsync(asOf, partnerId, ct).ConfigureAwait(false)).Select(b => b.Item).Where(i => Math.Round(i.OpenInCurrency, 2) > 0).OrderBy(i => i.PartnerId).ThenBy(i => i.DueDate)];

    /// <summary>Every invoice up to a day, of one partner or all, covered ones too: what is open on it that day and which payments cover it.</summary>
    public async Task<IReadOnlyList<BillStandingDto>> StandingsAsync(DateOnly asOf, Guid? partnerId, CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        var holding = db.Set<DocumentType>().Where(t => t.HoldsOpenItem).Select(t => t.Id);
        var documents = await db.Set<Document>().AsNoTracking().Where(d => d.Active && d.Posted && d.ArchiveReference == null && holding.Contains(d.TypeId) && companies.Contains(d.CompanyId) && d.PostingDate <= asOf
            && (partnerId == null || d.FromId == partnerId || d.ToId == partnerId)).ToListAsync(ct).ConfigureAwait(false);
        var ids = documents.Select(d => d.Id).ToList();
        var sides = documents.SelectMany(d => new[] { d.FromId, d.ToId }).OfType<Guid>().Distinct().ToList();
        var partners = (await db.Set<Partner>().AsNoTracking().Where(p => sides.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var bases = await BaseCurrenciesAsync(companies, ct).ConfigureAwait(false);
        var codes = await db.Set<Models.Currencies.Currency>().AsNoTracking().Where(c => c.OwnerId != null && companies.Contains(c.OwnerId.Value))
            .ToDictionaryAsync(c => c.Id, c => c.Code, ct).ConfigureAwait(false);
        var totals = (await db.Set<DocumentTotal>().AsNoTracking().Where(t => t.Active && t.DocumentId != null && ids.Contains(t.DocumentId.Value))
            .Select(t => new { Id = t.DocumentId!.Value, t.CurrencyId, ValueVat = t.ValueVat ?? 0, Lcu = t.ValueVatLcu ?? 0 }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(t => t.Id);
        var payments = await (from l in db.Set<InterDocumentDocument>().AsNoTracking()
                              join b in db.Set<Document>().AsNoTracking() on l.Document1Id equals b.Id
                              join p in db.Set<Document>().AsNoTracking() on l.Document2Id equals p.Id
                              join t in db.Set<Transaction>().AsNoTracking() on p.Id equals t.DocumentId
                              where l.Active && t.Active && p.Active && p.Posted && p.PostingDate <= asOf && ids.Contains(b.Id) && t.ReferenceNumber == b.Code
                              select new
                              {
                                  Bill = b.Id, Payment = p.Id, p.PostingDate, Amount = t.ValueVatLcu ?? 0, t.CurrencyId, InCurrency = t.ValueVat ?? 0, t.CoveredAmount,
                                  Gain = t.ExchangeGainLcu ?? 0, Loss = t.ExchangeLossLcu ?? 0,
                              }).ToListAsync(ct).ConfigureAwait(false);
        var paymentIds = payments.Select(p => (Guid?)p.Payment).Distinct().ToList();
        var undone = (await db.Set<Document>().AsNoTracking().Where(r => r.Active && r.Posted && r.PostingDate <= asOf && paymentIds.Contains(r.ReversedDocumentId))
            .Select(r => r.ReversedDocumentId!.Value).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var reversed = await (from r in db.Set<Document>().AsNoTracking() join t in db.Set<DocumentTotal>().AsNoTracking() on r.Id equals t.DocumentId
                              where r.Active && t.Active && r.Posted && r.PostingDate <= asOf && r.ReversedDocumentId != null && ids.Contains(r.ReversedDocumentId.Value)
                              select new { Bill = r.ReversedDocumentId!.Value, r.PostingDate, Total = t.ValueVatLcu ?? 0, InCurrency = t.ValueVat ?? 0 }).ToListAsync(ct).ConfigureAwait(false);
        // In the currency of the day asked: what was posted before a change of the company's currency, at its rate.
        var periods = await Gamma.Erp.Services.Currencies.CurrencyHistory.PeriodsAsync(db, companies, asOf, ct).ConfigureAwait(false);
        decimal At(decimal amount, DateOnly? day) => Gamma.Erp.Services.Currencies.CurrencyHistory.Scale(amount, Gamma.Erp.Services.Currencies.CurrencyHistory.FactorOn(periods, day));
        return [.. documents.Select(d =>
        {
            var receivable = d.ToId is { } to && partners.Contains(to);
            var partner = receivable ? d.ToId : d.FromId is { } from && partners.Contains(from) ? d.FromId : null;
            var rows = totals[d.Id].ToList();
            // An invoice written in one currency other than the company's is open in that currency; otherwise in the company's.
            var currency = rows.Select(r => r.CurrencyId).Distinct().ToList() is [{ } only] && only != bases.GetValueOrDefault(d.CompanyId) ? only : (Guid?)null;
            var total = At(rows.Sum(r => r.Lcu), d.PostingDate);
            var paid = payments.Where(p => p.Bill == d.Id && !undone.Contains(p.Payment)).ToList();
            var back = reversed.Where(r => r.Bill == d.Id).ToList();
            // What the payments took off what the invoice carries in the company's currency: what they brought, less a gain or plus a loss on what is owed
            // to us, the other way round on what we owe (a payment that brings more than the invoice carried gains on a receivable, loses on a payable).
            var settled = paid.GroupBy(p => (p.Payment, p.PostingDate))
                .Select(g => new BillPaymentDto(g.Key.Payment, g.Key.PostingDate, g.Sum(p => At(receivable ? p.Amount - p.Gain + p.Loss : p.Amount + p.Gain - p.Loss, p.PostingDate)))).ToList();
            var takenBack = back.Sum(r => At(r.Total, r.PostingDate));
            var open = total - settled.Sum(p => p.Amount) - takenBack;
            var (totalIn, openIn) = currency is { } c
                ? (rows.Sum(r => r.ValueVat), rows.Sum(r => r.ValueVat) - paid.Sum(p => p.CoveredAmount ?? (p.CurrencyId == c ? p.InCurrency : 0)) - back.Sum(r => r.InCurrency))
                : (total, open);
            var due = d.DueDate ?? d.DocumentDate ?? d.PostingDate;
            return (Bill: new BillStandingDto(new OpenItemDto(d.Id, d.Code, d.DocumentDate ?? d.PostingDate, due, partner ?? Guid.Empty, receivable ? d.ToName : d.FromName, receivable, total, open,
                due is { } day ? Math.Max(0, asOf.DayNumber - day.DayNumber) : 0, currency, totalIn, openIn,
                codes.GetValueOrDefault(currency ?? bases.GetValueOrDefault(d.CompanyId))), settled, takenBack), Partner: partner);
        }).Where(x => x.Partner is not null).Select(x => x.Bill)];
    }

    /// <summary>Each company's base currency (the one its amounts in company currency are in).</summary>
    private async Task<Dictionary<Guid, Guid>> BaseCurrenciesAsync(IReadOnlyCollection<Guid> companies, CancellationToken ct) =>
        (await db.Set<Models.Currencies.Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId != null && companies.Contains(c.OwnerId.Value))
            .Select(c => new { Company = c.OwnerId!.Value, c.Id }).ToListAsync(ct).ConfigureAwait(false)).GroupBy(c => c.Company).ToDictionary(g => g.Key, g => g.First().Id);

    /// <summary>The open invoices on a day per partner: not due yet, 1–30, 31–60, 61–90 and over 90 days late.</summary>
    public async Task<IReadOnlyList<AgeingRowDto>> AgeingAsync(DateOnly asOf, CancellationToken ct)
    {
        static decimal Sum(IEnumerable<OpenItemDto> items, Func<OpenItemDto, bool> within) => items.Where(within).Sum(i => i.Open);
        return [.. (await ListAsync(asOf, null, ct).ConfigureAwait(false)).GroupBy(i => (i.PartnerId, i.Partner, i.Receivable)).Select(g => new AgeingRowDto(g.Key.PartnerId, g.Key.Partner, g.Key.Receivable,
            Sum(g, i => i.DaysOverdue == 0), Sum(g, i => i.DaysOverdue is >= 1 and <= 30), Sum(g, i => i.DaysOverdue is >= 31 and <= 60), Sum(g, i => i.DaysOverdue is >= 61 and <= 90),
            Sum(g, i => i.DaysOverdue > 90), g.Sum(i => i.Open))).OrderBy(r => r.Partner)];
    }

    /// <summary>The day an invoice falls due when nobody set one: its date plus the partner's payment days.</summary>
    public async Task<DateOnly?> DueDateAsync(Document document, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        var days = await db.Set<Partner>().AsNoTracking().Where(p => p.Id == document.FromId || p.Id == document.ToId).Select(p => p.PaymentDays).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return (document.DocumentDate ?? document.PostingDate)?.AddDays(days ?? 0);
    }

    /// <summary>
    /// Checks a payment before it posts: every document its lines name must be open at that partner and be covered in full, in that document's currency. Links the
    /// payment to each, so the reports and a reversal find it, and writes on the lines what each pays in the document's currency and the exchange gain or loss
    /// (on the last line naming the document), which the payment's scenarios post and the partner's balance takes in the company's currency.
    /// </summary>
    public async Task CoverAsync(Document payment, IReadOnlyList<Transaction> lines, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(lines);
        foreach (var line in lines)
        {
            // Worked out again on every posting, never taken from what a draft or a copy carried.
            (line.CoveredAmount, line.ExchangeGainLcu, line.ExchangeLossLcu) = (null, null, null);
        }

        var named = lines.Where(l => !string.IsNullOrWhiteSpace(l.ReferenceNumber)).GroupBy(l => l.ReferenceNumber!.Trim(), StringComparer.Ordinal).ToList();
        if (named.Count == 0 || payment.PostingDate is not { } day)
        {
            return;
        }

        var partner = await db.Set<Partner>().AsNoTracking().Where(p => p.Id == payment.FromId || p.Id == payment.ToId).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        // Money from the partner covers what they owe us; money to them covers what we owe them (the side the partner stands on says which).
        var receivable = partner is not null && partner == payment.FromId;
        var open = partner is null ? [] : (await ListAsync(day, partner, ct).ConfigureAwait(false)).Where(i => i.Receivable == receivable).ToList();
        var baseCurrency = (await BaseCurrenciesAsync([payment.CompanyId], ct).ConfigureAwait(false)).GetValueOrDefault(payment.CompanyId);
        var errors = new Dictionary<string, string>();
        foreach (var group in named)
        {
            if (open.FirstOrDefault(i => i.Code == group.Key) is not { } item)
            {
                errors[$"referenceNumber.{group.Key}"] = $"{ErrorCodes.OpenItemError}: there is no open document {group.Key} of this client or supplier.";
                continue;
            }

            var brought = Math.Round(group.Sum(l => l.ValueVatLcu ?? 0), 2);
            if (item.CurrencyId is not { } currency)
            {
                // An invoice in the company's currency: the payment covers it in that currency, whatever its lines' currency.
                if (Math.Round(item.Open, 2) != brought)
                {
                    errors[$"referenceNumber.{group.Key}"] = $"{ErrorCodes.OpenItemError}: a payment covers the whole document: {group.Key} has {Money(item.Open)} open, the payment gives {Money(brought)}.";
                    continue;
                }

                foreach (var line in group)
                {
                    line.CoveredAmount = line.ValueVatLcu;
                }
            }
            else
            {
                // What each line pays in the invoice's currency: its own amount when it is written in it, otherwise its company-currency amount at the day's rate.
                decimal? rate = null;
                foreach (var line in group)
                {
                    if (line.CurrencyId == currency)
                    {
                        line.CoveredAmount = line.ValueVat ?? 0;
                        continue;
                    }

                    rate ??= await Currencies.CurrencyService.RateOnAsync(db, currency, baseCurrency, day, ct).ConfigureAwait(false);
                    if (rate is not > 0)
                    {
                        errors[$"referenceNumber.{group.Key}"] = $"{ErrorCodes.OpenItemError}: {group.Key} is in another currency, which has no exchange rate on {day:yyyy-MM-dd}; enter the rate first.";
                        break;
                    }

                    line.CoveredAmount = Math.Round((line.ValueVatLcu ?? 0) / rate.Value, 2, MidpointRounding.AwayFromZero);
                }

                if (errors.ContainsKey($"referenceNumber.{group.Key}"))
                {
                    continue;
                }

                var paid = Math.Round(group.Sum(l => l.CoveredAmount ?? 0), 2);
                if (Math.Round(item.OpenInCurrency, 2) != paid)
                {
                    errors[$"referenceNumber.{group.Key}"] = $"{ErrorCodes.OpenItemError}: a payment covers the whole document: {group.Key} has {Money(item.OpenInCurrency)} open in its currency, the payment gives {Money(paid)}.";
                    continue;
                }

                // More company currency than the invoice carries gains on what is owed to us and loses on what we owe.
                var difference = Math.Round(receivable ? brought - item.Open : item.Open - brought, 2);
                var last = group.Last();
                (last.ExchangeGainLcu, last.ExchangeLossLcu) = difference > 0 ? (difference, (decimal?)null) : difference < 0 ? ((decimal?)null, -difference) : ((decimal?)null, (decimal?)null);
            }

            if (!await db.Set<InterDocumentDocument>().AnyAsync(l => l.Document1Id == item.Id && l.Document2Id == payment.Id, ct).ConfigureAwait(false))
            {
                db.Add(new InterDocumentDocument { Document1Id = item.Id, Document2Id = payment.Id, TenantId = payment.TenantId, OwnerId = payment.OwnerId });
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    /// <summary>
    /// Checks a foreign-currency revaluation before it posts (the founder's approval of the open-gaps plan, 2026-12-21): each line names an open invoice in another
    /// currency of the partner on the line, and its line type says whether it revalues receivables or payables (<paramref name="revalues"/>, by line type). Writes on
    /// each line the difference between what is open in the invoice's currency at the posting day's rate and what the invoice carries in the company's currency, as the
    /// exchange gain or loss its scenario posts, and links the revaluation to the invoice, so the invoice carries the new amount from then on.
    /// </summary>
    public async Task RevalueAsync(Document revaluation, IReadOnlyList<Transaction> lines, IReadOnlyDictionary<Guid, bool> revalues, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(revaluation);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(revalues);
        foreach (var line in lines)
        {
            (line.CoveredAmount, line.ExchangeGainLcu, line.ExchangeLossLcu) = (null, null, null);
        }

        if (revaluation.PostingDate is not { } day)
        {
            return;
        }

        var baseCurrency = (await BaseCurrenciesAsync([revaluation.CompanyId], ct).ConfigureAwait(false)).GetValueOrDefault(revaluation.CompanyId);
        var open = new Dictionary<Guid, IReadOnlyList<OpenItemDto>>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>();
        foreach (var (line, i) in lines.Select((l, i) => (l, i)))
        {
            var at = $"transactions[{i}].referenceNumber";
            var code = line.ReferenceNumber?.Trim();
            if (!revalues.TryGetValue(line.TypeId, out var receivable))
            {
                errors[at] = $"{ErrorCodes.NotConfiguredError}: line {i + 1} is not a revaluation line of this document type.";
                continue;
            }

            if (string.IsNullOrEmpty(code) || line.ElementId is not { } partner)
            {
                errors[at] = $"{ErrorCodes.OpenItemError}: line {i + 1} names the client or supplier and the invoice it revalues.";
                continue;
            }

            if (!seen.Add(code))
            {
                errors[at] = $"{ErrorCodes.OpenItemError}: {code} is revalued twice in this document.";
                continue;
            }

            if (!open.TryGetValue(partner, out var items))
            {
                open[partner] = items = await ListAsync(day, partner, ct).ConfigureAwait(false);
            }

            if (items.FirstOrDefault(x => x.Code == code && x.Receivable == receivable) is not { } item)
            {
                errors[at] = receivable
                    ? $"{ErrorCodes.OpenItemError}: there is no open document {code} this client owes."
                    : $"{ErrorCodes.OpenItemError}: there is no open document {code} owed to this supplier.";
                continue;
            }

            if (item.CurrencyId is not { } currency)
            {
                errors[at] = $"{ErrorCodes.OpenItemError}: {code} is in the company's currency: there is nothing to revalue.";
                continue;
            }

            var rate = await Currencies.CurrencyService.RateOnAsync(db, currency, baseCurrency, day, ct).ConfigureAwait(false);
            if (rate is not > 0)
            {
                errors[at] = $"{ErrorCodes.OpenItemError}: {code} is in another currency, which has no exchange rate on {day:yyyy-MM-dd}; enter the rate first.";
                continue;
            }

            // More company currency than the invoice carries gains on what is owed to us and loses on what we owe.
            var now = Math.Round(item.OpenInCurrency * rate.Value, 2, MidpointRounding.AwayFromZero);
            var difference = Math.Round(receivable ? now - item.Open : item.Open - now, 2);
            line.CoveredAmount = 0;
            (line.ExchangeGainLcu, line.ExchangeLossLcu) = difference > 0 ? (difference, (decimal?)null) : difference < 0 ? ((decimal?)null, -difference) : ((decimal?)null, (decimal?)null);
            if (!await db.Set<InterDocumentDocument>().AnyAsync(l => l.Document1Id == item.Id && l.Document2Id == revaluation.Id, ct).ConfigureAwait(false))
            {
                db.Add(new InterDocumentDocument { Document1Id = item.Id, Document2Id = revaluation.Id, TenantId = revaluation.TenantId, OwnerId = revaluation.OwnerId });
            }
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    private static string Money(decimal amount) => amount.ToString("0.00", CultureInfo.InvariantCulture);
}
