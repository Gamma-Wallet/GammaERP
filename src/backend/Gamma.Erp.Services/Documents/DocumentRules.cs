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
using Gamma.Erp.Services.Posting;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

public sealed partial class DocumentService
{
    // ---------- Rules ----------

    /// <summary>A document's own columns, set with the element in the same save: a new one is made in the request's company and unposted.</summary>
    private void FillDocument(Document document, ElementDto element, bool isNew)
    {
        if (element is not DocumentDto dto)
        {
            throw ValidationException.For("transactions", "Documents are saved with their transactions, through the document service.");
        }

        if (isNew)
        {
            (document.CompanyId, document.Posted) = (_company, false);
            (document.ReversedDocumentId, document.ReversedDocumentCode) = (_mode.Reversing?.Id, _mode.Reversing?.Code);
            document.GroupSaleId = _mode.GroupSale;
            document.RemapsChartCategoryId = _mode.Remaps;
        }

        (document.PostingDate, document.DocumentDate, document.FromId, document.FromName, document.ToId, document.ToName) =
            (dto.PostingDate, dto.DocumentDate, dto.FromId, dto.FromName, dto.ToId, dto.ToName);
        document.ExternalNumber = string.IsNullOrWhiteSpace(dto.ExternalNumber) ? null : dto.ExternalNumber.Trim()[..Math.Min(dto.ExternalNumber.Trim().Length, 64)];
        (document.PaymentMethodId, document.TableId, document.DueDate, document.OpportunityId) = (dto.PaymentMethodId, dto.TableId, dto.DueDate, dto.OpportunityId);
        (document.ApprovedBy, document.ApprovedOn) = (null, null);
        (document.AcceptedBy, document.AcceptedOn, document.RefusedBy, document.RefusedOn) = (null, null, null, null);
    }

    private async Task<HashSet<Guid>> GivenTypesAsync(CancellationToken ct)
    {
        var user = request.UserId;
        var roles = request.RoleIds.ToList();
        return [.. await db.Set<InterDocumentTypeUser>().AsNoTracking()
            .Where(l => l.DocumentTypeId != null && ((l.UserId != null && l.UserId == user) || (l.RoleId != null && roles.Contains(l.RoleId.Value))))
            .Select(l => l.DocumentTypeId!.Value).ToListAsync(ct).ConfigureAwait(false)];
    }

    private async Task<ElementTypeDto> AllowedTypeAsync(Guid typeId, CancellationToken ct)
    {
        var type = (await Entities.TypesAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => t.Id == typeId && t.Active)
            ?? throw ValidationException.For("typeId", "The document type does not exist.");
        if (!request.IsAdministrator && !(await GivenTypesAsync(ct).ConfigureAwait(false)).Contains(typeId))
        {
            throw ValidationException.For("typeId", $"{ErrorCodes.NotAllowedError}: this document type has not been given to you or to one of your roles.");
        }

        return type;
    }

