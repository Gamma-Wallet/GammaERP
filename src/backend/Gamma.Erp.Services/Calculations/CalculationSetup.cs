using System.Text.RegularExpressions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Employees;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Payroll;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Calculations;

/// <summary>One band of a rate: from this amount on.</summary>
public sealed record CalculationBandDto(decimal FromAmount, decimal Value);

/// <summary>A rate from a day on: one value, or bands. In force: the latest of its code on or before the day asked.</summary>
public sealed record CalculationRateDto(Guid Id, string Code, string Name, DateOnly ValidFrom, decimal? Value, IReadOnlyList<CalculationBandDto> Bands, bool InForce);

/// <summary>A formula from a day on; an empty one: the item is no longer worked out from that day.</summary>
public sealed record CalculationRuleDto(Guid Id, Guid ItemId, Guid? EmployeeTypeId, DateOnly ValidFrom, string? Formula, double SortOrder, bool InForce);

/// <summary>An item a formula can work out, with the kind of line it makes and that kind's sign in the total.</summary>
public sealed record CalculationItemDto(Guid Id, string? Code, string Name, Guid KindId, string KindName, int Sign);

/// <summary>A code and what it is called: a category total() takes, a detail detail() reads.</summary>
public sealed record CalculationNameDto(string Code, string Name);

public sealed record CalculationTypeDto(Guid Id, string Name);

/// <summary>Everything the formulas of a document type are set up with, and every rate and formula there was, is and will be, the newest first.</summary>
public sealed record CalculationSetupDto(Guid DocumentTypeId, string DocumentTypeName, DateOnly Day, string? Currency, IReadOnlyList<CalculationRateDto> Rates, IReadOnlyList<CalculationRuleDto> Rules,
    IReadOnlyList<CalculationItemDto> Items, IReadOnlyList<CalculationNameDto> Categories, IReadOnlyList<CalculationNameDto> Details, IReadOnlyList<CalculationTypeDto> EmployeeTypes,
    IReadOnlyList<PayEmployeeDto> Employees);

/// <summary>A rate to save from a day on: a value, or bands of which the first starts at 0.</summary>
public sealed record SaveCalculationRateRequest(string Code, string? Name, DateOnly ValidFrom, decimal? Value, IReadOnlyList<CalculationBandDto>? Bands);

/// <summary>A formula to save from a day on, for everyone or for one type of employee; without a formula the item is no longer worked out from that day.</summary>
public sealed record SaveCalculationRuleRequest(Guid ItemId, Guid? EmployeeTypeId, DateOnly ValidFrom, string? Formula, double? SortOrder);

public sealed record CalculationSavedDto(Guid Id);

/// <summary>An amount typed to try the formulas on.</summary>
public sealed record TriedAmount(Guid ItemId, decimal Amount);

/// <summary>A formula not saved yet, tried in the place of the item's own.</summary>
public sealed record TriedFormula(Guid ItemId, string Formula);

public sealed record TryCalculationRequest(DateOnly Day, Guid? EmployeeId, IReadOnlyList<TriedAmount> Amounts, TriedFormula? Formula);

/// <summary>A line of a trial; how it was worked out is empty for a typed one.</summary>
public sealed record TriedLineDto(Guid ItemId, string? Code, string Name, int Sign, decimal Amount, string? Calculation);

public sealed record TriedCalculationDto(IReadOnlyList<TriedLineDto> Lines, decimal Total);

