using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Banking;

/// <summary>
/// One open supplier invoice a payment run can pay: what is open in its own currency (and in the company's), when it falls due, and the supplier's
/// bank details as the supplier's properties hold them.
/// </summary>
public sealed record PaymentRunRowDto(Guid DocumentId, string? Code, DateOnly? Date, DateOnly? DueDate, int DaysOverdue, Guid PartnerId, string? Partner,
    string? CurrencyCode, decimal Open, decimal OpenLcu, string? Iban, string? Bic);

/// <summary>The open supplier invoices due by a day.</summary>
public sealed record PaymentRunPreviewDto(DateOnly DueBy, IReadOnlyList<PaymentRunRowDto> Rows);

/// <summary>A payment run to make: the bank account that pays, the payment day, and the invoices ticked.</summary>
public sealed record PaymentRunInput(Guid BankId, DateOnly Date, IReadOnlyList<Guid> DocumentIds);

/// <summary>One draft payment a run made: to one supplier, one line per invoice.</summary>
public sealed record PaymentRunDraftDto(Guid Id, string? Code, IReadOnlyList<Guid> CategoryIds, Guid PartnerId, string? Partner, int Lines, decimal Total, string? CurrencyCode);

/// <summary>The SEPA credit transfer file (pain.001.001.09) of some payments.</summary>
public sealed record SepaFileDto(string FileName, string Xml, int Transfers, decimal Total);

