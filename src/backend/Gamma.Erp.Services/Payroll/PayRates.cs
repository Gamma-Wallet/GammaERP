using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Employees;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Units;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Stock;
using Microsoft.EntityFrameworkCore;
using EmployeeRows = Gamma.Erp.Services.Entities.EntityService<Gamma.Erp.Models.Employees.EmployeeCategory, Gamma.Erp.Models.Employees.EmployeeType,
    Gamma.Erp.Models.Employees.InterEmployeeTypeCategory, Gamma.Erp.Models.Employees.EmployeeTypeInfo, Gamma.Erp.Models.Employees.EmployeeTypeInfoChoice,
    Gamma.Erp.Models.Employees.Employee, Gamma.Erp.Models.Employees.EmployeeInfo, Gamma.Erp.Models.Employees.InterEmployeeCategory, Gamma.Erp.Models.Employees.EmployeeAccess>;
using ProductRows = Gamma.Erp.Services.Entities.EntityService<Gamma.Erp.Models.Products.ProductCategory, Gamma.Erp.Models.Products.ProductType,
    Gamma.Erp.Models.Products.InterProductTypeCategory, Gamma.Erp.Models.Products.ProductTypeInfo, Gamma.Erp.Models.Products.ProductTypeInfoChoice,
    Gamma.Erp.Models.Products.Product, Gamma.Erp.Models.Products.ProductInfo, Gamma.Erp.Models.Products.InterProductCategory, Gamma.Erp.Models.Products.ProductAccess>;

namespace Gamma.Erp.Services.Payroll;

public sealed record PayUnitDto(Guid Id, string Name);

/// <summary>A pay item: its category (earnings, deductions…) and the units it is offered in, the default first.</summary>
public sealed record PayItemDto(Guid Id, string? Code, string Name, Guid? CategoryId, string? CategoryName, IReadOnlyList<PayUnitDto> Units);

public sealed record PayEmployeeDto(Guid Id, string? Code, string Name, string? TypeName);

/// <summary>A setting in force on the day asked, and the next change after it, if one is already entered.</summary>
public sealed record PayRateInForceDto(Guid EmployeeId, Guid ProductId, Guid UnitId, decimal? Rate, DateOnly? ValidFrom, decimal? NextRate, DateOnly? NextFrom);

/// <summary>Every employee's pay settings on a day.</summary>
public sealed record PayRateGridDto(DateOnly Day, string? Currency, IReadOnlyList<PayItemDto> Items, IReadOnlyList<PayEmployeeDto> Employees, IReadOnlyList<PayRateInForceDto> Rates);

/// <summary>One setting of an employee's contract, past, in force or to come.</summary>
public sealed record PayRateRowDto(Guid Id, Guid ProductId, Guid UnitId, string? UnitName, decimal? Rate, DateOnly ValidFrom);

/// <summary>One employee's contract: every setting there was, is and will be, the newest first.</summary>
public sealed record PayContractDto(PayEmployeeDto Employee, string? Currency, IReadOnlyList<PayItemDto> Items, IReadOnlyList<PayRateRowDto> Rates);

/// <summary>A setting to save; no rate: the item is no longer paid from that day on.</summary>
public sealed record PayRateInput(Guid EmployeeId, Guid ProductId, Guid UnitId, decimal? Rate);

/// <summary>Settings that all start on one day.</summary>
public sealed record SavePayRatesRequest(DateOnly ValidFrom, IReadOnlyList<PayRateInput> Rates);

public sealed record PayRatesSavedDto(int Saved);

/// <summary>
/// What each employee is paid per pay item and unit, from a day on. The pay items are the products of a category the screen's menu item names, so nothing about
/// pay is set here. A change never touches a payslip already made: a payslip's line takes the rate in force on its day when it is written.
/// </summary>
public sealed class PayRates(ErpDbContext db, RequestContext request, Visibility visibility)
{
    /// <summary>Every employee the request may see, the pay items of the category, and the settings in force on the day.</summary>
    public async Task<PayRateGridDto> GridAsync(string category, DateOnly day, string language, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var items = await ItemsAsync(category, language, ct).ConfigureAwait(false);
        var employees = await EmployeesAsync(null, language, ct).ConfigureAwait(false);
        var ids = employees.Select(e => e.Id).ToList();
        var products = items.Select(i => i.Id).ToList();
        var rows = await db.Set<EmployeePayRate>().AsNoTracking().Where(r => r.CompanyId == company && ids.Contains(r.EmployeeId) && products.Contains(r.ProductId))
            .ToListAsync(ct).ConfigureAwait(false);
        var rates = rows.GroupBy(r => (r.EmployeeId, r.ProductId, r.UnitId)).Select(g =>
        {
            var now = g.Where(r => r.ValidFrom <= day).MaxBy(r => r.ValidFrom);
            var next = g.Where(r => r.ValidFrom > day).MinBy(r => r.ValidFrom);
            return new PayRateInForceDto(g.Key.EmployeeId, g.Key.ProductId, g.Key.UnitId, now?.Rate, now?.ValidFrom, next?.Rate, next?.ValidFrom);
        }).Where(r => r.Rate is not null || r.NextFrom is not null).ToList();
        return new PayRateGridDto(day, await CurrencyAsync(company, ct).ConfigureAwait(false), items, employees, rates);
    }

