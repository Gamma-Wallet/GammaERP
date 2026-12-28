using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Employees;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Calculations;

/// <summary>A kind of line of a document type: its sign in the total and the category of items it takes.</summary>
internal sealed record CalculationKind(Guid Id, string? Code, TranslatedText? Name, int Sign, double Order, IReadOnlyList<Guid> CategoryIds);

/// <summary>An item the lines can have, with every category it is in or under.</summary>
internal sealed record CalculationItem(Guid Id, string? Code, TranslatedText Name, Guid KindId, IReadOnlySet<Guid> Categories);

/// <summary>A line typed on the document: what the formulas start from.</summary>
internal sealed record TypedAmount(Guid ItemId, decimal Amount);

/// <summary>A line worked out: its amount and how, the formula first and then a step a line.</summary>
internal sealed record WorkedOut(CalculationItem Item, CalculationKind Kind, decimal Amount, string Text);

/// <summary>
/// Works out the lines of a document from its type's formulas and the rates in force on its day. It knows nothing of pay, tax or a country: the codes, the rates
/// and the formulas are rows. What is missing (a rate, a detail, an item) refuses the whole calculation and is named; it never counts as zero.
/// </summary>
internal sealed partial class Calculator
{
    /// <summary>The functions of the formulas.</summary>
    public static readonly IReadOnlyDictionary<string, FormulaTakes> Functions = new Dictionary<string, FormulaTakes>
    {
        ["item"] = new(true, 0, 0), ["total"] = new(true, 0, 0), ["rate"] = new(true, 0, 0), ["bands"] = new(true, 1, 1), ["step"] = new(true, 1, 1), ["detail"] = new(true, 0, 0),
        ["min"] = new(false, 1, 20), ["max"] = new(false, 1, 20), ["round"] = new(false, 1, 2),
    };

    private readonly Dictionary<string, (decimal? Value, List<(decimal From, decimal Value)> Bands)> _rates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> _categories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, decimal> _details = new(StringComparer.OrdinalIgnoreCase);
    private readonly DateOnly _day;

    private Calculator(DateOnly day) => _day = day;

    public IReadOnlyList<CalculationKind> Kinds { get; private set; } = [];

    public IReadOnlyList<CalculationItem> Items { get; private set; } = [];

    /// <summary>Every category by its code: what total() can name.</summary>
    public IReadOnlyDictionary<string, Guid> CategoryIds => _categories;

    /// <summary>The categories that hold an item the lines can have, in their order.</summary>
    public IReadOnlyList<ProductCategory> UsedCategories { get; private set; } = [];

    /// <summary>The formula of each item in force on the day, for the employee; one can be put in to be tried.</summary>
    public Dictionary<Guid, CalculationRule> Rules { get; private set; } = [];

