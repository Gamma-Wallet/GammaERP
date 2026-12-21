using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Currencies;

/// <summary>
/// One open invoice in another currency as a revaluation on a day would take it: what is open in its currency, the day's rate, what it carries in the
/// company's currency, what it is worth at the rate, and the difference (positive = an exchange gain, negative = a loss).
/// </summary>
public sealed record RevaluationRowDto(Guid DocumentId, string? Code, Guid PartnerId, string? Partner, bool Receivable, string? CurrencyCode, decimal OpenInCurrency,
    decimal? Rate, decimal Carried, decimal? Revalued, decimal? Difference);

/// <summary>The draft revaluation made: the document to open (the sheet), its categories and how many invoices it revalues.</summary>
public sealed record RevaluationDraftDto(Guid Id, string? Code, IReadOnlyList<Guid> CategoryIds, int Lines);

/// <summary>The revaluation on a day: the document type that posts it and the invoices it would take.</summary>
public sealed record RevaluationPreviewDto(DateOnly Date, Guid? DocumentTypeId, string? DocumentType, IReadOnlyList<RevaluationRowDto> Rows);

/// <summary>
/// Foreign-currency revaluation (the founder's approval of the open-gaps plan, 2026-12-21): on a day chosen by hand, the open invoices in another currency are
/// brought to that day's rate. The draft it makes is an ordinary document of the company's type whose line types revalue receivables or payables
/// (<see cref="InterDocumentTypeTransactionType.RevaluesReceivables"/>); posting it computes and writes each difference (<see cref="OpenItems.RevalueAsync"/>)
/// for the line's scenario to post. Nothing runs by itself and nothing is posted here.
/// </summary>
public sealed class CurrencyRevaluation(ErpDbContext db, Visibility visibility, OpenItems openItems, DocumentService documents)
{
    /// <summary>The open invoices in another currency on a day and what revaluing them would write.</summary>
    public async Task<RevaluationPreviewDto> PreviewAsync(DateOnly date, CancellationToken ct)
    {
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false)
            ?? throw ValidationException.For("company", "Choose a company first.");
        var type = await TypeAsync(company, ct).ConfigureAwait(false);
        var rows = await RowsAsync(company, date, ct).ConfigureAwait(false);
        return new RevaluationPreviewDto(date, type?.Id, type?.Name.In(TranslatedText.DefaultLanguage), rows);
    }

    /// <summary>Makes the draft revaluation of a day (never posted): one line per open invoice in another currency whose rate is known and whose value changed.</summary>
    public async Task<RevaluationDraftDto> MakeDraftAsync(DateOnly date, CancellationToken ct)
    {
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false)
            ?? throw ValidationException.For("company", "Choose a company first.");
        var type = await TypeAsync(company, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("documentTypeId", $"{ErrorCodes.NotConfiguredError}: no document type of the company revalues foreign currency; mark the client and supplier lines of one (Document types › line types).");
        var rows = (await RowsAsync(company, date, ct).ConfigureAwait(false)).Where(r => r.Difference is { } d && d != 0).ToList();
        if (rows.Count == 0)
        {
            throw ValidationException.For("date", $"There is nothing to revalue on {date:yyyy-MM-dd}: no open invoice in another currency changed value at that day's rate.");
        }

        var baseCurrency = await db.Set<Models.Currencies.Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId == company).Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var partnerIds = rows.Select(r => r.PartnerId).Distinct().ToList();
        var partners = await db.Set<Partner>().AsNoTracking().Where(p => partnerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        // The type's revaluation lines, each with the scope that takes partners of a given type.
        var lineTypes = await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                               join c in db.Set<TransactionTypeConf>().AsNoTracking() on l.TransactionTypeId equals c.TransactionTypeId
                               join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                               where l.Active && l.DocumentTypeId == type.Id && l.TransactionTypeId != null && l.RevaluesReceivables != null
                               where e.Table == null || e.Table == "tbl_partner"
                               select new { TypeId = l.TransactionTypeId!.Value, Receivable = l.RevaluesReceivables!.Value, Conf = c.Id, e.CategoryId, ElementType = e.TypeId, e.RecordId })
            .ToListAsync(ct).ConfigureAwait(false);
        var zero = await (from l in db.Set<InterDocumentTypeVatGroup>().AsNoTracking() join v in db.Set<Models.Payments.VatGroup>().AsNoTracking() on l.VatGroupId equals v.Id
                          where l.DocumentTypeId == type.Id && v.Rate == 0 select (Guid?)v.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        // Which categories each partner is in: a line's scope takes partners of a category, a type or one record.
        var inCategories = (await db.Set<InterPartnerCategory>().AsNoTracking().Where(l => l.Active && partnerIds.Contains(l.ElementId))
            .Select(l => new { l.ElementId, l.CategoryId }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.ElementId, l => l.CategoryId);
        var transactions = new List<TransactionDto>();
        foreach (var row in rows)
        {
            var partner = partners[row.PartnerId];
            var line = lineTypes.FirstOrDefault(l => l.Receivable == row.Receivable && (l.CategoryId is not { } category || inCategories[partner.Id].Contains(category))
                && (l.ElementType is not { } kind || kind == partner.TypeId) && (l.RecordId is not { } record || record == partner.Id))
                ?? throw ValidationException.For("documentTypeId", row.Receivable
                    ? $"{ErrorCodes.NotConfiguredError}: {type.Name.In(TranslatedText.DefaultLanguage)} has no client revaluation line that takes {partner.Name.In(TranslatedText.DefaultLanguage)}."
                    : $"{ErrorCodes.NotConfiguredError}: {type.Name.In(TranslatedText.DefaultLanguage)} has no supplier revaluation line that takes {partner.Name.In(TranslatedText.DefaultLanguage)}.");
            transactions.Add(new TransactionDto
            {
                TypeId = line.TypeId, TypeConfId = line.Conf, ElementId = partner.Id, ElementTypeId = partner.TypeId, ElementName = partner.Name.In(TranslatedText.DefaultLanguage),
                Quantity = 1, Price = 0, CurrencyId = baseCurrency, VatGroupId = zero, ReferenceNumber = row.Code,
            });
        }

        // A journal sits under its sheet (the Revaluation sheet): the draft is the sheet with one journal row per invoice, posted together.
        var sheetType = type.IdSup;
        var journals = transactions.Select(t => new DocumentDto { TypeId = type.Id, FromId = company, ToId = company, DocumentDate = date, PostingDate = date, Transactions = [t] }).ToList();
        if (sheetType is null)
        {
            var single = await documents.SaveAsync(journals[0] with { Transactions = transactions }, ct).ConfigureAwait(false);
            return new RevaluationDraftDto(single.Id!.Value, single.Code, single.CategoryIds, transactions.Count);
        }

        var category = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.TypeId == sheetType).Select(l => l.CategoryId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var header = new DocumentDto
        {
            TypeId = sheetType.Value, CategoryIds = category == Guid.Empty ? [] : [category], DocumentDate = date, PostingDate = date, FromId = company, ToId = company,
        };
        var saved = await documents.SaveSheetAsync(new SheetDto(header, journals), ct).ConfigureAwait(false);
        return new RevaluationDraftDto(saved.Sheet.Id!.Value, saved.Sheet.Code, saved.Sheet.CategoryIds, saved.Journals.Count);
    }

    /// <summary>The company's document type whose line types revalue receivables or payables, if it has one.</summary>
    private async Task<DocumentType?> TypeAsync(Guid company, CancellationToken ct)
    {
        var revaluing = db.Set<InterDocumentTypeTransactionType>().Where(l => l.Active && l.RevaluesReceivables != null && l.DocumentTypeId != null).Select(l => l.DocumentTypeId!.Value);
        return await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.OwnerId == company && revaluing.Contains(t.Id)).OrderBy(t => t.Code)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<RevaluationRowDto>> RowsAsync(Guid company, DateOnly date, CancellationToken ct)
    {
        var baseCurrency = await db.Set<Models.Currencies.Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId == company).Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var open = (await openItems.ListAsync(date, null, ct).ConfigureAwait(false)).Where(i => i.CurrencyId is not null).ToList();
        var rates = new Dictionary<Guid, decimal?>();
        var rows = new List<RevaluationRowDto>();
        foreach (var item in open)
        {
            var currency = item.CurrencyId!.Value;
            if (!rates.TryGetValue(currency, out var rate))
            {
                rates[currency] = rate = baseCurrency is { } b ? await CurrencyService.RateOnAsync(db, currency, b, date, ct).ConfigureAwait(false) : null;
            }

            decimal? now = rate is > 0 ? Math.Round(item.OpenInCurrency * rate.Value, 2, MidpointRounding.AwayFromZero) : null;
            // More company currency than the invoice carries gains on what is owed to us and loses on what we owe.
            decimal? difference = now is { } n ? Math.Round(item.Receivable ? n - item.Open : item.Open - n, 2) : null;
            rows.Add(new RevaluationRowDto(item.Id, item.Code, item.PartnerId, item.Partner, item.Receivable, item.CurrencyCode, item.OpenInCurrency, rate is > 0 ? rate : null,
                item.Open, now, difference));
        }

        return rows;
    }
}
