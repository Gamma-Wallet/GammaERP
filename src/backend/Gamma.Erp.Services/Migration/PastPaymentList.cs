using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Migration;

/// <summary>
/// The cash and bank payments of the system used before, as posted history: each row is a line, the rows of one payment share its key there. A line may name the
/// old bill it covered. They write no entries and no balances: the opening balances carry those, so nothing counts twice. The types offered are those that pay
/// open items, with a cost centre on one side; the lines they take and the categories they are listed in are the type's configuration.
/// </summary>
public sealed class PastPaymentList(ErpDbContext db, Visibility visibility, CurrencyService currencies) : MigrationList
{
    private const string Payment = nameof(Payment), Type = nameof(Type), Category = nameof(Category), PaymentNumber = "Number", Date = nameof(Date), Place = nameof(Place), Note = nameof(Note),
        Kind = nameof(Kind), Code = nameof(Code), Text = "Description", Currency = nameof(Currency), Rate = nameof(Rate), Amount = nameof(Amount), Covers = nameof(Covers);

    private const string Language = TranslatedText.DefaultLanguage;
    private const int Batch = 400;

    // What a payment's first row says; the other rows leave it empty or repeat it.
    private static readonly string[] Heads = [Category, PaymentNumber, Date, Place, Note];

    private sealed record Line(TransactionType Type, Guid Conf, string Table);

    private sealed record Payable(DocumentType Type, bool PlaceFrom, IReadOnlyDictionary<string, Guid> Categories, IReadOnlyDictionary<string, Line> Lines);

    private sealed record Found(Guid Id, string? Code, Guid? TypeId, string? Name);

    private sealed record OldBill(Guid Id, Guid TypeId, string? Code, decimal Rate);

    private sealed record Past(Payable Kind, Document Document, Guid Category, IReadOnlyDictionary<string, string> Head, List<Transaction> Lines, HashSet<Guid> Bills);

    private readonly Dictionary<(Guid Type, string Payment), Past> _payments = [];
    private readonly Dictionary<string, ILookup<string, Found>> _elements = [];
    private Dictionary<string, Payable> _kinds = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, CostCenter> _places = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<(Guid Type, string Payment), string?> _known = [];
    private ILookup<string, OldBill> _bills = Array.Empty<OldBill>().ToLookup(_ => string.Empty);
    private IReadOnlyList<CurrencyDto> _currencies = [];
    private CostCenter? _company;

    /// <summary>The documents of the system used before that are payments; the others there are bills.</summary>
    public static IQueryable<Document> Of(ErpDbContext db) =>
        db.Set<Document>().Where(d => d.ArchiveReference != null && db.Set<DocumentType>().Any(t => t.Id == d.TypeId && t.PaysOpenItems));

    public override async Task<int> CountAsync(CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        return await Of(db).AsNoTracking().CountAsync(d => companies.Contains(d.CompanyId), ct).ConfigureAwait(false);
    }

    public override async Task<IReadOnlyList<MigrationColumn>> ColumnsAsync(CancellationToken ct)
    {
        await LoadKindsAsync(ct).ConfigureAwait(false);
        return
        [
            new(Payment, true, "The payment's key in the system used before, the same on each of its lines. A payment comes in once."),
            new(Type, true, Allowed(_kinds.Keys.Order(StringComparer.Ordinal))),
            new(Category, false, $"The category it is listed in, on its first row: {Allowed(_kinds.Values.SelectMany(k => k.Categories.Keys).Order(StringComparer.Ordinal))}. Empty when its type has only one."),
            new(PaymentNumber, false, "The payment's number, on its first row. The columns of the payment (category, number, date, place, note) may stay empty on its other rows."),
            new(Date, false, "The payment's date, yyyy-mm-dd, on its first row."), new(Place, false, "The code of the cash desk or bank. Empty: the company, for a settlement that moved no money."),
            new(Note, false, "The payment's own text."), new(Kind, true, $"What the line is on: {Allowed(_kinds.Values.SelectMany(k => k.Lines.Keys).Order(StringComparer.Ordinal))}"),
            new(Code, true, "The code of the client, supplier, account, staff member, bank or cash desk."), new(Text, false, "The line's own text. Empty: the name of what it is on."),
            new(Currency, false, "The currency's code. Empty: the company's."), new(Rate, false, "One unit of the currency in the company's, needed on another currency."),
            new(Amount, true, "The amount, in the line's currency. Below zero when it takes from the payment, as a reversed bill does."),
            new(Covers, false, "The key of the old bill the line covered. Empty when it covered none."),
        ];
    }