    public static async Task<Calculator> ReadAsync(ErpDbContext db, Visibility visibility, Guid documentTypeId, Guid? employeeId, DateOnly day, CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var calculator = new Calculator(day);
        var categories = (await db.Set<ProductCategory>().AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).Where(c => c.OwnerId is null || nodes.Contains(c.OwnerId.Value)).ToDictionary(c => c.Id);
        foreach (var c in categories.Values.Where(c => !string.IsNullOrWhiteSpace(c.Code)))
        {
            calculator._categories.TryAdd(c.Code!, c.Id);
        }

        calculator.Kinds = await KindsAsync(db, documentTypeId, ct).ConfigureAwait(false);
        calculator.Items = await ItemsAsync(db, visibility, calculator.Kinds, categories, ct).ConfigureAwait(false);
        var used = calculator.Items.SelectMany(i => i.Categories).ToHashSet();
        calculator.UsedCategories = [.. categories.Values.Where(c => used.Contains(c.Id) && calculator._categories.ContainsValue(c.Id)).OrderBy(c => c.SortOrder)];

        var rates = (await db.Set<CalculationRate>().AsNoTracking().Where(r => r.ValidFrom <= day).ToListAsync(ct).ConfigureAwait(false))
            .Where(r => r.OwnerId is null || nodes.Contains(r.OwnerId.Value)).GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(r => r.ValidFrom)!).ToList();
        var ids = rates.Select(r => r.Id).ToList();
        var bands = (await db.Set<CalculationRateBand>().AsNoTracking().Where(b => ids.Contains(b.RateId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(b => b.RateId);
        foreach (var rate in rates)
        {
            calculator._rates[rate.Code] = (rate.Value, [.. bands[rate.Id].OrderBy(b => b.FromAmount).Select(b => (b.FromAmount, b.Value))]);
        }

        var employee = employeeId is null ? null : await db.Set<Employee>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == employeeId, ct).ConfigureAwait(false);
        calculator.Rules = InForce((await db.Set<CalculationRule>().AsNoTracking().Where(r => r.DocumentTypeId == documentTypeId && r.ValidFrom <= day).ToListAsync(ct).ConfigureAwait(false))
            .Where(r => r.OwnerId is null || nodes.Contains(r.OwnerId.Value)), employee?.TypeId, day);
        if (employee is not null)
        {
            var properties = await db.Set<EmployeeTypeInfo>().AsNoTracking().Where(p => p.TypeId == employee.TypeId && p.Code != null && p.Kind == PropertyKind.Number)
                .ToDictionaryAsync(p => p.Id, p => p.Code!, ct).ConfigureAwait(false);
            foreach (var value in await db.Set<EmployeeInfo>().AsNoTracking().Where(v => v.ElementId == employee.Id && properties.Keys.Contains(v.TypeInfoId)).ToListAsync(ct).ConfigureAwait(false))
            {
                if (Number(value.Value) is { } number)
                {
                    calculator._details[properties[value.TypeInfoId]] = number;
                }
            }
        }

        return calculator;
    }

    /// <summary>
    /// The lines the formulas make from the typed ones, in the order of their kinds and of the formulas. An item that was typed keeps what was typed; one that
    /// comes to 0 makes no line.
    /// </summary>
    public IReadOnlyList<WorkedOut> Run(IReadOnlyList<TypedAmount> typed)
    {
        var known = typed.GroupBy(t => t.ItemId).ToDictionary(g => g.Key, g => g.Sum(t => t.Amount));
        var worked = new Dictionary<Guid, WorkedOut>();
        var open = new List<Guid>();
        var kinds = Kinds.ToDictionary(k => k.Id);
        var items = Items.ToDictionary(i => i.Id);
        var byCode = Items.Where(i => i.Code is not null).GroupBy(i => i.Code!, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        decimal Of(CalculationItem item) => known.TryGetValue(item.Id, out var amount) ? amount : Rules.ContainsKey(item.Id) ? Work(item).Amount : 0;

        WorkedOut Work(CalculationItem item)
        {
            if (worked.TryGetValue(item.Id, out var done))
            {
                return done;
            }

            if (open.Contains(item.Id))
            {
                throw Refused($"The formula of {item.Code} needs itself.");
            }

            open.Add(item.Id);
            var rule = Rules[item.Id];
            var steps = new List<string>();
            var value = Formula.Evaluate(rule.Formula!, new FormulaFunctions(Functions, (name, code, amounts) =>
            {
                var (result, how) = name switch
                {
                    "item" => (Of(byCode.GetValueOrDefault(code!) ?? throw Refused($"There is no pay item {code}.")), null),
                    "total" => (_categories.TryGetValue(code!, out var category) ? Items.Where(i => i.Categories.Contains(category)).Sum(Of) : throw Refused($"There is no category {code}."), null),
                    "rate" => (Rate(code!), null),
                    "bands" => Bands(code!, amounts[0]),
                    "step" => (Step(code!, amounts[0]), null),
                    "detail" => (_details.TryGetValue(code!, out var detail) ? detail : throw Refused($"The employee has no number in the detail {code}."), null),
                    "min" => (amounts.Min(), null),
                    "max" => (amounts.Max(), null),
                    _ => (Round(amounts[0], amounts.Count > 1 ? amounts[1] : 2), (string?)null),
                };
                var step = $"{name}({string.Join("; ", (code is null ? [] : new[] { code }).Concat(amounts.Select(N)))}) = {(how is null ? "" : how + " = ")}{N(result)}";
                if (!steps.Contains(step))
                {
                    steps.Add(step);
                }

                return result;
            }));
            value = Round(value, 2);
            if (value < 0)
            {
                throw Refused($"The formula of {item.Code} gives {N(value)}, below 0: use max(0; …).");
            }

            open.Remove(item.Id);
            return worked[item.Id] = new WorkedOut(item, kinds[rule.TransactionTypeId], value, string.Join('\n', [rule.Formula!.Trim(), .. steps, $"= {N(value)}"]));
        }

        foreach (var id in Rules.Keys.Where(id => !known.ContainsKey(id) && items.ContainsKey(id)).ToList())
        {
            Work(items[id]);
        }

        return [.. worked.Values.Where(w => w.Amount != 0).OrderBy(w => w.Kind.Order).ThenBy(w => Rules[w.Item.Id].SortOrder).ThenBy(w => w.Item.Code)];
    }

    /// <summary>The formula of each item in force on a day: the latest one, the employee type's own before everyone's. An empty one leaves its item out.</summary>
    public static Dictionary<Guid, CalculationRule> InForce(IEnumerable<CalculationRule> rules, Guid? employeeTypeId, DateOnly day) =>
        rules.Where(r => r.ValidFrom <= day && (r.EmployeeTypeId is null || r.EmployeeTypeId == employeeTypeId))
            .GroupBy(r => r.ProductId).Select(g => g.OrderByDescending(r => r.EmployeeTypeId is not null).ThenByDescending(r => r.ValidFrom).First())
            .Where(r => !string.IsNullOrWhiteSpace(r.Formula)).ToDictionary(r => r.ProductId);

    /// <summary>What a formula names: the items and categories it needs worked out first.</summary>
    public static IReadOnlyList<(string Function, string Code)> Named(string formula) =>
        [.. NamedCodes().Matches(formula).Select(m => (m.Groups[1].Value, m.Groups[2].Value.Trim()))];

    /// <summary>Reads a formula through without any amount: its writing, its functions and how many amounts each takes.</summary>
    public static void Check(string formula) => Formula.Evaluate(formula, new FormulaFunctions(Functions, (_, _, _) => 1, Trying: true));

    /// <summary>The kinds of line of a document type, in their order: earnings, then deductions, then what stays out of the total.</summary>
    public static async Task<IReadOnlyList<CalculationKind>> KindsAsync(ErpDbContext db, Guid documentTypeId, CancellationToken ct)
    {
        var products = db.Model.FindEntityType(typeof(Product))!.GetTableName();
        var rows = await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                          join t in db.Set<TransactionType>().AsNoTracking() on l.TransactionTypeId equals t.Id
                          join c in db.Set<TransactionTypeConf>().AsNoTracking() on (Guid?)t.Id equals c.TransactionTypeId
                          join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                          where l.DocumentTypeId == documentTypeId && e.Table == products && e.CategoryId != null
                          select new { t.Id, t.Code, t.Name, Sign = l.TotalSign ?? 1, Category = e.CategoryId!.Value }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.GroupBy(r => r.Id).Select(g => new CalculationKind(g.Key, g.First().Code, g.First().Name, Math.Sign(g.First().Sign),
            g.First().Sign > 0 ? 0 : g.First().Sign < 0 ? 1 : 2, [.. g.Select(r => r.Category).Distinct()])).OrderBy(k => k.Order)];
    }

    private static async Task<IReadOnlyList<CalculationItem>> ItemsAsync(ErpDbContext db, Visibility visibility, IReadOnlyList<CalculationKind> kinds, Dictionary<Guid, ProductCategory> categories, CancellationToken ct)
    {
        IEnumerable<Guid> Up(Guid id)
        {
            var seen = new HashSet<Guid>();
            for (Guid? at = id; at is { } c && seen.Add(c); at = categories.GetValueOrDefault(c)?.IdSup)
            {
                yield return c;
            }
        }

        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        nodes.UnionWith(await visibility.NodesAsync(ct).ConfigureAwait(false));
        var held = categories.Keys.Where(c => Up(c).Any(u => kinds.Any(k => k.CategoryIds.Contains(u)))).ToList();
        var links = await db.Set<InterProductCategory>().AsNoTracking().Where(l => held.Contains(l.CategoryId)).ToListAsync(ct).ConfigureAwait(false);
        var ids = links.Select(l => l.ElementId).Distinct().ToList();
        var products = await db.Set<Product>().AsNoTracking().Where(p => ids.Contains(p.Id) && (p.OwnerId == null || nodes.Contains(p.OwnerId.Value))).ToListAsync(ct).ConfigureAwait(false);
        return [.. products.Select(p =>
        {
            var all = links.Where(l => l.ElementId == p.Id).SelectMany(l => Up(l.CategoryId)).ToHashSet();
            return new CalculationItem(p.Id, p.Code, p.Name, kinds.First(k => k.CategoryIds.Any(all.Contains)).Id, all);
        }).OrderBy(i => i.Code)];
    }

    private (decimal? Value, List<(decimal From, decimal Value)> Bands) RateNow(string code) =>
        _rates.TryGetValue(code, out var rate) ? rate : throw Refused($"There is no rate {code} in force on {_day:yyyy-MM-dd}.");

    private decimal Rate(string code) => RateNow(code).Value ?? throw Refused($"The rate {code} has bands: use bands({code}; …) or step({code}; …).");

    private List<(decimal From, decimal Value)> BandsOf(string code) => RateNow(code).Bands is { Count: > 0 } bands ? bands : throw Refused($"The rate {code} has no bands: use rate({code}).");

    /// <summary>Each part of the amount at its own band's percent, added up.</summary>
    private (decimal, string?) Bands(string code, decimal amount)
    {
        var bands = BandsOf(code);
        var (sum, parts) = (0m, new List<string>());
        for (var i = 0; i < bands.Count && amount > bands[i].From; i++)
        {
            var part = (i + 1 < bands.Count ? Math.Min(amount, bands[i + 1].From) : amount) - bands[i].From;
            sum += part * bands[i].Value / 100;
            parts.Add($"{N(part)} × {N(bands[i].Value)}%");
        }

        return (sum, parts.Count == 0 ? null : string.Join(" + ", parts));
    }

    /// <summary>The value of the band the amount falls in; below the first band, the first one's.</summary>
    private decimal Step(string code, decimal amount)
    {
        var bands = BandsOf(code);
        return bands.Where(b => b.From <= amount).Select(b => (decimal?)b.Value).LastOrDefault() ?? bands[0].Value;
    }

    private static decimal Round(decimal value, decimal places) =>
        places is >= 0 and <= 6 ? Math.Round(value, (int)places, MidpointRounding.AwayFromZero) : throw Refused("round takes 0 to 6 decimals.");

    /// <summary>A number of an employee's details, however it was saved.</summary>
    private static decimal? Number(JsonNode? value) => value is JsonValue v && v.GetValueKind() is JsonValueKind.Number or JsonValueKind.String
        && decimal.TryParse(value.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string N(decimal value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    internal static ValidationException Refused(string why) => ValidationException.For("calculation", $"{ErrorCodes.NotConfiguredError}: {why}");

    [GeneratedRegex(@"\b(item|total|rate|bands|step|detail)\s*\(\s*([^;()]+)")]
    private static partial Regex NamedCodes();
}