/// <summary>
/// The rates and formulas behind a document type's calculated lines: read with their history, saved from a day on, and tried without saving. The screen's menu
/// item names the category of documents. A change never touches a posted document.
/// </summary>
public sealed partial class CalculationSetup(ErpDbContext db, RequestContext request, Visibility visibility, PayRates pay)
{
    public async Task<CalculationSetupDto> ReadAsync(string category, DateOnly day, string language, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var type = await TypeAsync(category, ct).ConfigureAwait(false);
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var calculator = await Calculator.ReadAsync(db, visibility, type.Id, null, day, ct).ConfigureAwait(false);
        var rates = (await db.Set<CalculationRate>().AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).Where(r => r.OwnerId is null || nodes.Contains(r.OwnerId.Value)).ToList();
        var ids = rates.Select(r => r.Id).ToList();
        var bands = (await db.Set<CalculationRateBand>().AsNoTracking().Where(b => ids.Contains(b.RateId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(b => b.RateId);
        var rateNow = rates.Where(r => r.ValidFrom <= day).GroupBy(r => r.Code, StringComparer.OrdinalIgnoreCase).Select(g => g.MaxBy(r => r.ValidFrom)!.Id).ToHashSet();
        var rules = await RulesAsync(type.Id, nodes, ct).ConfigureAwait(false);
        var ruleNow = rules.Where(r => r.ValidFrom <= day).GroupBy(r => (r.ProductId, r.EmployeeTypeId)).Select(g => g.MaxBy(r => r.ValidFrom)!.Id).ToHashSet();
        var kinds = calculator.Kinds.ToDictionary(k => k.Id);
        return new CalculationSetupDto(type.Id, type.Name?.In(language) ?? type.Code ?? string.Empty, day,
            await db.Set<Currency>().AsNoTracking().Where(c => c.IsBase && c.OwnerId == company).Select(c => c.Code).FirstOrDefaultAsync(ct).ConfigureAwait(false),
            [.. rates.OrderBy(r => r.Code, StringComparer.OrdinalIgnoreCase).ThenByDescending(r => r.ValidFrom).Select(r => new CalculationRateDto(r.Id, r.Code, r.Name?.In(language) ?? r.Code, r.ValidFrom, r.Value,
                [.. bands[r.Id].OrderBy(b => b.FromAmount).Select(b => new CalculationBandDto(b.FromAmount, b.Value))], rateNow.Contains(r.Id)))],
            [.. rules.OrderBy(r => r.SortOrder).ThenByDescending(r => r.ValidFrom).Select(r => new CalculationRuleDto(r.Id, r.ProductId, r.EmployeeTypeId, r.ValidFrom, r.Formula, r.SortOrder, ruleNow.Contains(r.Id)))],
            [.. calculator.Items.Select(i => new CalculationItemDto(i.Id, i.Code, i.Name.In(language) ?? i.Code ?? string.Empty, i.KindId, kinds[i.KindId].Name?.In(language) ?? kinds[i.KindId].Code ?? string.Empty, kinds[i.KindId].Sign))
                .OrderBy(i => kinds[i.KindId].Order).ThenBy(i => i.Code)],
            [.. calculator.UsedCategories.Select(c => new CalculationNameDto(c.Code!, c.Name?.In(language) ?? c.Code!))],
            [.. (await DetailsAsync(nodes, ct).ConfigureAwait(false)).GroupBy(p => p.Code!, StringComparer.OrdinalIgnoreCase).Select(g => new CalculationNameDto(g.Key, g.First().Name?.In(language) ?? g.Key)).OrderBy(d => d.Name)],
            [.. (await EmployeeTypesAsync(nodes, ct).ConfigureAwait(false)).Select(t => new CalculationTypeDto(t.Id, t.Name?.In(language) ?? t.Code ?? string.Empty)).OrderBy(t => t.Name)],
            await pay.EmployeesAsync(null, language, ct).ConfigureAwait(false));
    }

    /// <summary>Saves a rate from a day on. One already entered for that day is changed; the ones before it stay in the history.</summary>
    public async Task<CalculationSavedDto> SaveRateAsync(SaveCalculationRateRequest input, string language, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var code = input.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!RateCode().IsMatch(code))
        {
            throw ValidationException.For("code", "A code starts with a letter and has only letters, digits and _, 40 at most.");
        }

        CheckDay(input.ValidFrom);
        var bands = input.Bands is { Count: > 0 } given ? given.OrderBy(b => b.FromAmount).ToList() : [];
        if (input.Value is null == (bands.Count == 0))
        {
            throw ValidationException.For("value", "Give the rate a value, or bands.");
        }

        if (input.Value < 0 || bands.Any(b => b.Value < 0))
        {
            throw ValidationException.For("value", "A rate can't be below 0.");
        }

        if (bands.Count > 0 && (bands[0].FromAmount != 0 || bands.DistinctBy(b => b.FromAmount).Count() != bands.Count))
        {
            throw ValidationException.For("bands", "The first band starts at 0, and every band at its own amount.");
        }

        var known = await db.Set<CalculationRate>().Where(r => r.OwnerId == company && r.Code == code).ToListAsync(ct).ConfigureAwait(false);
        var rate = known.FirstOrDefault(r => r.ValidFrom == input.ValidFrom);
        var name = Named(input.Name, rate?.Name ?? known.MaxBy(r => r.ValidFrom)?.Name, code, language);
        if (rate is null)
        {
            rate = new CalculationRate { TenantId = request.TenantId, OwnerId = company, Code = code, Name = name, ValidFrom = input.ValidFrom, Value = input.Value };
            db.Add(rate);
        }
        else
        {
            rate.Value = input.Value;
            if (!Same(rate.Name, name))
            {
                rate.Name = name;
            }
        }

        var kept = await db.Set<CalculationRateBand>().Where(b => b.RateId == rate.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var gone in kept.Where(k => bands.All(b => b.FromAmount != k.FromAmount)))
        {
            gone.Active = false;
        }

        foreach (var band in bands)
        {
            if (kept.FirstOrDefault(k => k.FromAmount == band.FromAmount) is { } same)
            {
                same.Value = band.Value;
            }
            else
            {
                db.Add(new CalculationRateBand { TenantId = request.TenantId, OwnerId = company, RateId = rate.Id, FromAmount = band.FromAmount, Value = band.Value });
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new CalculationSavedDto(rate.Id);
    }

    /// <summary>
    /// Saves an item's formula from a day on. Its writing, the codes it names and circles are checked first, on every day a formula changes and for every type of
    /// employee, so a formula that can never be worked out is not saved.
    /// </summary>
    public async Task<CalculationSavedDto> SaveRuleAsync(string category, SaveCalculationRuleRequest input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        CheckDay(input.ValidFrom);
        var type = await TypeAsync(category, ct).ConfigureAwait(false);
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var calculator = await Calculator.ReadAsync(db, visibility, type.Id, null, input.ValidFrom, ct).ConfigureAwait(false);
        var item = calculator.Items.FirstOrDefault(i => i.Id == input.ItemId) ?? throw ValidationException.For("itemId", "The pay item does not exist.");
        if (input.EmployeeTypeId is { } employeeType && (await EmployeeTypesAsync(nodes, ct).ConfigureAwait(false)).All(t => t.Id != employeeType))
        {
            throw ValidationException.For("employeeTypeId", "The employee type does not exist.");
        }

        var formula = string.IsNullOrWhiteSpace(input.Formula) ? null : input.Formula.Trim();
        var rules = await RulesAsync(type.Id, nodes, ct).ConfigureAwait(false);
        var before = rules.Where(r => r.ProductId == item.Id).ToList();
        if (formula is not null)
        {
            await CheckFormulaAsync(formula, calculator, nodes, ct).ConfigureAwait(false);
        }
        else if (before.Count == 0)
        {
            throw ValidationException.For("formula", "Write the formula.");
        }

        var rule = await db.Set<CalculationRule>().FirstOrDefaultAsync(r => r.OwnerId == company && r.DocumentTypeId == type.Id && r.ProductId == item.Id
            && r.EmployeeTypeId == input.EmployeeTypeId && r.ValidFrom == input.ValidFrom, ct).ConfigureAwait(false);
        if (rule is null)
        {
            rule = new CalculationRule
            {
                TenantId = request.TenantId, OwnerId = company, DocumentTypeId = type.Id, ProductId = item.Id, EmployeeTypeId = input.EmployeeTypeId, ValidFrom = input.ValidFrom,
                SortOrder = before.MaxBy(r => r.ValidFrom)?.SortOrder ?? (rules.Count == 0 ? 10 : rules.Max(r => r.SortOrder) + 10),
            };
            db.Add(rule);
        }

        rule.TransactionTypeId = item.KindId;
        rule.Formula = formula;
        rule.SortOrder = input.SortOrder ?? rule.SortOrder;
        CheckCircles([.. rules.Where(r => r.Id != rule.Id), rule], calculator);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new CalculationSavedDto(rule.Id);
    }

    /// <summary>Takes a rate entered by mistake out (switched off with its bands, never deleted): the one before it is in force again.</summary>
    public async Task RemoveRateAsync(Guid id, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var rate = await db.Set<CalculationRate>().FirstOrDefaultAsync(r => r.Id == id && r.OwnerId == company, ct).ConfigureAwait(false) ?? throw ValidationException.For("id", "The rate does not exist.");
        rate.Active = false;
        foreach (var band in await db.Set<CalculationRateBand>().Where(b => b.RateId == id).ToListAsync(ct).ConfigureAwait(false))
        {
            band.Active = false;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Takes a formula entered by mistake out: the one before it is in force again.</summary>
    public async Task RemoveRuleAsync(string category, Guid id, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var type = await TypeAsync(category, ct).ConfigureAwait(false);
        var rule = await db.Set<CalculationRule>().FirstOrDefaultAsync(r => r.Id == id && r.OwnerId == company && r.DocumentTypeId == type.Id, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("id", "The formula does not exist.");
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        // What was in force before comes back: it may meet a formula written since.
        CheckCircles([.. (await RulesAsync(type.Id, nodes, ct).ConfigureAwait(false)).Where(r => r.Id != id)], await Calculator.ReadAsync(db, visibility, type.Id, null, rule.ValidFrom, ct).ConfigureAwait(false));
        rule.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Works out typed amounts with the formulas and rates of a day, one formula not saved yet among them if given. Nothing is saved.</summary>
    public async Task<TriedCalculationDto> TryAsync(string category, TryCalculationRequest input, string language, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        CheckDay(input.Day);
        var type = await TypeAsync(category, ct).ConfigureAwait(false);
        if (input.EmployeeId is { } employee && (await pay.EmployeesAsync(employee, language, ct).ConfigureAwait(false)).Count == 0)
        {
            throw ValidationException.For("employeeId", "The employee does not exist.");
        }

        var calculator = await Calculator.ReadAsync(db, visibility, type.Id, input.EmployeeId, input.Day, ct).ConfigureAwait(false);
        var items = calculator.Items.ToDictionary(i => i.Id);
        var amounts = input.Amounts ?? [];
        if (amounts.Any(a => !items.ContainsKey(a.ItemId)) || (input.Formula is { } f && !items.ContainsKey(f.ItemId)))
        {
            throw ValidationException.For("itemId", "The pay item does not exist.");
        }

        if (input.Formula is { } tried)
        {
            await CheckFormulaAsync(tried.Formula, calculator, await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            calculator.Rules[tried.ItemId] = new CalculationRule
            {
                DocumentTypeId = type.Id, ProductId = tried.ItemId, TransactionTypeId = items[tried.ItemId].KindId, Formula = tried.Formula, ValidFrom = input.Day,
                SortOrder = calculator.Rules.GetValueOrDefault(tried.ItemId)?.SortOrder ?? double.MaxValue,
            };
        }

        var kinds = calculator.Kinds.ToDictionary(k => k.Id);
        var worked = calculator.Run([.. amounts.Select(a => new TypedAmount(a.ItemId, a.Amount))]);
        var lines = amounts.Select(a => Line(items[a.ItemId], a.Amount, null)).Concat(worked.Select(w => Line(w.Item, w.Amount, w.Text))).OrderBy(l => kinds[items[l.ItemId].KindId].Order).ToList();
        return new TriedCalculationDto(lines, lines.Sum(l => l.Sign * l.Amount));

        TriedLineDto Line(CalculationItem item, decimal amount, string? text) => new(item.Id, item.Code, item.Name.In(language) ?? item.Code ?? string.Empty, kinds[item.KindId].Sign, amount, text);
    }

    /// <summary>The writing of a formula, and that every code it names exists.</summary>
    private async Task CheckFormulaAsync(string formula, Calculator calculator, HashSet<Guid> nodes, CancellationToken ct)
    {
        Calculator.Check(formula);
        var named = Calculator.Named(formula);
        var rates = named.Any(n => n.Function is "rate" or "bands" or "step")
            ? (await db.Set<CalculationRate>().AsNoTracking().Select(r => new { r.Code, r.OwnerId, HasValue = r.Value != null }).ToListAsync(ct).ConfigureAwait(false))
                .Where(r => r.OwnerId is null || nodes.Contains(r.OwnerId.Value)).ToLookup(r => r.Code, r => r.HasValue, StringComparer.OrdinalIgnoreCase)
            : null;
        var details = named.Any(n => n.Function == "detail") ? (await DetailsAsync(nodes, ct).ConfigureAwait(false)).Select(d => d.Code!).ToHashSet(StringComparer.OrdinalIgnoreCase) : [];
        foreach (var (function, code) in named)
        {
            switch (function)
            {
                case "item" when calculator.Items.All(i => !string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase)):
                    throw Calculator.Refused($"There is no pay item {code}.");
                case "total" when !calculator.CategoryIds.ContainsKey(code):
                    throw Calculator.Refused($"There is no category {code}.");
                case "rate" or "bands" or "step" when !rates![code].Any():
                    throw Calculator.Refused($"There is no rate {code}: add it first.");
                case "rate" when !rates![code].Any(value => value):
                    throw Calculator.Refused($"The rate {code} has bands: use bands({code}; …) or step({code}; …).");
                case "bands" or "step" when rates![code].All(value => value):
                    throw Calculator.Refused($"The rate {code} has no bands: use rate({code}).");
                case "detail" when !details.Contains(code):
                    throw Calculator.Refused($"No employee type has a number detail {code}.");
            }
        }
    }

    /// <summary>
    /// No formula may need itself, through others or straight. What is in force changes on the days the formulas start and with the type of employee, so each of
    /// those is looked at.
    /// </summary>
    private static void CheckCircles(IReadOnlyList<CalculationRule> rules, Calculator calculator)
    {
        var items = calculator.Items.ToDictionary(i => i.Id);
        var types = rules.Select(r => r.EmployeeTypeId).Append(null).Distinct().ToList();
        foreach (var day in rules.Select(r => r.ValidFrom).Distinct())
        {
            foreach (var type in types)
            {
                var now = Calculator.InForce(rules, type, day);
                var needs = now.Where(r => items.ContainsKey(r.Key)).ToDictionary(r => r.Key, r => Calculator.Named(r.Value.Formula!).SelectMany(n => n.Function switch
                {
                    "item" => calculator.Items.Where(i => string.Equals(i.Code, n.Code, StringComparison.OrdinalIgnoreCase)),
                    "total" => calculator.CategoryIds.TryGetValue(n.Code, out var category) ? calculator.Items.Where(i => i.Categories.Contains(category)) : [],
                    _ => [],
                }).Select(i => i.Id).Where(now.ContainsKey).Distinct().ToList());
                var done = new HashSet<Guid>();
                var open = new HashSet<Guid>();
                void Walk(Guid id)
                {
                    if (done.Contains(id))
                    {
                        return;
                    }

                    if (!open.Add(id))
                    {
                        throw Calculator.Refused($"The formula of {items[id].Code} needs itself.");
                    }

                    foreach (var next in needs.GetValueOrDefault(id) ?? [])
                    {
                        Walk(next);
                    }

                    open.Remove(id);
                    done.Add(id);
                }

                foreach (var id in needs.Keys)
                {
                    Walk(id);
                }
            }
        }
    }

    /// <summary>The one document type of the category whose lines have a sign in the total: the one that is worked out.</summary>
    private async Task<DocumentType> TypeAsync(string category, CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var found = await (from l in db.Set<InterDocumentTypeCategory>().AsNoTracking()
                           join c in db.Set<DocumentCategory>().AsNoTracking() on l.CategoryId equals c.Id
                           join t in db.Set<DocumentType>().AsNoTracking() on l.TypeId equals t.Id
                           where c.Code == category && !t.IsReversal && db.Set<InterDocumentTypeTransactionType>().Any(k => k.DocumentTypeId == t.Id && k.TotalSign != null)
                           select t).ToListAsync(ct).ConfigureAwait(false);
        return found.Where(t => t.OwnerId is null || nodes.Contains(t.OwnerId.Value)).OrderBy(t => t.SortOrder).FirstOrDefault()
            ?? throw ValidationException.For("category", $"{ErrorCodes.NotConfiguredError}: the document category {category} has no type whose lines are calculated.");
    }

    private async Task<List<CalculationRule>> RulesAsync(Guid type, HashSet<Guid> nodes, CancellationToken ct) =>
        [.. (await db.Set<CalculationRule>().AsNoTracking().Where(r => r.DocumentTypeId == type).ToListAsync(ct).ConfigureAwait(false)).Where(r => r.OwnerId is null || nodes.Contains(r.OwnerId.Value))];

    private async Task<List<EmployeeType>> EmployeeTypesAsync(HashSet<Guid> nodes, CancellationToken ct) =>
        [.. (await db.Set<EmployeeType>().AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).Where(t => t.OwnerId is null || nodes.Contains(t.OwnerId.Value))];

    private async Task<List<EmployeeTypeInfo>> DetailsAsync(HashSet<Guid> nodes, CancellationToken ct)
    {
        var types = (await EmployeeTypesAsync(nodes, ct).ConfigureAwait(false)).Select(t => t.Id).ToList();
        return await db.Set<EmployeeTypeInfo>().AsNoTracking().Where(p => types.Contains(p.TypeId) && p.Code != null && p.Kind == PropertyKind.Number).ToListAsync(ct).ConfigureAwait(false);
    }

    private static TranslatedText Named(string? given, TranslatedText? before, string code, string language)
    {
        if (string.IsNullOrWhiteSpace(given))
        {
            return before ?? TranslatedText.Both(code, language);
        }

        var values = new Dictionary<string, string>(before?.Values ?? [], StringComparer.OrdinalIgnoreCase) { [language] = given.Trim() };
        return new TranslatedText { Values = values }.Completed(language);
    }

    private static bool Same(TranslatedText? one, TranslatedText other) => one is not null && one.Values.Count == other.Values.Count && one.Values.All(v => other.Values.GetValueOrDefault(v.Key) == v.Value);

    private static void CheckDay(DateOnly day)
    {
        if (day == default)
        {
            throw ValidationException.For("validFrom", "Choose the day.");
        }
    }

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Rates and formulas belong to a company: choose one of its nodes.");

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,39}$")]
    private static partial Regex RateCode();
}