    public override async Task<IReadOnlyList<Dictionary<string, object?>>> RowsAsync(CancellationToken ct)
    {
        await PrepareAsync(ct).ConfigureAwait(false);
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        var payments = await Of(db).AsNoTracking().Where(d => companies.Contains(d.CompanyId)).OrderBy(d => d.PostingDate).ThenBy(d => d.Id).ToListAsync(ct).ConfigureAwait(false);
        var past = Of(db).Where(d => companies.Contains(d.CompanyId)).Select(d => (Guid?)d.Id);
        var lines = (await db.Set<Transaction>().AsNoTracking().Where(t => past.Contains(t.DocumentId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(t => t.DocumentId);
        var categories = (await db.Set<InterDocumentCategory>().AsNoTracking().Where(l => past.Contains(l.ElementId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => (Guid?)l.ElementId, l => l.CategoryId);
        var kinds = _kinds.Values.ToDictionary(k => k.Type.Id);
        var places = _places.Values.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Code);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var payment in payments.Where(p => kinds.ContainsKey(p.TypeId)))
        {
            var kind = kinds[payment.TypeId];
            var place = kind.PlaceFrom ? payment.FromId : payment.ToId;
            foreach (var line in lines[payment.Id].OrderBy(l => int.TryParse(l.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue))
            {
                var currency = _currencies.FirstOrDefault(c => c.Id == line.CurrencyId);
                var (name, scope) = kind.Lines.FirstOrDefault(l => l.Value.Type.Id == line.TypeId);
                rows.Add(new Dictionary<string, object?>
                {
                    [Payment] = payment.ArchiveReference, [Type] = kind.Type.Code, [Category] = kind.Categories.FirstOrDefault(c => categories[payment.Id].Contains(c.Value)).Key,
                    [PaymentNumber] = payment.Code, [Date] = payment.PostingDate, [Place] = place is { } p && p != _company!.Id ? places.GetValueOrDefault(p) : null, [Note] = payment.Description?.In(Language),
                    [Kind] = name, [Code] = scope is null ? null : (await ElementsAsync(scope.Table, ct).ConfigureAwait(false)).SelectMany(g => g).FirstOrDefault(e => e.Id == line.ElementId)?.Code, [Text] = line.ElementName,
                    [Currency] = currency is { IsBase: false } ? currency.Code : null, [Rate] = currency is { IsBase: false } ? line.ExchangeRate : null, [Amount] = line.ValueVat,
                    [Covers] = line.ReferenceNumber is null ? null : line.Description?.In(Language),
                });
            }
        }

        return rows;
    }

    public override async Task PrepareAsync(CancellationToken ct)
    {
        await LoadKindsAsync(ct).ConfigureAwait(false);
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("step", "Documents are made in a company or one of its cost centres, not at the corporate.");
        _company = await db.Set<CostCenter>().AsNoTracking().FirstAsync(c => c.Id == company, ct).ConfigureAwait(false);
        _places = (await db.Set<CostCenter>().AsNoTracking().Where(p => p.Code != null && (p.OwnerId == null || nodes.Contains(p.OwnerId.Value))).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(p => p.Code!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        _currencies = await currencies.CurrenciesAsync(Language, ct).ConfigureAwait(false);
        _known = (await Of(db).AsNoTracking().Where(d => d.CompanyId == company).Select(d => new { d.TypeId, d.ArchiveReference, d.Code }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(d => (d.TypeId, d.ArchiveReference!), d => d.Code);
        var payments = Of(db).Select(d => d.Id);
        var bills = await db.Set<Document>().AsNoTracking().Where(d => d.CompanyId == company && d.ArchiveReference != null && !payments.Contains(d.Id))
            .Select(d => new { d.Id, d.TypeId, d.Code, d.ArchiveReference, Rate = db.Set<DocumentTotal>().Where(t => t.DocumentId == d.Id).Select(t => t.ExchangeRate).FirstOrDefault() }).ToListAsync(ct).ConfigureAwait(false);
        _bills = bills.ToLookup(b => b.ArchiveReference!, b => new OldBill(b.Id, b.TypeId, b.Code, b.Rate is > 0 ? b.Rate.Value : 1), StringComparer.Ordinal);
    }

    public override async Task<bool> SaveAsync(IReadOnlyDictionary<string, string> row, CancellationToken ct)
    {
        var kind = _kinds.GetValueOrDefault(Needed(row, Type)) ?? throw ValidationException.For(Type, $"Takes {Allowed(_kinds.Keys.Order(StringComparer.Ordinal))}.");
        var key = Needed(row, Payment);
        if (_known.TryGetValue((kind.Type.Id, key), out var known))
        {
            throw ValidationException.For(Payment, $"The payment {key} is already in, as {known}.");
        }

        var first = !_payments.TryGetValue((kind.Type.Id, key), out var payment);
        payment ??= Head(kind, key, row);
        if (!first && Heads.FirstOrDefault(h => Cell(row, h) is { } said && said != Cell(payment.Head, h)) is { } other)
        {
            throw ValidationException.For(other, "The rows of one payment say the same here, or leave it empty after the first.");
        }

        var line = await LineAsync(payment, row, ct).ConfigureAwait(false);
        line.Code = (payment.Lines.Count + 1).ToString(CultureInfo.InvariantCulture);
        payment.Lines.Add(line);
        if (first)
        {
            _payments.Add((kind.Type.Id, key), payment);
        }

        return true;
    }

    public override async Task FinishAsync(CancellationToken ct)
    {
        // The id carries the payment's own day, so lists and next/previous keep the payments in their order, before anything made here.
        var sorted = _payments.Values.OrderBy(p => p.Document.PostingDate).ThenBy(p => p.Document.ArchiveReference, StringComparer.Ordinal).ToList();
        foreach (var (payment, i) in sorted.Select((p, i) => (p, i)))
        {
            payment.Document.Id = Guid.CreateVersion7(new DateTimeOffset(payment.Document.PostingDate!.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMilliseconds(i));
        }

        foreach (var part in sorted.Chunk(Batch))
        {
            foreach (var payment in part)
            {
                Add(payment);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            db.ChangeTracker.Clear();
        }
    }

    private void Add(Past payment)
    {
        var (document, owner) = (payment.Document, payment.Document.OwnerId);
        db.Add(document);
        db.Add(new InterDocumentCategory { ElementId = document.Id, CategoryId = payment.Category, OwnerId = owner });
        foreach (var line in payment.Lines)
        {
            line.DocumentId = document.Id;
            db.Add(line);
        }

        foreach (var bill in payment.Bills)
        {
            db.Add(new InterDocumentDocument { Document1Id = bill, Document2Id = document.Id, OwnerId = owner });
        }

        foreach (var total in payment.Lines.GroupBy(l => (l.CurrencyId, l.ExchangeRate)))
        {
            var (value, valueLcu) = (total.Sum(l => l.Value), total.Sum(l => l.ValueLcu));
            db.Add(new DocumentTotal
            {
                DocumentId = document.Id, CompanyId = document.CompanyId, OwnerId = owner, CurrencyId = total.Key.CurrencyId, ExchangeRate = total.Key.ExchangeRate,
                Discount = 0, Value = value, Vat = 0, ValueVat = value, DiscountLcu = 0, ValueLcu = valueLcu, VatLcu = 0, ValueVatLcu = valueLcu,
            });
        }
    }

    private Past Head(Payable kind, string key, IReadOnlyDictionary<string, string> row)
    {
        var said = Cell(row, Category);
        var category = said is null && kind.Categories.Count == 1 ? kind.Categories.Values.First()
            : kind.Categories.TryGetValue(said ?? string.Empty, out var named) ? named : throw ValidationException.For(Category, $"Takes {Allowed(kind.Categories.Keys.Order(StringComparer.Ordinal))}.");
        var place = Cell(row, Place) is { } code ? _places.GetValueOrDefault(code) ?? throw ValidationException.For(Place, $"There is no place {code}.") : _company!;
        var day = DateOnly.TryParseExact(Needed(row, Date), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : throw ValidationException.For(Date, "is not a date, yyyy-mm-dd.");
        var document = new Document
        {
            TypeId = kind.Type.Id, Code = Needed(row, PaymentNumber), Name = kind.Type.Name, CompanyId = _company!.Id, OwnerId = _company.Id, Posted = true, ArchiveReference = key,
            PostingDate = day, DocumentDate = day, Description = Cell(row, Note) is { } note ? TranslatedText.English(note) : null,
        };
        if (kind.PlaceFrom)
        {
            (document.FromId, document.FromName) = (place.Id, place.Name.In(Language));
        }
        else
        {
            (document.ToId, document.ToName) = (place.Id, place.Name.In(Language));
        }

        return new(kind, document, category, row, [], []);
    }

    private async Task<Transaction> LineAsync(Past payment, IReadOnlyDictionary<string, string> row, CancellationToken ct)
    {
        var scope = payment.Kind.Lines.GetValueOrDefault(Needed(row, Kind)) ?? throw ValidationException.For(Kind, $"Takes {Allowed(payment.Kind.Lines.Keys.Order(StringComparer.Ordinal))}.");
        var code = Needed(row, Code);
        var element = (await ElementsAsync(scope.Table, ct).ConfigureAwait(false))[code.ToUpperInvariant()].ToList() switch
        {
            [] => throw ValidationException.For(Code, $"There is no {code}."),
            [var one] => one,
            var several => throw ValidationException.For(Code, $"Several rows answer to {code}: give the code of one of them ({string.Join(", ", several.Select(r => r.Code))})."),
        };
        var currency = Cell(row, Currency) is { } money
            ? _currencies.FirstOrDefault(c => string.Equals(c.Code, money, StringComparison.OrdinalIgnoreCase)) ?? throw ValidationException.For(Currency, $"The company has no currency {money}.")
            : _currencies.FirstOrDefault(c => c.IsBase) ?? throw ValidationException.For(Currency, "is required.");
        var rate = currency.IsBase ? 1 : Number(row, Rate);
        if (rate <= 0)
        {
            throw ValidationException.For(Rate, "A foreign currency needs its exchange rate.");
        }

        var amount = Number(row, Amount);
        var bill = Cell(row, Covers) is not { } covers ? null : _bills[covers].ToList() switch
        {
            [var one] => one,
            [] => throw ValidationException.For(Covers, $"The old bill {covers} is not in. Bring the bills in first."),
            _ => throw ValidationException.For(Covers, $"Several old bills have the key {covers}."),
        };

        // The first client or supplier paid or paying stands on the document's other side; with none, the name of what the first line is on.
        var document = payment.Document;
        var isPartner = scope.Table == db.Model.FindEntityType(typeof(Partner))!.GetTableName();
        if (payment.Kind.PlaceFrom ? document.ToId is null && (isPartner || document.ToName is null) : document.FromId is null && (isPartner || document.FromName is null))
        {
            var side = (isPartner ? element.Id : (Guid?)null, element.Name);
            if (payment.Kind.PlaceFrom)
            {
                (document.ToId, document.ToName) = side;
            }
            else
            {
                (document.FromId, document.FromName) = side;
            }
        }

        if (bill is not null)
        {
            payment.Bills.Add(bill.Id);
        }

        var text = Cell(row, Text) ?? element.Name ?? element.Code!;
        return new Transaction
        {
            TypeId = scope.Type.Id, TypeConfId = scope.Conf, Name = TranslatedText.English(text), CompanyId = document.CompanyId, OwnerId = document.OwnerId, Posted = true, ElementId = element.Id,
            ElementTypeId = element.TypeId, ElementName = text, CurrencyId = currency.Id, CurrencyName = currency.Name ?? currency.Code, ExchangeRate = rate, Quantity = 1, Price = amount, Discount = 0,
            Value = amount, Vat = 0, ValueVat = amount, DiscountLcu = 0, ValueLcu = amount * rate, VatLcu = 0, ValueVatLcu = amount * rate,
            // The bill's own key too: two bills of a supplier can carry one number, and one payment can cover both.
            Description = bill is null ? null : TranslatedText.English(Needed(row, Covers)), ReferenceNumber = bill?.Code, ReferenceDocumentTypeId = bill?.TypeId, CoveredAmount = bill is null ? null : amount * rate / bill.Rate,
        };
    }

    /// <summary>The rows of a table a line may name, by code; each table read once.</summary>
    private async Task<ILookup<string, Found>> ElementsAsync(string table, CancellationToken ct)
    {
        if (_elements.TryGetValue(table, out var known))
        {
            return known;
        }

        var nodes = (await visibility.NodesAsync(ct).ConfigureAwait(false)).ToArray();
        var settings = (await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false)).ToArray();
        // What a line is on is named in the company's own language, as on a document written there.
        var own = await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false);
        var entity = db.Model.GetEntityTypes().First(e => e.GetTableName() == table);
        var name = entity.FindProperty("Name") is { } property && property.GetColumnType() == "jsonb" ? $"COALESCE(NULLIF(\"{property.GetColumnName()}\" ->> {{2}}, ''), \"{property.GetColumnName()}\" ->> '{Language}')" : "{2}";
        var sql = $"SELECT id, code, type_id, {name} AS name FROM \"{entity.GetSchema()}\".\"{table}\" WHERE active AND code IS NOT NULL AND (owner_id IS NULL OR owner_id = ANY({{0}}) OR owner_id = ANY({{1}}))";
        var rows = await db.Database.SqlQueryRaw<Found>(sql, nodes, settings, own).ToListAsync(ct).ConfigureAwait(false);
        return _elements[table] = rows.ToLookup(r => r.Code!.ToUpperInvariant());
    }

    private async Task LoadKindsAsync(CancellationToken ct)
    {
        if (_kinds.Count > 0)
        {
            return;
        }

        var types = (await VatLookups.DocumentTypesAsync(db, visibility, ct).ConfigureAwait(false)).Where(t => t is { Code: not null, PaysOpenItems: true, IsReversal: false, IdSup: null }).ToList();
        var ids = types.Select(t => t.Id).ToList();
        var placeTable = db.Model.FindEntityType(typeof(CostCenter))!.GetTableName();
        var from = (await (from c in db.Set<DocumentTypeConfFrom>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                           where ids.Contains(c.DocumentTypeId!.Value) && e.Table == placeTable select c.DocumentTypeId!.Value).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var to = (await (from c in db.Set<DocumentTypeConfTo>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                         where ids.Contains(c.DocumentTypeId!.Value) && e.Table == placeTable select c.DocumentTypeId!.Value).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var lines = (await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                            join t in db.Set<TransactionType>().AsNoTracking() on l.TransactionTypeId equals t.Id
                            join c in db.Set<TransactionTypeConf>().AsNoTracking() on (Guid?)t.Id equals c.TransactionTypeId
                            join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                            where l.DocumentTypeId != null && ids.Contains(l.DocumentTypeId.Value) && t.Code != null && e.Table != null
                            orderby c.Id
                            select new { Document = l.DocumentTypeId!.Value, Type = t, Conf = c.Id, e.Table }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.Document);
        var categories = (await (from l in db.Set<InterDocumentTypeCategory>().AsNoTracking() join c in db.Set<DocumentCategory>().AsNoTracking() on l.CategoryId equals c.Id
                                 where ids.Contains(l.TypeId) && c.Code != null select new { l.TypeId, c.Code, c.Id }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.TypeId);
        _kinds = types.Where(t => from.Contains(t.Id) != to.Contains(t.Id) && categories[t.Id].Any()).GroupBy(t => t.Code!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g =>
        {
            var type = g.First();
            return new Payable(type, from.Contains(type.Id),
                categories[type.Id].GroupBy(c => c.Code!, StringComparer.OrdinalIgnoreCase).ToDictionary(c => c.Key, c => c.First().Id, StringComparer.OrdinalIgnoreCase),
                lines[type.Id].GroupBy(l => l.Type.Code!, StringComparer.OrdinalIgnoreCase).ToDictionary(l => l.Key, l => new Line(l.First().Type, l.First().Conf, l.First().Table!), StringComparer.OrdinalIgnoreCase));
        }, StringComparer.OrdinalIgnoreCase);
    }
}