    /// <summary>The document, tracked, when the request sees it and may write it.</summary>
    private async Task<Document> WritableAsync(Guid id, CancellationToken ct)
    {
        if (!await Entities.MayWriteElementAsync(id, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("id", "The document does not exist, or you may not write it.");
        }

        return await db.Set<Document>().FirstAsync(d => d.Id == id, ct).ConfigureAwait(false);
    }

    /// <summary>Refuses a posted document (final) and one another user holds.</summary>
    private async Task CheckOpenAsync(Document document, CancellationToken ct)
    {
        if (document.Posted)
        {
            throw ValidationException.For("posted", $"{ErrorCodes.PostedError}: the document is posted and final; correct it with a new document.");
        }

        if (await HolderAsync(document.Id, ct).ConfigureAwait(false) is { } holder && holder != request.UserId)
        {
            throw ValidationException.For("working", $"{ErrorCodes.LockedError}: another user is editing the document.");
        }
    }

    private async Task SwitchOffLinesAsync(Guid documentId, CancellationToken ct)
    {
        foreach (var line in await db.Set<Transaction>().Where(t => t.DocumentId == documentId).ToListAsync(ct).ConfigureAwait(false))
        {
            line.Active = false;
        }

        foreach (var total in await db.Set<DocumentTotal>().Where(t => t.DocumentId == documentId).ToListAsync(ct).ConfigureAwait(false))
        {
            total.Active = false;
        }

        // The fiscal codes a brought-in bill came with go with it; what a connection reported always stays.
        foreach (var receipt in await db.Set<FiscalReceipt>().Where(r => r.DocumentId == documentId && r.FiscalProviderId == null).ToListAsync(ct).ConfigureAwait(false))
        {
            receipt.Active = false;
        }
    }

    /// <summary>A bill or payment brought in from the system used before is only read: it booked nothing here, so nothing here can take it back or follow from it.</summary>
    private static void NotArchived(Document document)
    {
        if (document.ArchiveReference is not null)
        {
            throw ValidationException.For("archiveReference", $"{ErrorCodes.ReversalError}: {ArchivedOnly}");
        }
    }

    private const string ArchivedOnly = "this document was brought in from the system used before and is only read here.";

    /// <summary>The document's transactions, checked against the document type's configuration and worked out, not yet added.</summary>
    private async Task<List<Transaction>> LinesAsync(Guid documentTypeId, DocumentDto document, CancellationToken ct)
    {
        var input = document.Transactions;
        // Which of the document type's sides holds a cost centre (warehouse, cash desk…): each line's location is on that side, its own
        // from / to when it has one (a line may take merchandise from another warehouse), otherwise the document's.
        var costCenterTable = db.Model.FindEntityType(typeof(CostCenter))!.GetTableName();
        var fromSide = await (from c in db.Set<DocumentTypeConfFrom>().AsNoTracking() join e in db.Set<Models.Platform.Elements>().AsNoTracking() on c.ElementsId equals e.Id
                              where c.DocumentTypeId == documentTypeId select e.Table).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var toSide = await (from c in db.Set<DocumentTypeConfTo>().AsNoTracking() join e in db.Set<Models.Platform.Elements>().AsNoTracking() on c.ElementsId equals e.Id
                            where c.DocumentTypeId == documentTypeId select e.Table).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        Func<TransactionDto, bool>? located = fromSide == costCenterTable ? t => (t.FromId ?? document.FromId) is not null
            : toSide == costCenterTable ? t => (t.ToId ?? document.ToId) is not null : null;
        var transactionTypes = await db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
            .Where(l => l.DocumentTypeId == documentTypeId && l.TransactionTypeId != null).Select(l => l.TransactionTypeId!.Value).ToListAsync(ct).ConfigureAwait(false);
        var typeNames = await db.Set<TransactionType>().AsNoTracking().Where(t => transactionTypes.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct).ConfigureAwait(false);
        var confs = (await db.Set<TransactionTypeConf>().AsNoTracking().Where(c => c.TransactionTypeId != null && transactionTypes.Contains(c.TransactionTypeId.Value))
            .ToListAsync(ct).ConfigureAwait(false)).ToLookup(c => c.TransactionTypeId!.Value, c => c.Id);
        // Each configuration's scope (the elements its lines may carry): a line's element must be one of them, or the document is refused.
        var confIds = confs.SelectMany(g => g).ToList();
        var scopes = await (from c in db.Set<TransactionTypeConf>().AsNoTracking() join e in db.Set<Models.Platform.Elements>().AsNoTracking() on c.ElementsId equals e.Id
                            where confIds.Contains(c.Id) select new { c.Id, Scope = e }).ToDictionaryAsync(x => x.Id, x => x.Scope, ct).ConfigureAwait(false);
        var posting = new Posting.PostingService(db);
        var vatOfType = await db.Set<InterDocumentTypeVatGroup>().AsNoTracking().Where(l => l.DocumentTypeId == documentTypeId && l.VatGroupId != null)
            .Select(l => l.VatGroupId!.Value).ToListAsync(ct).ConfigureAwait(false);
        var vatGroups = await db.Set<VatGroup>().AsNoTracking().ToDictionaryAsync(v => v.Id, ct).ConfigureAwait(false);
        // The document's company's currencies (in a group every company has its own base currency).
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false);
        var currencies = await db.Set<Currency>().AsNoTracking().Where(c => c.OwnerId == company || c.OwnerId == null).ToListAsync(ct).ConfigureAwait(false);
        var day = document.DocumentDate ?? document.PostingDate ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        // How each transaction type's lines are filled in for this document type, with their defaults.
        var fills = await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                           join f in db.Set<TransactionFill>().AsNoTracking() on (Guid?)l.Id equals f.DocumentTypeTransactionTypeId
                           where l.DocumentTypeId == documentTypeId && l.TransactionTypeId != null
                           select new { Type = l.TransactionTypeId!.Value, Fill = f }).ToListAsync(ct).ConfigureAwait(false);
        var fillOf = fills.GroupBy(x => x.Type).ToDictionary(g => g.Key, g => g.First().Fill);
        var unitIds = input.Where(t => t.UnitId is not null && t.UnitName is null).Select(t => t.UnitId!.Value).ToList();
        var units = await db.Set<Unit>().AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name, ct).ConfigureAwait(false);

        // Whether each line's element is one its kind holds: the elements' types and categories read at once, not two queries per line.
        var holds = new Posting.PostingService.Lookups();
        await posting.PrimeAsync(holds, input
            .Select(dto => (dto.ElementId, Conf: dto.TypeConfId ?? (confs[dto.TypeId].Count() == 1 ? confs[dto.TypeId].First() : (Guid?)null)))
            .Where(x => x.ElementId is not null && x.Conf is { } c && scopes.TryGetValue(c, out var sc) && sc.Table is not null)
            .Select(x => (scopes[x.Conf!.Value].Table!, x.ElementId!.Value)), ct).ConfigureAwait(false);

        var errors = new Dictionary<string, string>();
        var lines = new List<Transaction>();
        foreach (var (dto, i) in input.Select((t, i) => (t, i)))
        {
            var at = $"transactions[{i}]";
            if (!transactionTypes.Contains(dto.TypeId))
            {
                errors[$"{at}.typeId"] = $"{ErrorCodes.NotConfiguredError}: the document type does not have this transaction type.";
                continue;
            }

            var conf = dto.TypeConfId;
            if (conf is { } c ? !confs[dto.TypeId].Contains(c) : confs[dto.TypeId].Count() > 1 && _mode.GroupSale is null)
            {
                errors[$"{at}.typeConfId"] = conf is null ? "The transaction type has several configurations: choose one."
                    : $"{ErrorCodes.NotConfiguredError}: the configuration is not one of the transaction type's.";
            }

            conf ??= confs[dto.TypeId].Cast<Guid?>().SingleOrDefault();
            // The founder (2026-10-31): a line whose element its kind does not hold (goods on a services line) refuses the whole document.
            if (conf is { } held && dto.ElementId is { } lineElement && scopes.TryGetValue(held, out var scope)
                && !await posting.HoldsAsync(scope, lineElement, ct, holds).ConfigureAwait(false))
            {
                errors[$"{at}.elementId"] = $"{ErrorCodes.NotConfiguredError}: {dto.ElementName ?? lineElement.ToString()} is not one of the line's "
                    + $"{scope.Name?.In(TranslatedText.DefaultLanguage) ?? "elements"}.";
            }

            decimal rate = 0;
            if (dto.VatGroupId is { } v)
            {
                if (!vatGroups.TryGetValue(v, out var group) || (vatOfType.Count > 0 && !vatOfType.Contains(v)))
                {
                    errors[$"{at}.vatGroupId"] = $"{ErrorCodes.NotConfiguredError}: the VAT group is not one of the document type's.";
                }
                else
                {
                    rate = group.Rate ?? 0;
                }
            }

            var currency = dto.CurrencyId is { } cur ? currencies.FirstOrDefault(x => x.Id == cur) : currencies.FirstOrDefault(x => x.IsBase);
            // A rate not typed is the day's rate (the latest on or before the document's day).
            var exchange = dto.ExchangeRate ?? (currency?.IsBase == true ? 1m
                : currency is not null && currencies.FirstOrDefault(x => x.IsBase) is { } baseCurrency
                    ? await Currencies.CurrencyService.RateOnAsync(db, currency.Id, baseCurrency.Id, day, ct).ConfigureAwait(false) : null);
            if (currency is null)
            {
                errors[$"{at}.currencyId"] = "The currency does not exist.";
            }
            else if (exchange is not > 0)
            {
                errors[$"{at}.exchangeRate"] = "A foreign currency needs its exchange rate.";
            }

            var fill = fillOf.GetValueOrDefault(dto.TypeId);
            var (quantity, discount) = (dto.Quantity ?? fill?.DefaultQuantity, dto.Discount ?? fill?.DefaultDiscount);
            CheckFill(errors, at, i, fill, dto, quantity, discount, located);
            if (_mode.GroupSale is not null)
            {
                foreach (var open in (string[])["element", "unit", "location", "vatGroup", "exchangeRate"])
                {
                    errors.Remove($"{at}.{open}");
                }
            }

            decimal price, value, vat;
            if (dto.Price is { } typed)
            {
                price = typed;
                (value, vat) = LineAmounts.Of(typed, discount ?? 0, quantity ?? 0, rate);
            }
            else
            {
                (price, value, vat) = LineAmounts.FromValueWithVat(dto.ValueVat ?? 0, discount ?? 0, quantity ?? 0, rate);
            }

            var x1 = exchange ?? 1;
            var name = dto.Name.Values.Any(n => !string.IsNullOrWhiteSpace(n)) ? new TranslatedText { Values = new(dto.Name, StringComparer.OrdinalIgnoreCase) }
                : dto.ElementName is { Length: > 0 } element ? TranslatedText.English(element) : typeNames[dto.TypeId];
            lines.Add(new Transaction
            {
                IdSup = dto.IdSup,
                TypeId = dto.TypeId, TypeConfId = conf, Name = name, FromId = dto.FromId, FromName = dto.FromName, ToId = dto.ToId, ToName = dto.ToName,
                ElementId = dto.ElementId, ElementName = dto.ElementName, ElementTypeId = dto.ElementTypeId,
                CurrencyId = currency?.Id, CurrencyName = currency?.Name?.In(TranslatedText.DefaultLanguage) ?? currency?.Code, VatGroupId = dto.VatGroupId,
                UnitId = dto.UnitId, UnitName = dto.UnitName ?? (dto.UnitId is { } u && units.TryGetValue(u, out var unit) ? unit.In(TranslatedText.DefaultLanguage) : null),
                Price = price, Discount = discount ?? 0, Quantity = quantity ?? 0, Value = value, Vat = vat, ValueVat = value + vat, ExchangeRate = _mode.GroupSale is null ? x1 : exchange,
                DiscountLcu = (discount ?? 0) * x1, ValueLcu = value * x1, VatLcu = vat * x1, ValueVatLcu = (value + vat) * x1, Debit = dto.Debit, Credit = dto.Credit,
                ReferenceNumber = string.IsNullOrWhiteSpace(dto.ReferenceNumber) ? null : dto.ReferenceNumber.Trim(), ReferenceDocumentTypeId = dto.ReferenceDocumentTypeId,
                Lot = string.IsNullOrWhiteSpace(dto.Lot) ? null : dto.Lot.Trim(), LotExpiryDate = dto.LotExpiryDate,
                // Posting works a calculated line out again, so the mark can't pass a wrong amount.
                Calculation = string.IsNullOrWhiteSpace(dto.Calculation) ? null : dto.Calculation,
                // Set by posting a payment; a reversal carries its original's, so its mirrored scenarios take them back.
                CoveredAmount = _mode.Reversing is null ? null : dto.CoveredAmount,
                ExchangeGainLcu = _mode.Reversing is null ? null : dto.ExchangeGainLcu, ExchangeLossLcu = _mode.Reversing is null ? null : dto.ExchangeLossLcu,
            });
        }

        return errors.Count == 0 ? lines : throw new ValidationException(errors);
    }

    /// <summary>
    /// The line has every field its document type × transaction type needs: 0 typed or chosen, 1 chosen
    /// from the database, 2 not needed. Without a configuration row nothing is required, but no default applies either,
    /// so the quantity and the price (or the value with VAT) must be given. The location is the cost centre side of the
    /// line: its own from / to, or the document's.
    /// </summary>
    private static void CheckFill(Dictionary<string, string> errors, string at, int i, TransactionFill? fill, TransactionDto dto, decimal? quantity, decimal? discount,
        Func<TransactionDto, bool>? located)
    {
        var priced = dto.Price is not null || dto.ValueVat is not null;
        void Need(string field, int? mode, bool chosen, bool typed)
        {
            var missing = mode switch { 1 => !chosen, 0 => !chosen && !typed, _ => false };
            if (missing)
            {
                errors[$"{at}.{field}"] = $"{ErrorCodes.FillError}: line {i + 1} needs its {field}{(mode == 1 ? ", chosen from the list" : string.Empty)}.";
            }
        }

        if (fill is null)
        {
            Need("quantity", 0, quantity is not null, false);
            Need("price", 0, priced, false);
            return;
        }

        Need("vatGroup", fill.VatGroup, dto.VatGroupId is not null, false);
        Need("element", fill.Element, dto.ElementId is not null, !string.IsNullOrWhiteSpace(dto.ElementName));
        Need("unit", fill.Unit, dto.UnitId is not null, !string.IsNullOrWhiteSpace(dto.UnitName));
        if (located is not null)
        {
            if (fill.Location == 1 && !located(dto))
            {
                errors[$"{at}.location"] = $"{ErrorCodes.FillError}: line {i + 1} needs its place: choose it on the line or at the top of the document.";
            }
        }

        Need("price", fill.UnitPriceWithoutVat, priced, priced);
        Need("discount", fill.Discount, discount is not null, discount is not null);
        Need("quantity", fill.Quantity, quantity is not null, quantity is not null);
    }

    /// <summary>The totals per currency: Σ discount × quantity, Σ value, Σ VAT, Σ with VAT, × the rate; each line with its kind's sign (<see cref="LineSigns"/>).</summary>
    private static IEnumerable<DocumentTotal> Totals(IEnumerable<Transaction> lines, LineSigns signs) =>
        lines.GroupBy(l => l.CurrencyId).Select(g =>
        {
            var rate = g.First().ExchangeRate ?? 1;
            var (discount, value, vat) = (g.Sum(l => signs.Of(l) * (l.Discount ?? 0) * (l.Quantity ?? 0)), g.Sum(l => signs.Of(l) * (l.Value ?? 0)), g.Sum(l => signs.Of(l) * (l.Vat ?? 0)));
            return new DocumentTotal
            {
                CurrencyId = g.Key, Discount = discount, Value = value, Vat = vat, ValueVat = value + vat, ExchangeRate = rate,
                DiscountLcu = discount * rate, ValueLcu = value * rate, VatLcu = vat * rate, ValueVatLcu = (value + vat) * rate,
            };
        });

    /// <summary>A part of a line's company-currency amount, to the cent; null stays null.</summary>
    private static decimal? Share(decimal? amount, decimal share) => amount is { } a ? Math.Round(a * share, 2, MidpointRounding.AwayFromZero) : null;

    private static int Line(Transaction t) => int.TryParse(t.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;

    private static TransactionDto ToDto(Transaction t) => new()
    {
        Id = t.Id, OwnerId = t.OwnerId, IdSup = t.IdSup, Active = t.Active, CreatedOn = t.CreatedOn, CreatedBy = t.CreatedBy,
        TypeId = t.TypeId, Code = t.Code, Name = t.Name.Values, Description = t.Description?.Values, IsComposite = t.IsComposite,
        CompanyId = t.CompanyId, TypeConfId = t.TypeConfId, DocumentId = t.DocumentId, FromId = t.FromId, FromName = t.FromName, ToId = t.ToId,
        ToName = t.ToName, ElementId = t.ElementId, ElementName = t.ElementName, CurrencyName = t.CurrencyName, CurrencyId = t.CurrencyId,
        VatGroupId = t.VatGroupId, UnitId = t.UnitId, UnitName = t.UnitName, Price = t.Price, Discount = t.Discount, Quantity = t.Quantity,
        Value = t.Value, Vat = t.Vat, ValueVat = t.ValueVat, ExchangeRate = t.ExchangeRate, DiscountLcu = t.DiscountLcu, ValueLcu = t.ValueLcu,
        VatLcu = t.VatLcu, ValueVatLcu = t.ValueVatLcu, CostLcu = t.CostLcu, CoveredAmount = t.CoveredAmount, ExchangeGainLcu = t.ExchangeGainLcu, ExchangeLossLcu = t.ExchangeLossLcu, Calculation = t.Calculation, Posted = t.Posted, ElementTypeId = t.ElementTypeId, Debit = t.Debit, Credit = t.Credit,
        ReferenceNumber = t.ReferenceNumber, ReferenceDocumentTypeId = t.ReferenceDocumentTypeId, Lot = t.Lot, LotExpiryDate = t.LotExpiryDate,
    };

    private static DocumentTotalDto ToDto(DocumentTotal t) => new()
    {
        Id = t.Id, OwnerId = t.OwnerId, Active = t.Active, CreatedOn = t.CreatedOn, CreatedBy = t.CreatedBy, CompanyId = t.CompanyId, DocumentId = t.DocumentId,
        CurrencyId = t.CurrencyId, Discount = t.Discount, Value = t.Value, Vat = t.Vat, ValueVat = t.ValueVat, ExchangeRate = t.ExchangeRate,
        DiscountLcu = t.DiscountLcu, ValueLcu = t.ValueLcu, VatLcu = t.VatLcu, ValueVatLcu = t.ValueVatLcu,
    };
}
