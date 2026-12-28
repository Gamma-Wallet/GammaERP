using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Units;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Posting;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Migration;

/// <summary>
/// The bills of the system used before, as posted history: each row is a line, the rows of one bill share its key there. They go in posted, with their own
/// numbers and the fiscal codes they were given, and write no entries, balances or stock: the opening balances carry those, so nothing counts twice. The types
/// offered are the invoices (types that hold an open item) and their reversals; which side the partner is on and which line kind takes a product are the type's configuration.
/// </summary>
public sealed class PastDocumentList(ErpDbContext db, RequestContext request, Visibility visibility, CurrencyService currencies) : MigrationList
{
    private const string Bill = nameof(Bill), Type = nameof(Type), BillNumber = "Number", Date = nameof(Date), Due = "Due date", Partner = nameof(Partner), Place = nameof(Place),
        External = "External number", Currency = nameof(Currency), Rate = nameof(Rate), Reverses = nameof(Reverses), Product = nameof(Product), Text = "Description", Unit = nameof(Unit),
        Quantity = nameof(Quantity), Price = nameof(Price), Discount = nameof(Discount), Vat = "VAT", FiscalNumber = "Fiscal number", FiscalHash = "Fiscal hash",
        FiscalCode = "Fiscal code", EInvoice = "E-invoice code", FiscalQr = "Fiscal QR";

    private const string Language = TranslatedText.DefaultLanguage;
    private const int Batch = 400;

    // What a bill's first row says; the other rows leave it empty or repeat it.
    private static readonly string[] Heads = [BillNumber, Date, Due, Partner, Place, External, Currency, Rate, Reverses, FiscalNumber, FiscalHash, FiscalCode, EInvoice, FiscalQr];

    private sealed record Kind(DocumentType Type, bool PartnerFrom, Guid? Category, IReadOnlyList<(TransactionType Type, TransactionTypeConf Conf, Elements Scope)> Lines, HashSet<Guid> VatGroups);

    private sealed record Past(Kind Kind, Document Document, IReadOnlyDictionary<string, string> Head, CurrencyDto Currency, decimal Rate, string? Reverses, List<Transaction> Lines);

    private readonly PostingService _posting = new(db);
    private readonly PostingService.Lookups _lookups = new();
    private readonly Dictionary<(Guid Type, string Bill), Past> _bills = [];
    private readonly Dictionary<(Guid Type, Guid Product), (TransactionType Type, Guid Conf)?> _lineKinds = [];
    private Dictionary<string, Kind> _kinds = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, Partner> _partners = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, Product> _products = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, CostCenter> _places = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, Unit> _units = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<(Guid Type, string Bill), (Guid Id, string? Code)> _known = [];
    private IReadOnlyList<CurrencyDto> _currencies = [];
    private List<VatGroup> _vat = [];
    private CostCenter? _company;

    // The payments brought in from there are another step (PastPaymentList).
    private IQueryable<Document> Bills()
    {
        var payments = PastPaymentList.Of(db).Select(d => d.Id);
        return db.Set<Document>().Where(d => d.ArchiveReference != null && !payments.Contains(d.Id));
    }

    public override async Task<int> CountAsync(CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        return await Bills().AsNoTracking().CountAsync(d => companies.Contains(d.CompanyId), ct).ConfigureAwait(false);
    }

