using System.ComponentModel;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Payroll;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>A pay setting as Claude gives it.</summary>
public sealed record PayRateGiven(
    [property: Description("The employee: code or id.")] string Employee,
    [property: Description("The pay item: code or id.")] string PayItem,
    [property: Description("The rate for one unit, in the company's own currency; leave out to stop paying the item from that day on.")] decimal? Rate,
    [property: Description("Optional: the unit (name or id); left out, the pay item's first unit.")] string? Unit = null);

/// <summary>The pay settings: what each employee is paid per pay item, behind the Pay settings screen.</summary>
[McpServerToolType]
public sealed class PayrollTools(PayRates rates, RequestContext request, Visibility visibility)
{
    private const string Screen = "pay-rates";

    [Screen(Screen)]
    [McpServerTool(Name = "pay_settings", Title = "Pay settings", ReadOnly = true)]
    [Description("What each employee is paid per pay item and unit (a shift, an hour, a month), in the company's own currency. Without an employee: everyone's settings in force on a day, and the next change already entered. With an employee: that person's contract, every setting past, present and to come. A payslip's line takes the setting in force on its day. Pay is private: show it only to the user who asked. Needs the Pay settings screen.")]
    public Task<object> PaySettingsAsync([Description("Optional: the employee's code or id, for their contract.")] string? employee = null,
        [Description("Optional: the day (yyyy-mm-dd), today when left out.")] DateOnly? day = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            var category = await CategoryAsync(ct).ConfigureAwait(false);
            var on = day ?? DateOnly.FromDateTime(DateTime.Today);
            var grid = await rates.GridAsync(category, on, Registers.English, ct).ConfigureAwait(false);
            var items = grid.Items.ToDictionary(i => i.Id);
            if (!string.IsNullOrWhiteSpace(employee))
            {
                var contract = await rates.ContractAsync(category, Employee(grid, employee).Id, Registers.English, ct).ConfigureAwait(false) ?? throw new McpException("The employee does not exist.");
                return new
                {
                    contract.Employee, contract.Currency,
                    settings = contract.Rates.Select(r => new { r.Id, payItem = items[r.ProductId].Name, code = items[r.ProductId].Code, unit = r.UnitName, r.Rate, r.ValidFrom, stopped = r.Rate is null }),
                };
            }

            var people = grid.Employees.ToDictionary(e => e.Id);
            return new
            {
                grid.Day, grid.Currency, payItems = grid.Items,
                settings = grid.Rates.Select(r => new
                {
                    employee = people[r.EmployeeId].Code ?? people[r.EmployeeId].Name, name = people[r.EmployeeId].Name, payItem = items[r.ProductId].Name, code = items[r.ProductId].Code,
                    unit = items[r.ProductId].Units.FirstOrDefault(u => u.Id == r.UnitId)?.Name, r.Rate, r.ValidFrom, r.NextRate, r.NextFrom,
                }),
                withoutSettings = grid.Employees.Where(e => grid.Rates.All(r => r.EmployeeId != e.Id || r.Rate is null)).Select(e => new { e.Id, e.Code, e.Name }),
            };
        });

    [Screen(Screen)]
    [McpServerTool(Name = "set_pay_settings", Title = "Save pay settings", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Saves what employees are paid per pay item, all starting on one day: a raise is a new setting from its day, the old one stays in the history. All are saved or none. Payslips already made don't change. First show the user each employee, pay item, old and new rate and the day, and get an explicit yes; then confirm=true. Needs the Pay settings screen.")]
    public Task<object> SetPaySettingsAsync(
        [Description("True only after the user said yes to these settings.")] bool confirm,
        [Description("The day the settings start (yyyy-mm-dd).")] DateOnly validFrom,
        [Description("The settings.")] IReadOnlyList<PayRateGiven> settings, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "each employee's old and new rates and the day they start");
            Erp.NeedsPlace(request);
            if (settings is not { Count: > 0 })
            {
                throw new McpException("Give at least one setting.");
            }

            var category = await CategoryAsync(ct).ConfigureAwait(false);
            var grid = await rates.GridAsync(category, validFrom, Registers.English, ct).ConfigureAwait(false);
            var rows = settings.Select(s =>
            {
                var item = One(grid.Items, i => i.Id, i => i.Code, i => i.Name, s.PayItem, "pay item");
                var unit = string.IsNullOrWhiteSpace(s.Unit) ? item.Units.Count > 0 ? item.Units[0] : throw new McpException($"{item.Name} has no unit: give it one first.")
                    : One(item.Units, u => u.Id, _ => null, u => u.Name, s.Unit, $"unit of {item.Name}");
                return new PayRateInput(Employee(grid, s.Employee).Id, item.Id, unit.Id, s.Rate);
            }).ToList();
            return await rates.SaveAsync(category, new SavePayRatesRequest(validFrom, rows), ct).ConfigureAwait(false);
        });

    [Screen(Screen)]
    [McpServerTool(Name = "remove_pay_setting", Title = "Take out a pay setting", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Takes out one pay setting entered by mistake (its id from pay_settings with an employee): it is switched off, and the setting before it is in force again. To stop paying an item from a day on, use set_pay_settings without a rate instead. First show the user the setting and get an explicit yes; then confirm=true.")]
    public Task<object> RemovePaySettingAsync([Description("True only after the user said yes.")] bool confirm, [Description("The setting's id.")] Guid id, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the pay setting to take out");
            Erp.NeedsPlace(request);
            await rates.RemoveAsync(id, ct).ConfigureAwait(false);
            return new { removed = id };
        });

    /// <summary>The category of pay items the screen's menu item names.</summary>
    private async Task<string> CategoryAsync(CancellationToken ct)
    {
        var (menu, _) = await visibility.MenuAsync(ct).ConfigureAwait(false);
        return menu.FirstOrDefault(m => m.Screen == Screen && !string.IsNullOrWhiteSpace(m.Parameter))?.Parameter
            ?? throw new McpException("The company has no Pay settings menu item yet: an administrator adds it with the configuration updates.");
    }

    private static PayEmployeeDto Employee(PayRateGridDto grid, string given) => One(grid.Employees, e => e.Id, e => e.Code, e => e.Name, given, "employee");

    internal static T One<T>(IReadOnlyList<T> all, Func<T, Guid> id, Func<T, string?> code, Func<T, string> name, string given, string what)
    {
        var key = given.Trim();
        var found = all.Where(x => Registers.Is(id(x), key) || string.Equals(code(x), key, StringComparison.OrdinalIgnoreCase)).ToList();
        found = found.Count > 0 ? found : [.. all.Where(x => string.Equals(name(x), key, StringComparison.OrdinalIgnoreCase))];
        return found.Count == 1 ? found[0] : throw new McpException(found.Count == 0 ? $"No {what} \"{key}\"." : $"Several rows match the {what} \"{key}\": give the id.");
    }
}