    /// <summary>One employee's settings with their whole history; null when the request may not see the employee.</summary>
    public async Task<PayContractDto?> ContractAsync(string category, Guid employeeId, string language, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        if (await EmployeesAsync(employeeId, language, ct).ConfigureAwait(false) is not [var employee, ..])
        {
            return null;
        }

        var items = await ItemsAsync(category, language, ct).ConfigureAwait(false);
        var products = items.Select(i => i.Id).ToList();
        var rows = await db.Set<EmployeePayRate>().AsNoTracking().Where(r => r.CompanyId == company && r.EmployeeId == employeeId && products.Contains(r.ProductId))
            .OrderByDescending(r => r.ValidFrom).ToListAsync(ct).ConfigureAwait(false);
        var unitIds = rows.Select(r => r.UnitId).Distinct().ToList();
        var units = await db.Set<Unit>().AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct).ConfigureAwait(false);
        return new PayContractDto(employee, await CurrencyAsync(company, ct).ConfigureAwait(false), items,
            [.. rows.Select(r => new PayRateRowDto(r.Id, r.ProductId, r.UnitId, units.GetValueOrDefault(r.UnitId)?.Name.In(language), r.Rate, r.ValidFrom))]);
    }

    /// <summary>Saves settings that start on one day, all or none. One already entered for that day is changed; one that changes nothing is left out.</summary>
    public async Task<PayRatesSavedDto> SaveAsync(string category, SavePayRatesRequest input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        if (input.ValidFrom == default)
        {
            throw ValidationException.For("validFrom", "Choose the day the pay settings start.");
        }

        if (input.Rates is not { Count: > 0 })
        {
            throw ValidationException.For("rates", "There is no pay setting to save.");
        }

        if (input.Rates.Any(r => r.Rate < 0))
        {
            throw ValidationException.For("rate", "A pay rate can't be below 0.");
        }

        if (input.Rates.GroupBy(r => (r.EmployeeId, r.ProductId, r.UnitId)).Any(g => g.Count() > 1))
        {
            throw ValidationException.For("rates", "The same pay setting is given twice.");
        }

        var items = (await ItemsAsync(category, TranslatedText.DefaultLanguage, ct).ConfigureAwait(false)).ToDictionary(i => i.Id);
        var seen = (await EmployeesAsync(null, TranslatedText.DefaultLanguage, ct).ConfigureAwait(false)).Select(e => e.Id).ToHashSet();
        var employees = input.Rates.Select(r => r.EmployeeId).Distinct().ToList();
        var known = (await db.Set<EmployeePayRate>().Where(r => r.CompanyId == company && employees.Contains(r.EmployeeId) && r.ValidFrom <= input.ValidFrom).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(r => (r.EmployeeId, r.ProductId, r.UnitId));
        var saved = 0;
        foreach (var rate in input.Rates)
        {
            if (!seen.Contains(rate.EmployeeId))
            {
                throw ValidationException.For("employeeId", "The employee does not exist.");
            }

            if (!items.TryGetValue(rate.ProductId, out var item))
            {
                throw ValidationException.For("productId", "The pay item does not exist.");
            }

            var rows = known[(rate.EmployeeId, rate.ProductId, rate.UnitId)].ToList();
            if (rows.Count == 0 && item.Units.All(u => u.Id != rate.UnitId))
            {
                throw ValidationException.For("unitId", $"{item.Name} is not offered in this unit.");
            }

            if (rows.MaxBy(r => r.ValidFrom)?.Rate == rate.Rate)
            {
                continue;
            }

            if (rows.FirstOrDefault(r => r.ValidFrom == input.ValidFrom) is { } same)
            {
                same.Rate = rate.Rate;
            }
            else
            {
                db.Add(new EmployeePayRate
                {
                    TenantId = request.TenantId, OwnerId = company, CompanyId = company, EmployeeId = rate.EmployeeId, ProductId = rate.ProductId, UnitId = rate.UnitId,
                    Rate = rate.Rate, ValidFrom = input.ValidFrom,
                });
            }

            saved++;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return new PayRatesSavedDto(saved);
    }

    /// <summary>Takes a setting entered by mistake out (its row is switched off, never deleted): the one before it is in force again.</summary>
    public async Task RemoveAsync(Guid id, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var row = await db.Set<EmployeePayRate>().FirstOrDefaultAsync(r => r.Id == id && r.CompanyId == company, ct).ConfigureAwait(false);
        if (row is null || (await EmployeesAsync(row.EmployeeId, TranslatedText.DefaultLanguage, ct).ConfigureAwait(false)).Count == 0)
        {
            throw ValidationException.For("id", "The pay setting does not exist.");
        }

        row.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>What an employee is paid for a pay item on a day: the unit asked, else the first of the item's units that has a rate; null when none is set.</summary>
    internal static async Task<(Guid UnitId, decimal Rate)?> InForceAsync(ErpDbContext db, Guid company, Guid employee, Guid product, Guid? unit, IReadOnlyList<Guid> units, DateOnly day,
        CancellationToken ct)
    {
        var rows = (await db.Set<EmployeePayRate>().AsNoTracking()
            .Where(r => r.CompanyId == company && r.EmployeeId == employee && r.ProductId == product && r.ValidFrom <= day && (unit == null || r.UnitId == unit)).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(r => r.UnitId).Select(g => g.MaxBy(r => r.ValidFrom)!).Where(r => r.Rate is not null)
            .OrderBy(r => units.Contains(r.UnitId) ? units.ToList().IndexOf(r.UnitId) : int.MaxValue).ToList();
        return rows.Count == 0 ? null : (rows[0].UnitId, rows[0].Rate!.Value);
    }

    /// <summary>The employees the request may see, or the one asked for.</summary>
    internal async Task<IReadOnlyList<PayEmployeeDto>> EmployeesAsync(Guid? only, string language, CancellationToken ct)
    {
        if (await new EmployeeRows(db, request, visibility).ReadableAsync(null, null, null, null, ct).ConfigureAwait(false) is not { } query)
        {
            return [];
        }

        var rows = await (from e in query.Where(e => only == null || e.Id == only) join t in db.Set<EmployeeType>().AsNoTracking() on e.TypeId equals t.Id into types
                          from t in types.DefaultIfEmpty() orderby e.Code, e.Id select new { e.Id, e.Code, e.Name, Type = t == null ? null : t.Name }).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(e => new PayEmployeeDto(e.Id, e.Code, e.Name.In(language) ?? e.Code ?? string.Empty, e.Type?.In(language)))];
    }

    private async Task<IReadOnlyList<PayItemDto>> ItemsAsync(string category, string language, CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var categories = (await db.Set<ProductCategory>().AsNoTracking().ToListAsync(ct).ConfigureAwait(false)).Where(c => c.OwnerId is null || nodes.Contains(c.OwnerId.Value)).ToList();
        var root = categories.FirstOrDefault(c => string.Equals(c.Code, category, StringComparison.OrdinalIgnoreCase))
            ?? throw ValidationException.For("category", $"{ErrorCodes.NotConfiguredError}: the company has no product category {category}, which holds the pay items.");
        if (await new ProductRows(db, request, visibility).ReadableAsync(root.Id, null, null, null, ct).ConfigureAwait(false) is not { } query)
        {
            return [];
        }

        var products = await query.OrderBy(p => p.Code).ThenBy(p => p.Id).ToListAsync(ct).ConfigureAwait(false);
        var ids = products.Select(p => p.Id).ToList();
        var links = (await db.Set<InterProductCategory>().AsNoTracking().Where(l => ids.Contains(l.ElementId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.ElementId, l => l.CategoryId);
        var under = Under(root.Id, categories);
        var units = new ProductUnitService(db, request, visibility);
        var offered = new Dictionary<Guid, IReadOnlyList<Guid>>();
        foreach (var id in ids)
        {
            offered[id] = await units.OfferedAsync(id, ct).ConfigureAwait(false);
        }

        var unitIds = offered.Values.SelectMany(u => u).Distinct().ToList();
        var names = await db.Set<Unit>().AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct).ConfigureAwait(false);
        return [.. products.Select(p =>
        {
            var place = under.FirstOrDefault(c => links[p.Id].Contains(c.Id));
            return (Order: place is null ? int.MaxValue : under.IndexOf(place), Item: new PayItemDto(p.Id, p.Code, p.Name.In(language) ?? p.Code ?? string.Empty, place?.Id, place?.Name?.In(language),
                [.. offered[p.Id].Where(names.ContainsKey).Select(u => new PayUnitDto(u, names[u].Name.In(language) ?? names[u].Code ?? string.Empty))]));
        }).OrderBy(p => p.Order).Select(p => p.Item)];
    }

    /// <summary>The categories below one, each branch in its order, the category itself last: an item in both is shown under the more particular.</summary>
    private static List<ProductCategory> Under(Guid root, List<ProductCategory> all)
    {
        var children = all.Where(c => c.IdSup is not null).ToLookup(c => c.IdSup!.Value);
        var found = new List<ProductCategory>();
        var seen = new HashSet<Guid>();
        void Walk(ProductCategory category)
        {
            if (!seen.Add(category.Id))
            {
                return;
            }

            foreach (var child in children[category.Id].OrderBy(c => c.SortOrder))
            {
                Walk(child);
            }

            found.Add(category);
        }

        Walk(all.First(c => c.Id == root));
        return found;
    }

    private async Task<string?> CurrencyAsync(Guid company, CancellationToken ct) =>
        await db.Set<Currency>().AsNoTracking().Where(c => c.IsBase && c.OwnerId == company).Select(c => c.Code).FirstOrDefaultAsync(ct).ConfigureAwait(false);

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Pay settings belong to a company: choose one of its nodes.");
}