    public override async Task<IReadOnlyList<MigrationColumn>> ColumnsAsync(CancellationToken ct)
    {
        await LoadKindsAsync(ct).ConfigureAwait(false);
        return
        [
            new(Bill, true, "The bill's key in the system used before, the same on each of its lines. A bill comes in once."),
            new(Type, true, Allowed(_kinds.Keys.Order(StringComparer.Ordinal))),
            new(BillNumber, false, "The bill's number, on its first row. The columns of the bill (its date, partner, currency, fiscal codes…) may stay empty on its other rows."),
            new(Date, false, "The bill's date, yyyy-mm-dd, on its first row."), new(Due, false, "The day it fell due, yyyy-mm-dd."),
            new(Partner, false, "The code of the client or supplier, on its first row."), new(Place, false, "The code of the warehouse or place. Empty: the company."),
            new(External, false, "The supplier's own number."), new(Currency, false, "The currency's code. Empty: the company's."),
            new(Rate, false, "One unit of the currency in the company's, needed on another currency."), new(Reverses, false, "On a reversal: the key of the bill it reverses. Empty when that bill is not brought in."),
            new(Product, true, "The product's code."), new(Text, false, "The line's own text. Empty: the product's name."), new(Unit, false, "The unit's code."),
            new(Quantity, true, "How many. A reversal's quantities are above zero too."), new(Price, true, "The price of one, without VAT and before discount."),
            new(Discount, false, "The discount on one, as an amount."), new(Vat, true, $"The rate in percent, or the group: {Allowed((await VatLookups.GroupsAsync(db, visibility, ct).ConfigureAwait(false)).Select(VatLookups.NameOf))}"),
            new(FiscalNumber, false, "The tax authority's number of the bill."), new(FiscalHash, false, "The bill's own fiscal key (IIC, NSLF, huella…)."),
            new(FiscalCode, false, "The code the tax authority gave it (FIC, NIVF, MARK, CSV…)."), new(EInvoice, false, "The e-invoice's code (EIC)."), new(FiscalQr, false, "The text of its fiscal QR code."),
        ];
    }