/// <summary>
/// Payment runs and SEPA files (the founder's approval of the open-gaps plan, 2026-12-21). A person picks the supplier invoices due by a day and the bank
/// account that pays; the run makes one draft payment per supplier, of the company's type that pays open items with that bank on its From side, with one
/// line per invoice naming it (the reference the open-item cover reads, so a foreign-currency invoice gets its exchange difference on posting). Nothing is
/// posted here. The SEPA file is written from approved or posted payments: the bank account's IBAN and BIC pay, each line to the supplier's IBAN (the
/// supplier's property with code IBAN), in euro only.
/// </summary>
public sealed class PaymentRuns(ErpDbContext db, Visibility visibility, OpenItems openItems, BankStatements statements, DocumentService documents, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    /// <summary>The open supplier invoices due by a day (all suppliers, or the ones given), the most overdue first.</summary>
    public async Task<PaymentRunPreviewDto> PreviewAsync(DateOnly dueBy, IReadOnlyCollection<Guid>? partnerIds, CancellationToken ct)
    {
        _ = await CompanyAsync(ct).ConfigureAwait(false);
        var open = (await openItems.ListAsync(dueBy, null, ct).ConfigureAwait(false))
            .Where(i => !i.Receivable && (i.DueDate ?? i.Date) is { } due && due <= dueBy && (partnerIds is not { Count: > 0 } || partnerIds.Contains(i.PartnerId))).ToList();
        var codes = await BaseCodeAsync(ct).ConfigureAwait(false);
        var bank = await PartnerBankAsync([.. open.Select(i => i.PartnerId).Distinct()], ct).ConfigureAwait(false);
        var rows = open.Select(i => new PaymentRunRowDto(i.Id, i.Code, i.Date, i.DueDate, i.DaysOverdue, i.PartnerId, i.Partner, i.CurrencyCode ?? codes,
                i.CurrencyId is null ? i.Open : i.OpenInCurrency, i.Open, BankConnections.Compact(bank.GetValueOrDefault((i.PartnerId, PropertyCodes.Iban))), BankConnections.Compact(bank.GetValueOrDefault((i.PartnerId, PropertyCodes.Bic)))))
            .OrderBy(r => r.DueDate ?? r.Date).ThenBy(r => r.Partner).ThenBy(r => r.Code).ToList();
        return new PaymentRunPreviewDto(dueBy, rows);
    }

    /// <summary>Makes the draft payments of a run, one per supplier, all or none.</summary>
    public async Task<IReadOnlyList<PaymentRunDraftDto>> MakeDraftsAsync(PaymentRunInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        if (input.DocumentIds is not { Count: > 0 })
        {
            throw ValidationException.For("documentIds", "Tick the invoices to pay.");
        }

        var banks = await statements.BanksAsync(TranslatedText.DefaultLanguage, ct).ConfigureAwait(false);
        if (banks.All(b => b.Id != input.BankId))
        {
            throw ValidationException.For("bankId", "The bank account does not exist.");
        }

        var open = (await openItems.ListAsync(input.Date, null, ct).ConfigureAwait(false)).Where(i => !i.Receivable).ToDictionary(i => i.Id);
        var missing = input.DocumentIds.Where(id => !open.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            var named = await db.Set<Document>().AsNoTracking().Where(d => missing.Contains(d.Id)).Select(d => d.Code).ToListAsync(ct).ConfigureAwait(false);
            throw ValidationException.For("documentIds", $"{ErrorCodes.OpenItemError}: {(named.Count > 0 ? string.Join(", ", named) : "an invoice")} is not an open supplier invoice on {input.Date:yyyy-MM-dd}.");
        }

        var items = input.DocumentIds.Distinct().Select(id => open[id]).ToList();
        var partnerIds = items.Select(i => i.PartnerId).Distinct().ToList();
        var partners = await db.Set<Partner>().AsNoTracking().Where(p => partnerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        var bankCenter = await db.Set<CostCenter>().AsNoTracking().FirstAsync(c => c.Id == input.BankId, ct).ConfigureAwait(false);
        var baseCurrency = await db.Set<Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId == company).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var codes = await db.Set<Currency>().AsNoTracking().Where(c => c.OwnerId == company).ToDictionaryAsync(c => c.Id, c => c.Code, ct).ConfigureAwait(false);

        // The company's types that pay open items, with the scopes of their sides and of their line types: a scope takes an element by its table, a category it
        // is in, its type or the record itself. Nothing names a type here: the configuration says which one pays from this bank to this supplier.
        var types = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.PaysOpenItems && !t.IsReversal && t.OwnerId == company).OrderBy(t => t.Code)
            .ToListAsync(ct).ConfigureAwait(false);
        var typeIds = types.Select(t => (Guid?)t.Id).ToList();
        var fromScopes = (await (from c in db.Set<DocumentTypeConfFrom>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                                 where c.Active && typeIds.Contains(c.DocumentTypeId) select new { c.DocumentTypeId, Scope = e }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.DocumentTypeId!.Value, x => x.Scope);
        var toScopes = (await (from c in db.Set<DocumentTypeConfTo>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                               where c.Active && typeIds.Contains(c.DocumentTypeId) select new { c.DocumentTypeId, Scope = e }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.DocumentTypeId!.Value, x => x.Scope);
        var lineScopes = (await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                                 join c in db.Set<TransactionTypeConf>().AsNoTracking() on l.TransactionTypeId equals c.TransactionTypeId
                                 join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                                 where l.Active && c.Active && typeIds.Contains(l.DocumentTypeId) && l.TransactionTypeId != null && l.RevaluesReceivables == null
                                 select new { TypeId = l.DocumentTypeId!.Value, LineType = l.TransactionTypeId!.Value, Conf = c.Id, Scope = e }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(x => x.TypeId);
        var zeroVat = (await (from l in db.Set<InterDocumentTypeVatGroup>().AsNoTracking() join v in db.Set<VatGroup>().AsNoTracking() on l.VatGroupId equals v.Id
                              where l.Active && typeIds.Contains(l.DocumentTypeId) && v.Rate == 0 select new { l.DocumentTypeId, VatGroupId = v.Id }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => x.DocumentTypeId!.Value).ToDictionary(g => g.Key, g => g.First().VatGroupId);
        var categories = (await (from l in db.Set<InterDocumentTypeCategory>().AsNoTracking() join c in db.Set<DocumentCategory>().AsNoTracking() on l.CategoryId equals c.Id
                                 where l.Active && typeIds.Contains(l.TypeId) select new { l.TypeId, l.CategoryId, c.SortOrder, c.Code }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(x => x.TypeId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.SortOrder).ThenBy(x => x.Code).First().CategoryId);

        // A side is checked by its table only (as a document is saved); a line's scope by what it holds, as the engine reads it.
        var posting = new Posting.PostingService(db);
        var drafts = new List<(DocumentDto Dto, Partner Partner, decimal Total, string? Currency)>();
        foreach (var group in items.GroupBy(i => i.PartnerId))
        {
            var partner = partners[group.Key];
            var name = partner.Name.In(TranslatedText.DefaultLanguage);
            DocumentType? type = null;
            (Guid LineType, Guid Conf)? line = null;
            foreach (var candidate in types.Where(t => fromScopes[t.Id].Any(e => e.Table == "tbl_cost_center") && toScopes[t.Id].Any(e => e.Table == "tbl_partner")))
            {
                foreach (var scope in lineScopes[candidate.Id].Where(l => l.Scope.Table == "tbl_partner"))
                {
                    if (await posting.HoldsAsync(scope.Scope, partner.Id, ct).ConfigureAwait(false))
                    {
                        (type, line) = (candidate, (scope.LineType, scope.Conf));
                        break;
                    }
                }

                if (type is not null)
                {
                    break;
                }
            }

            if (type is null || line is not { } taken)
            {
                throw ValidationException.For("documentIds", $"{ErrorCodes.NotConfiguredError}: no document type of the company pays open items from {bankCenter.Name.In(TranslatedText.DefaultLanguage) ?? bankCenter.Code} to {name}; mark one (Document types › Pays open items) with the bank on its From side and the supplier on its To side and lines.");
            }

            var lines = group.OrderBy(i => i.DueDate ?? i.Date).ThenBy(i => i.Code).Select(i => new TransactionDto
            {
                TypeId = taken.LineType, TypeConfId = taken.Conf, ElementId = partner.Id, ElementTypeId = partner.TypeId, ElementName = name, Quantity = 1,
                Price = i.CurrencyId is null ? i.Open : i.OpenInCurrency, CurrencyId = i.CurrencyId ?? baseCurrency, VatGroupId = zeroVat.GetValueOrDefault(type.Id) is var v && v != Guid.Empty ? v : null,
                ReferenceNumber = i.Code,
            }).ToList();
            var currencies = group.Select(i => i.CurrencyId ?? baseCurrency).Distinct().ToList();
            var dto = new DocumentDto
            {
                TypeId = type.Id, CategoryIds = categories.TryGetValue(type.Id, out var category) ? [category] : [], FromId = input.BankId, FromName = bankCenter.Name.In(TranslatedText.DefaultLanguage) ?? bankCenter.Code, ToId = partner.Id, ToName = name,
                DocumentDate = input.Date, PostingDate = input.Date, Transactions = lines,
            };
            // One currency: the total in it; invoices in several: the total in the company's currency.
            var single = currencies.Count == 1 && currencies[0] is { } only ? only : (Guid?)null;
            drafts.Add((dto, partner, single is null ? group.Sum(i => i.Open) : group.Sum(i => i.CurrencyId is null ? i.Open : i.OpenInCurrency),
                codes.GetValueOrDefault(single ?? baseCurrency ?? Guid.Empty)));
        }

        // All the suppliers' payments are made, or none.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        var made = new List<PaymentRunDraftDto>();
        foreach (var (dto, partner, total, currency) in drafts)
        {
            var saved = await documents.SaveAsync(dto, ct).ConfigureAwait(false);
            made.Add(new PaymentRunDraftDto(saved.Id!.Value, saved.Code, saved.CategoryIds, partner.Id, partner.Name.In(TranslatedText.DefaultLanguage), dto.Transactions.Count,
                Math.Round(total, 2), currency));
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        return made;
    }

    /// <summary>
    /// The SEPA credit transfer file of approved or posted payments: one transfer per line to the payment's supplier, the invoice it pays as the remittance text.
    /// Refused, naming them, when a payment is a draft or reversed, its bank account has no IBAN, its supplier has no valid IBAN, or a line is not in euro.
    /// </summary>
    public async Task<SepaFileDto> SepaAsync(IReadOnlyCollection<Guid> paymentIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(paymentIds);
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        if (paymentIds.Count == 0)
        {
            throw ValidationException.For("paymentIds", "Choose the payments to put in the file.");
        }

        var payments = await db.Set<Document>().AsNoTracking().Where(d => d.Active && d.CompanyId == company && paymentIds.Contains(d.Id)).OrderBy(d => d.Code)
            .ToListAsync(ct).ConfigureAwait(false);
        if (payments.Count != paymentIds.Distinct().Count())
        {
            throw ValidationException.For("paymentIds", "A payment does not exist in this company.");
        }

        var ids = payments.Select(p => (Guid?)p.Id).ToList();
        var lines = (await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && ids.Contains(t.DocumentId)).OrderBy(t => t.Id).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(t => t.DocumentId!.Value);
        var reversed = await db.Set<Document>().AsNoTracking().Where(r => r.Active && r.ReversedDocumentId != null && ids.Contains(r.ReversedDocumentId)).Select(r => r.ReversedDocumentId!.Value)
            .ToListAsync(ct).ConfigureAwait(false);
        var bankIds = payments.Where(p => p.FromId is not null).Select(p => p.FromId!.Value).Distinct().ToList();
        var connections = await db.Set<BankConnection>().AsNoTracking().Where(c => c.Active && bankIds.Contains(c.BankId)).ToDictionaryAsync(c => c.BankId, ct).ConfigureAwait(false);
        var partnerIds = payments.Where(p => p.ToId is not null).Select(p => p.ToId!.Value).Distinct().ToList();
        var partners = await db.Set<Partner>().AsNoTracking().Where(p => partnerIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct).ConfigureAwait(false);
        var bank = await PartnerBankAsync(partnerIds, ct).ConfigureAwait(false);
        var euro = await db.Set<Currency>().AsNoTracking().Where(c => c.OwnerId == company && c.Code == SepaFile.Euro).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var baseIsEuro = await db.Set<Currency>().AsNoTracking().AnyAsync(c => c.Active && c.IsBase && c.OwnerId == company && c.Code == SepaFile.Euro, ct).ConfigureAwait(false);
        var companyName = await db.Set<CostCenter>().AsNoTracking().Where(c => c.Id == company).Select(c => c.Name).FirstOrDefaultAsync(ct).ConfigureAwait(false);

        var errors = new List<string>();
        var batches = new List<SepaBatch>();
        foreach (var payment in payments)
        {
            if (!payment.Posted && payment.ApprovedBy is null)
            {
                errors.Add($"{payment.Code} is a draft: approve or post it first");
                continue;
            }

            if (reversed.Contains(payment.Id))
            {
                errors.Add($"{payment.Code} is reversed");
                continue;
            }

            if (payment.FromId is not { } from || connections.GetValueOrDefault(from) is not { Iban: { } debtorIban } connection)
            {
                errors.Add($"{payment.Code}: its bank account has no IBAN (Bank statements › the account › IBAN)");
                continue;
            }

            if (payment.ToId is not { } to || !partners.TryGetValue(to, out var partner))
            {
                errors.Add($"{payment.Code} is not paid to a client or supplier");
                continue;
            }

            var partnerName = partner.Name.In(TranslatedText.DefaultLanguage) ?? partner.Code ?? "";
            var iban = BankConnections.Compact(bank.GetValueOrDefault((to, PropertyCodes.Iban)));
            if (iban is null || !BankConnections.IbanValid(iban))
            {
                errors.Add(iban is null ? $"{payment.Code}: {partnerName} has no IBAN" : $"{payment.Code}: the IBAN of {partnerName} is not valid");
                continue;
            }

            var toPartner = lines[payment.Id].Where(l => l.ElementId == to).ToList();
            if (toPartner.Count == 0)
            {
                errors.Add($"{payment.Code} has no line to {partnerName}");
                continue;
            }

            var notEuro = toPartner.Where(l => !(l.CurrencyId == euro || (l.CurrencyId is null && baseIsEuro))).ToList();
            if (notEuro.Count > 0)
            {
                errors.Add($"{payment.Code}: {string.Join(", ", notEuro.Select(l => l.ReferenceNumber ?? "a line"))} not in euro (a SEPA transfer is in euro only)");
                continue;
            }

            var day = payment.PostingDate ?? payment.DocumentDate ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
            var transfers = toPartner.Select((l, n) => new SepaTransfer($"{payment.Code}-{n + 1}", Math.Round(l.ValueVat ?? 0, 2), partnerName, iban,
                BankConnections.Compact(bank.GetValueOrDefault((to, PropertyCodes.Bic))), l.ReferenceNumber ?? payment.Code ?? "")).ToList();
            if (transfers.Any(t => t.Amount <= 0))
            {
                errors.Add($"{payment.Code}: a line has no amount to send");
                continue;
            }

            batches.Add(new SepaBatch(payment.Code ?? payment.Id.ToString("N"), day, connection.HolderName ?? companyName?.In(TranslatedText.DefaultLanguage) ?? "", debtorIban,
                connection.Bic, transfers));
        }

        if (errors.Count > 0)
        {
            throw ValidationException.For("paymentIds", $"{ErrorCodes.NotConfiguredError}: the SEPA file can't be made: {string.Join("; ", errors)}.");
        }

        var now = time.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var messageId = $"GE{now:yyyyMMddHHmmssfff}";
        var xml = SepaFile.Write(messageId, now, companyName?.In(TranslatedText.DefaultLanguage) ?? "", batches, today);
        var all = batches.SelectMany(b => b.Transfers).ToList();
        return new SepaFileDto($"{messageId}.xml", xml, all.Count, all.Sum(t => t.Amount));
    }

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Choose a company first.");

    private async Task<string?> BaseCodeAsync(CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        return await db.Set<Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId == company).Select(c => c.Code).FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The partners' IBAN and BIC, by partner and property code; a property left empty is not there.</summary>
    private async Task<Dictionary<(Guid Partner, string Code), string>> PartnerBankAsync(IReadOnlyCollection<Guid> partners, CancellationToken ct)
    {
        var values = await (from v in db.Set<PartnerInfo>().AsNoTracking() join t in db.Set<PartnerTypeInfo>().AsNoTracking() on v.TypeInfoId equals t.Id
                            where v.Active && partners.Contains(v.ElementId) && (t.Code == PropertyCodes.Iban || t.Code == PropertyCodes.Bic)
                            select new { v.ElementId, t.Code, v.Value }).ToListAsync(ct).ConfigureAwait(false);
        return values.Select(v => (Key: (v.ElementId, v.Code!), Text: Text(v.Value))).Where(v => !string.IsNullOrWhiteSpace(v.Text))
            .GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.First().Text!.Trim());
    }

    private static string? Text(JsonNode? value) =>
        (value is JsonObject texts ? texts.Select(t => t.Value).FirstOrDefault(t => t is not null) : value)?.ToString();
}
