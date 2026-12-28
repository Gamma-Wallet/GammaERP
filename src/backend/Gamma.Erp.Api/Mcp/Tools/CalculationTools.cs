using System.ComponentModel;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Calculations;
using Gamma.Erp.Services.Entities;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>A band of a rate as Claude gives it.</summary>
public sealed record RateBandGiven(
    [property: Description("The amount the band starts at; the first band starts at 0.")] decimal From,
    [property: Description("Its value: a percent as people say it (10 for 10%) for bands(), or an amount for step().")] decimal Value);

/// <summary>An amount to try the formulas on, as Claude gives it.</summary>
public sealed record TriedAmountGiven(
    [property: Description("The pay item: code or id.")] string PayItem,
    [property: Description("Its amount, in the company's own currency.")] decimal Amount);

/// <summary>The rates and formulas of the calculated lines, behind the Rates and formulas screen.</summary>
[McpServerToolType]
public sealed class CalculationTools(CalculationSetup setup, RequestContext request, Visibility visibility)
{
    private const string Screen = "calculations";

    private const string Writing = "A formula has numbers, + - * / ( ), a percent sign after a value (rate(SI)% is the rate divided by 100), and: item(CODE) the amount of another pay item; "
        + "total(CATEGORY) the sum of a category's items; rate(CODE) a rate's value; bands(CODE; amount) each part of the amount at its own band's percent, added up; step(CODE; amount) the value of the one band "
        + "the amount falls in; detail(CODE) a number of the employee's details; min(a; b), max(a; b), round(a; decimals). Amounts are separated by a semicolon.";

