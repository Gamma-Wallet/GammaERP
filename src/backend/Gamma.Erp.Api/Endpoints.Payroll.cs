using Gamma.Erp.Services.Payroll;

namespace Gamma.Erp.Api;

public static partial class Endpoints
{
    private const string PayRatesScreen = "pay-rates";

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
    }
}