    public override async Task<IReadOnlyList<Dictionary<string, object?>>> RowsAsync(CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        var bills = await Bills().AsNoTracking().Where(d => companies.Contains(d.CompanyId)).OrderBy(d => d.PostingDate).ThenBy(d => d.Id).ToListAsync(ct).ConfigureAwait(false);
        if (bills.Count == 0)
        {
            return [];
        }

        await PrepareAsync(ct).ConfigureAwait(false);
        var past = Bills().Where(d => companies.Contains(d.CompanyId)).Select(d => (Guid?)d.Id);
        var lines = (await db.Set<Transaction>().AsNoTracking().Where(t => past.Contains(t.DocumentId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(t => t.DocumentId);
        var receipts = (await db.Set<FiscalReceipt>().AsNoTracking().Where(r => r.FiscalProviderId == null && past.Contains(r.DocumentId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(r => r.DocumentId);
        var types = _kinds.Values.ToDictionary(k => k.Type.Id);
        var partners = _partners.Values.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Code);
        var places = _places.Values.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Code);
        var products = _products.Values.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Code);
        var units = _units.Values.DistinctBy(p => p.Id).ToDictionary(p => p.Id, p => p.Code);
        var keys = bills.ToDictionary(b => b.Id, b => b.ArchiveReference);
        var rows = new List<Dictionary<string, object?>>();
        foreach (var bill in bills.Where(b => types.ContainsKey(b.TypeId)))
        {
            var kind = types[bill.TypeId];
            var (partner, place) = kind.PartnerFrom ? (bill.FromId, bill.ToId) : (bill.ToId, bill.FromId);
            var receipt = receipts[bill.Id].FirstOrDefault();
            foreach (var line in lines[bill.Id].OrderBy(l => int.TryParse(l.Code, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue))
            {
                var currency = _currencies.FirstOrDefault(c => c.Id == line.CurrencyId);
                rows.Add(new Dictionary<string, object?>
                {
                    [Bill] = bill.ArchiveReference, [Type] = kind.Type.Code, [BillNumber] = bill.Code, [Date] = bill.PostingDate, [Due] = bill.DueDate,
                    [Partner] = partner is { } p ? partners.GetValueOrDefault(p) : null, [Place] = place is { } c && c != _company!.Id ? places.GetValueOrDefault(c) : null, [External] = bill.ExternalNumber,
                    [Currency] = currency is { IsBase: false } ? currency.Code : null, [Rate] = currency is { IsBase: false } ? line.ExchangeRate : null,
                    [Reverses] = bill.ReversedDocumentId is { } r ? keys.GetValueOrDefault(r) : null, [Product] = line.ElementId is { } e ? products.GetValueOrDefault(e) : null,
                    [Text] = line.ElementName, [Unit] = line.UnitId is { } u ? units.GetValueOrDefault(u) : null, [Quantity] = line.Quantity, [Price] = line.Price,
                    [Discount] = line.Discount is null or 0 ? null : line.Discount, [Vat] = _vat.FirstOrDefault(v => v.Id == line.VatGroupId) is { } vat ? VatLookups.NameOf(vat) : null,
                    [FiscalNumber] = receipt?.InvoiceNumber, [FiscalHash] = receipt?.Hash, [FiscalCode] = receipt?.AuthorityCode, [EInvoice] = receipt?.Eic, [FiscalQr] = receipt?.QrText,
                });
            }
        }

        return rows;
    }

    public override async Task PrepareAsync(CancellationToken ct)
    {
        await LoadKindsAsync(ct).ConfigureAwait(false);
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var settings = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("step", "Documents are made in a company or one of its cost centres, not at the corporate.");
        _company = await db.Set<CostCenter>().AsNoTracking().FirstAsync(c => c.Id == company, ct).ConfigureAwait(false);
        _partners = Index(await db.Set<Partner>().AsNoTracking().Where(p => p.OwnerId == null || nodes.Contains(p.OwnerId.Value)).ToListAsync(ct).ConfigureAwait(false));
        _products = Index(await db.Set<Product>().AsNoTracking().Where(p => p.OwnerId == null || nodes.Contains(p.OwnerId.Value)).ToListAsync(ct).ConfigureAwait(false));
        _places = Index(await db.Set<CostCenter>().AsNoTracking().Where(p => p.OwnerId == null || nodes.Contains(p.OwnerId.Value)).ToListAsync(ct).ConfigureAwait(false));
        _units = Index(await db.Set<Unit>().AsNoTracking().Where(p => p.OwnerId == null || settings.Contains(p.OwnerId.Value)).ToListAsync(ct).ConfigureAwait(false));
        _currencies = await currencies.CurrenciesAsync(Language, ct).ConfigureAwait(false);
        _vat = await VatLookups.GroupsAsync(db, visibility, ct).ConfigureAwait(false);
        _known = (await Bills().AsNoTracking().Where(d => d.CompanyId == company).Select(d => new { d.Id, d.TypeId, d.ArchiveReference, d.Code }).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(d => (d.TypeId, d.ArchiveReference!), d => (d.Id, d.Code));
    }

    public override async Task<bool> SaveAsync(IReadOnlyDictionary<string, string> row, CancellationToken ct)
    {
        var kind = _kinds.GetValueOrDefault(Needed(row, Type)) ?? throw ValidationException.For(Type, $"Takes {Allowed(_kinds.Keys.Order(StringComparer.Ordinal))}.");
        var key = Needed(row, Bill);
        if (_known.TryGetValue((kind.Type.Id, key), out var known))
        {
            throw ValidationException.For(Bill, $"The bill {key} is already in, as {known.Code}.");
        }

        var first = !_bills.TryGetValue((kind.Type.Id, key), out var bill);
        bill ??= Head(kind, key, row);
        if (!first && Heads.FirstOrDefault(h => Cell(row, h) is { } said && said != Cell(bill.Head, h)) is { } other)
        {
            throw ValidationException.For(other, "The rows of one bill say the same here, or leave it empty after the first.");
        }

        var line = await LineAsync(bill, row, ct).ConfigureAwait(false);
        line.Code = (bill.Lines.Count + 1).ToString(CultureInfo.InvariantCulture);
        bill.Lines.Add(line);
        if (first)
        {
            _bills.Add((kind.Type.Id, key), bill);
        }

        return true;
    }

    public override async Task FinishAsync(CancellationToken ct)
    {
        // The id carries the bill's own day, so lists and next/previous keep the bills in their order, before anything made here.
        var sorted = _bills.Values.OrderBy(b => b.Document.PostingDate).ThenBy(b => b.Document.ArchiveReference, StringComparer.Ordinal).ToList();
        foreach (var (bill, i) in sorted.Select((b, i) => (b, i)))
        {
            bill.Document.Id = Guid.CreateVersion7(new DateTimeOffset(bill.Document.PostingDate!.Value.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero).AddMilliseconds(i));
        }

        foreach (var bill in sorted.Where(b => b.Reverses is not null))
        {
            var reversed = bill.Kind.Type.ReversedDocumentTypeId!.Value;
            var original = _bills.TryGetValue((reversed, bill.Reverses!), out var here) ? (here.Document.Id, here.Document.Code) : _known.TryGetValue((reversed, bill.Reverses!), out var before) ? before
                : throw ValidationException.For(Reverses, $"The bill {bill.Document.ArchiveReference} reverses {bill.Reverses}, which is neither in the file nor already in.");
            (bill.Document.ReversedDocumentId, bill.Document.ReversedDocumentCode) = original;
        }

        // The originals before the reversals that point at them.
        foreach (var part in sorted.OrderBy(b => b.Reverses is not null).Chunk(Batch))
        {
            foreach (var bill in part)
            {
                Add(bill);
            }

            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            db.ChangeTracker.Clear();
        }
    }

    private void Add(Past bill)
    {
        var (document, owner) = (bill.Document, bill.Document.OwnerId);
        db.Add(document);
        if (bill.Kind.Category is { } category)
        {
            db.Add(new InterDocumentCategory { ElementId = document.Id, CategoryId = category, OwnerId = owner });
        }

        foreach (var line in bill.Lines)
        {
            line.DocumentId = document.Id;
            db.Add(line);
        }

        decimal Sum(Func<Transaction, decimal?> amount) => bill.Lines.Sum(l => amount(l) ?? 0);
        db.Add(new DocumentTotal
        {
            DocumentId = document.Id, CompanyId = document.CompanyId, OwnerId = owner, CurrencyId = bill.Currency.Id, ExchangeRate = bill.Rate,
            Discount = Sum(l => l.Discount * l.Quantity), Value = Sum(l => l.Value), Vat = Sum(l => l.Vat), ValueVat = Sum(l => l.ValueVat),
            DiscountLcu = Sum(l => l.Discount * l.Quantity) * bill.Rate, ValueLcu = Sum(l => l.ValueLcu), VatLcu = Sum(l => l.VatLcu), ValueVatLcu = Sum(l => l.ValueVatLcu),
        });
        var (number, hash, code, eic, qr) = (Cell(bill.Head, FiscalNumber), Cell(bill.Head, FiscalHash), Cell(bill.Head, FiscalCode), Cell(bill.Head, EInvoice), Cell(bill.Head, FiscalQr));
        if ((number ?? hash ?? code ?? eic ?? qr) is not null)
        {
            db.Add(new FiscalReceipt
            {
                DocumentId = document.Id, TenantId = request.TenantId, OwnerId = document.CompanyId, Operation = bill.Kind.Type.IsReversal ? "Correction" : "Invoice", Status = "Confirmed",
                InvoiceNumber = number, Hash = hash, AuthorityCode = code, Eic = eic, QrText = qr,
            });
        }
    }

    private Past Head(Kind kind, string key, IReadOnlyDictionary<string, string> row)
    {
        var partner = _partners.GetValueOrDefault(Needed(row, Partner)) ?? throw ValidationException.For(Partner, $"There is no {Cell(row, Partner)}.");
        var place = Cell(row, Place) is { } code ? _places.GetValueOrDefault(code) ?? throw ValidationException.For(Place, $"There is no place {code}.") : _company!;
        var currency = Cell(row, Currency) is { } money
            ? _currencies.FirstOrDefault(c => string.Equals(c.Code, money, StringComparison.OrdinalIgnoreCase)) ?? throw ValidationException.For(Currency, $"The company has no currency {money}.")
            : _currencies.FirstOrDefault(c => c.IsBase) ?? throw ValidationException.For(Currency, "is required.");
        var rate = currency.IsBase ? 1 : Number(row, Rate);
        if (rate <= 0)
        {
            throw ValidationException.For(Rate, "A foreign currency needs its exchange rate.");
        }

        var reverses = Cell(row, Reverses);
        if (reverses is not null && !kind.Type.IsReversal)
        {
            throw ValidationException.For(Reverses, "A reversal names the bill it reverses; an invoice names none.");
        }

        var day = Day(row, Date) ?? throw ValidationException.For(Date, "is required.");
        var (from, to) = kind.PartnerFrom ? ((partner.Id, partner.Name), (place.Id, place.Name)) : ((place.Id, place.Name), (partner.Id, partner.Name));
        var external = Cell(row, External);
        return new(kind, new Document
        {
            TypeId = kind.Type.Id, Code = Needed(row, BillNumber), Name = kind.Type.Name, CompanyId = _company!.Id, OwnerId = _company.Id, Posted = true, ArchiveReference = key,
            PostingDate = day, DocumentDate = day, DueDate = Day(row, Due), ExternalNumber = external?[..Math.Min(external.Length, 64)],
            FromId = from.Id, FromName = from.Name.In(Language), ToId = to.Id, ToName = to.Name.In(Language),
        }, row, currency, rate, reverses, []);
    }

    private async Task<Transaction> LineAsync(Past bill, IReadOnlyDictionary<string, string> row, CancellationToken ct)
    {
        var product = _products.GetValueOrDefault(Needed(row, Product)) ?? throw ValidationException.For(Product, $"There is no product {Cell(row, Product)}.");
        var unit = Cell(row, Unit) is { } code ? _units.GetValueOrDefault(code) ?? throw ValidationException.For(Unit, $"There is no unit {code}.") : null;
        var line = await LineKindAsync(bill.Kind, product, ct).ConfigureAwait(false)
            ?? throw ValidationException.For(Product, $"{ErrorCodes.NotConfiguredError}: no line of {bill.Kind.Type.Code} takes the product {product.Code}.");
        var vat = VatOf(bill.Kind, Needed(row, Vat));
        var (quantity, price, discount, rate) = (Number(row, Quantity), Number(row, Price), Cell(row, Discount) is null ? 0 : Number(row, Discount), bill.Rate);
        var (value, tax) = LineAmounts.Of(price, discount, quantity, vat.Rate ?? 0);
        var text = Cell(row, Text) ?? product.Name.In(Language) ?? product.Code!;
        return new Transaction
        {
            TypeId = line.Type.Id, TypeConfId = line.Conf, Name = TranslatedText.English(text), CompanyId = bill.Document.CompanyId, OwnerId = bill.Document.OwnerId, Posted = true,
            ElementId = product.Id, ElementTypeId = product.TypeId, ElementName = text, UnitId = unit?.Id, UnitName = unit?.Name.In(Language), VatGroupId = vat.Id,
            CurrencyId = bill.Currency.Id, CurrencyName = bill.Currency.Name ?? bill.Currency.Code, ExchangeRate = rate, Quantity = quantity, Price = price, Discount = discount,
            Value = value, Vat = tax, ValueVat = value + tax, DiscountLcu = discount * rate, ValueLcu = value * rate, VatLcu = tax * rate, ValueVatLcu = (value + tax) * rate,
        };
    }

    // The type's line kind whose configuration takes the product, as a line written on the screen would be checked.
    private async Task<(TransactionType Type, Guid Conf)?> LineKindAsync(Kind kind, Product product, CancellationToken ct)
    {
        if (_lineKinds.TryGetValue((kind.Type.Id, product.Id), out var known))
        {
            return known;
        }

        (TransactionType, Guid)? found = null;
        foreach (var (type, conf, scope) in kind.Lines)
        {
            if (await _posting.HoldsAsync(scope, product.Id, ct, _lookups).ConfigureAwait(false))
            {
                found = (type, conf.Id);
                break;
            }
        }

        return _lineKinds[(kind.Type.Id, product.Id)] = found;
    }

    private VatGroup VatOf(Kind kind, string said)
    {
        var groups = _vat.Where(v => kind.VatGroups.Count == 0 || kind.VatGroups.Contains(v.Id)).ToList();
        return groups.FirstOrDefault(v => string.Equals(VatLookups.NameOf(v), said, StringComparison.OrdinalIgnoreCase))
            ?? (decimal.TryParse(said, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) ? groups.FirstOrDefault(v => v.Rate == rate) : null)
            ?? throw ValidationException.For(Vat, $"Takes {Allowed(groups.Select(VatLookups.NameOf))}.");
    }

    private static DateOnly? Day(IReadOnlyDictionary<string, string> row, string header) => Cell(row, header) is not { } said ? null
        : DateOnly.TryParseExact(said, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : throw ValidationException.For(header, "is not a date, yyyy-mm-dd.");

    private static Dictionary<string, T> Index<T>(IEnumerable<T> rows)
        where T : Element =>
        new(rows.Where(r => r.Code is not null).GroupBy(r => r.Code!, StringComparer.OrdinalIgnoreCase).Select(g => KeyValuePair.Create(g.Key, g.First())), StringComparer.OrdinalIgnoreCase);

    private async Task LoadKindsAsync(CancellationToken ct)
    {
        if (_kinds.Count > 0)
        {
            return;
        }

        var all = await VatLookups.DocumentTypesAsync(db, visibility, ct).ConfigureAwait(false);
        var open = all.Where(t => t.HoldsOpenItem).Select(t => t.Id).ToHashSet();
        var types = all.Where(t => t.Code is not null && (open.Contains(t.Id) || (t.IsReversal && t.ReversedDocumentTypeId is { } r && open.Contains(r)))).ToList();
        var ids = types.Select(t => t.Id).ToList();
        var partnerTable = db.Model.FindEntityType(typeof(Partner))!.GetTableName();
        var productTable = db.Model.FindEntityType(typeof(Product))!.GetTableName();
        var from = (await (from c in db.Set<DocumentTypeConfFrom>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                           where ids.Contains(c.DocumentTypeId!.Value) && e.Table == partnerTable select c.DocumentTypeId!.Value).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var to = (await (from c in db.Set<DocumentTypeConfTo>().AsNoTracking() join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                         where ids.Contains(c.DocumentTypeId!.Value) && e.Table == partnerTable select c.DocumentTypeId!.Value).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var lines = (await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                            join t in db.Set<TransactionType>().AsNoTracking() on l.TransactionTypeId equals t.Id
                            join c in db.Set<TransactionTypeConf>().AsNoTracking() on (Guid?)t.Id equals c.TransactionTypeId
                            join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                            where l.DocumentTypeId != null && ids.Contains(l.DocumentTypeId.Value) && e.Table == productTable
                            orderby t.SortOrder, t.Code, c.Id
                            select new { Document = l.DocumentTypeId!.Value, Type = t, Conf = c, Scope = e }).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.Document, l => (l.Type, l.Conf, l.Scope));
        var categories = (await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => ids.Contains(l.TypeId)).OrderBy(l => l.Id).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.TypeId, l => (Guid?)l.CategoryId);
        var vat = (await db.Set<InterDocumentTypeVatGroup>().AsNoTracking().Where(l => l.DocumentTypeId != null && l.VatGroupId != null && ids.Contains(l.DocumentTypeId.Value)).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(l => l.DocumentTypeId!.Value, l => l.VatGroupId!.Value);
        _kinds = types.Where(t => from.Contains(t.Id) != to.Contains(t.Id)).GroupBy(t => t.Code!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => new Kind(g.Value, from.Contains(g.Value.Id), categories[g.Value.Id].FirstOrDefault(), [.. lines[g.Value.Id]], [.. vat[g.Value.Id]]), StringComparer.OrdinalIgnoreCase);
    }
}
