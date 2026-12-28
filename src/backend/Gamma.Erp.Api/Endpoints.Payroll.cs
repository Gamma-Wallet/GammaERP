using Gamma.Erp.Services.Calculations;
using Gamma.Erp.Services.Payroll;

namespace Gamma.Erp.Api;

public static partial class Endpoints
{
    private const string PayRatesScreen = "pay-rates";
    private const string CalculationsScreen = "calculations";

    private static void MapPayroll(RouteGroupBuilder api)
    {
        // What each employee is paid per pay item, from a day on: the grid of everyone and the contract of one are the same rows.
        var pay = api.MapGroup("/pay-rates").WithTags("payroll");
        pay.MapGet("/{category}", (PayRates s, string category, DateOnly? day, string? language, CancellationToken ct) =>
            s.GridAsync(category, day ?? DateOnly.FromDateTime(DateTime.Today), language ?? "en", ct)).RequireScreen(PayRatesScreen);
        pay.MapGet("/{category}/employees/{employee:guid}", async (PayRates s, string category, Guid employee, string? language, CancellationToken ct) =>
            await s.ContractAsync(category, employee, language ?? "en", ct) is { } contract ? Results.Ok(contract) : Results.NotFound())
            .Produces<PayContractDto>().RequireScreen(PayRatesScreen);
        pay.MapPost("/{category}", (PayRates s, string category, SavePayRatesRequest rates, CancellationToken ct) => s.SaveAsync(category, rates, ct)).RequireScreen(PayRatesScreen);
        pay.MapDelete("/rows/{id:guid}", async (PayRates s, Guid id, CancellationToken ct) =>
        {
            await s.RemoveAsync(id, ct);
            return Results.NoContent();
        }).RequireScreen(PayRatesScreen);

        // The rates and formulas a document type's calculated lines come from; the category of documents is the menu item's.
        var sums = api.MapGroup("/calculations").WithTags("payroll");
        sums.MapGet("/{category}", (CalculationSetup s, string category, DateOnly? day, string? language, CancellationToken ct) =>
            s.ReadAsync(category, day ?? DateOnly.FromDateTime(DateTime.Today), language ?? "en", ct)).RequireScreen(CalculationsScreen);
        sums.MapPost("/rates", (CalculationSetup s, SaveCalculationRateRequest rate, string? language, CancellationToken ct) => s.SaveRateAsync(rate, language ?? "en", ct)).RequireScreen(CalculationsScreen);
        sums.MapPost("/{category}/rules", (CalculationSetup s, string category, SaveCalculationRuleRequest rule, CancellationToken ct) => s.SaveRuleAsync(category, rule, ct)).RequireScreen(CalculationsScreen);
        sums.MapPost("/{category}/try", (CalculationSetup s, string category, TryCalculationRequest trial, string? language, CancellationToken ct) =>
            s.TryAsync(category, trial, language ?? "en", ct)).RequireScreen(CalculationsScreen);
        sums.MapDelete("/rates/{id:guid}", async (CalculationSetup s, Guid id, CancellationToken ct) =>
        {
            await s.RemoveRateAsync(id, ct);
            return Results.NoContent();
        }).RequireScreen(CalculationsScreen);
        sums.MapDelete("/{category}/rules/{id:guid}", async (CalculationSetup s, string category, Guid id, CancellationToken ct) =>
        {
            await s.RemoveRuleAsync(category, id, ct);
            return Results.NoContent();
        }).RequireScreen(CalculationsScreen);
    }
}