    [Screen(Screen)]
    [McpServerTool(Name = "calculation_setup", Title = "Rates and formulas", ReadOnly = true)]
    [Description("The rates (insurance percents, ceilings, tax bands) and the formulas that work out the lines of a payslip, with every past and coming row, and the codes a formula can name: pay items, categories, employee details, employee types. inForce marks the row used on the day. " + Writing + " Needs the Rates and formulas screen.")]
    public Task<object> CalculationSetupAsync([Description("Optional: the day (yyyy-mm-dd), today when left out.")] DateOnly? day = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            var all = await ReadAsync(day, ct).ConfigureAwait(false);
            var items = all.Items.ToDictionary(i => i.Id);
            var types = all.EmployeeTypes.ToDictionary(t => t.Id, t => t.Name);
            return new
            {
                documentType = all.DocumentTypeName, all.Day, all.Currency, all.Rates,
                formulas = all.Rules.Select(r => new
                {
                    r.Id, payItem = items.GetValueOrDefault(r.ItemId)?.Name, code = items.GetValueOrDefault(r.ItemId)?.Code, employeeType = r.EmployeeTypeId is { } t ? types.GetValueOrDefault(t) : null, r.ValidFrom,
                    r.Formula, r.SortOrder, stopped = r.Formula is null, r.InForce,
                }),
                payItems = all.Items.Select(i => new { i.Id, i.Code, i.Name, kindOfLine = i.KindName, signInTotal = i.Sign }), all.Categories, employeeDetails = all.Details, all.EmployeeTypes,
            };
        });

    [Screen(Screen)]
    [McpServerTool(Name = "save_calculation_rate", Title = "Save a rate", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Saves a rate the formulas use, from a day on: one value (a percent as people say it, 10 for 10%; a ceiling; a minimum), or bands (income tax). A new rate from a later day leaves the earlier one in force until then; posted payslips never change. Never make up a legal rate: it comes from the user or their accountant. First show the user the code, the value or bands, the day and what was in force before, and get an explicit yes; then confirm=true.")]
    public Task<object> SaveCalculationRateAsync([Description("True only after the user said yes.")] bool confirm,
        [Description("What the formulas call it: letters, digits and _, e.g. SI_EMPLOYEE.")] string code,
        [Description("The first day it is in force (yyyy-mm-dd).")] DateOnly validFrom,
        [Description("Its value; leave out when it has bands.")] decimal? value = null,
        [Description("Its bands, the first from 0; leave out when it has one value.")] IReadOnlyList<RateBandGiven>? bands = null,
        [Description("Optional: its name, in English. Left out: the name it has.")] string? name = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the rate, its value or bands, and the day it starts");
            Erp.NeedsPlace(request);
            return await setup.SaveRateAsync(new SaveCalculationRateRequest(code, name, validFrom, value, bands?.Select(b => new CalculationBandDto(b.From, b.Value)).ToList()), Registers.English, ct).ConfigureAwait(false);
        });

    [Screen(Screen)]
    [McpServerTool(Name = "save_calculation_formula", Title = "Save a formula", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Saves how a pay item is worked out, from a day on, for everyone or one type of employee. " + Writing + " Example: min(total(EARNINGS); rate(SI_MAX)) * rate(SI_EMPLOYEE)%. A formula that names something that doesn't exist, or needs itself, is refused. Try it first with try_calculation. Then show the user the item, the old and new formula and the day, and get an explicit yes; then confirm=true.")]
    public Task<object> SaveCalculationFormulaAsync([Description("True only after the user said yes.")] bool confirm,
        [Description("The pay item: code or id.")] string payItem,
        [Description("The first day it is in force (yyyy-mm-dd).")] DateOnly validFrom,
        [Description("The formula; leave out to stop working the item out from that day on.")] string? formula = null,
        [Description("Optional: only for employees of this type (name or id). A type's own formula goes before everyone's.")] string? employeeType = null,
        [Description("Optional: the place of its line on the payslip, among the lines of its kind.")] double? sortOrder = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the pay item, its old and new formula, and the day it starts");
            Erp.NeedsPlace(request);
            var category = await CategoryAsync(ct).ConfigureAwait(false);
            var all = await setup.ReadAsync(category, validFrom, Registers.English, ct).ConfigureAwait(false);
            return await setup.SaveRuleAsync(category, new SaveCalculationRuleRequest(Item(all, payItem).Id,
                string.IsNullOrWhiteSpace(employeeType) ? null : PayrollTools.One(all.EmployeeTypes, t => t.Id, _ => null, t => t.Name, employeeType, "employee type").Id, validFrom, formula, sortOrder), ct).ConfigureAwait(false);
        });

    [Screen(Screen)]
    [McpServerTool(Name = "remove_calculation_row", Title = "Take out a rate or a formula", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Takes out one rate or formula entered by mistake (its id from calculation_setup): it is switched off, and the one before it is in force again. To stop working an item out from a day on, use save_calculation_formula without a formula instead. First show the user the row and get an explicit yes; then confirm=true.")]
    public Task<object> RemoveCalculationRowAsync([Description("True only after the user said yes.")] bool confirm, [Description("The id of the rate or formula.")] Guid id, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the rate or formula to take out");
            Erp.NeedsPlace(request);
            var all = await ReadAsync(null, ct).ConfigureAwait(false);
            if (all.Rates.Any(r => r.Id == id))
            {
                await setup.RemoveRateAsync(id, ct).ConfigureAwait(false);
            }
            else
            {
                await setup.RemoveRuleAsync(await CategoryAsync(ct).ConfigureAwait(false), id, ct).ConfigureAwait(false);
            }

            return new { removed = id };
        });

    [Screen(Screen)]
    [McpServerTool(Name = "try_calculation", Title = "Try the formulas", ReadOnly = true)]
    [Description("Works out a payslip's lines from earnings you give, with the rates and formulas of a day, and shows every step. Nothing is saved. Give payItem and formula to try a formula before saving it. To calculate a real draft payslip use calculate_document.")]
    public Task<object> TryCalculationAsync(
        [Description("The amounts to start from, e.g. the earnings.")] IReadOnlyList<TriedAmountGiven> amounts,
        [Description("Optional: the day (yyyy-mm-dd), today when left out.")] DateOnly? day = null,
        [Description("Optional: the employee (code or id), for their type's formulas and their details.")] string? employee = null,
        [Description("Optional: the pay item of a formula to try.")] string? payItem = null,
        [Description("Optional: the formula to try for that pay item.")] string? formula = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            var category = await CategoryAsync(ct).ConfigureAwait(false);
            var on = day ?? DateOnly.FromDateTime(DateTime.Today);
            var all = await setup.ReadAsync(category, on, Registers.English, ct).ConfigureAwait(false);
            var person = string.IsNullOrWhiteSpace(employee) ? null : PayrollTools.One(all.Employees, e => e.Id, e => e.Code, e => e.Name, employee, "employee");
            var tried = string.IsNullOrWhiteSpace(payItem) || string.IsNullOrWhiteSpace(formula) ? null : new TriedFormula(Item(all, payItem).Id, formula);
            return await setup.TryAsync(category, new TryCalculationRequest(on, person?.Id, [.. (amounts ?? []).Select(a => new TriedAmount(Item(all, a.PayItem).Id, a.Amount))], tried), Registers.English, ct).ConfigureAwait(false);
        });

    private async Task<CalculationSetupDto> ReadAsync(DateOnly? day, CancellationToken ct) =>
        await setup.ReadAsync(await CategoryAsync(ct).ConfigureAwait(false), day ?? DateOnly.FromDateTime(DateTime.Today), Registers.English, ct).ConfigureAwait(false);

    /// <summary>The category of documents the screen's menu item names.</summary>
    private async Task<string> CategoryAsync(CancellationToken ct)
    {
        var (menu, _) = await visibility.MenuAsync(ct).ConfigureAwait(false);
        return menu.FirstOrDefault(m => m.Screen == Screen && !string.IsNullOrWhiteSpace(m.Parameter))?.Parameter
            ?? throw new McpException("The company has no Rates and formulas menu item yet: an administrator adds it with the configuration updates.");
    }

    private static CalculationItemDto Item(CalculationSetupDto all, string given) => PayrollTools.One(all.Items, i => i.Id, i => i.Code, i => i.Name, given, "pay item");
}
