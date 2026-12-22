using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Api.Setup;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Partners;
using Gamma.Erp.Services.Posting;
using Charts = Gamma.Erp.Models.Charts;
using CostCenters = Gamma.Erp.Models.CostCenters;
using Documents = Gamma.Erp.Models.Documents;
using Employees = Gamma.Erp.Models.Employees;
using Opportunities = Gamma.Erp.Models.Opportunities;
using Partners = Gamma.Erp.Models.Partners;
using Products = Gamma.Erp.Models.Products;
using Transactions = Gamma.Erp.Models.Transactions;
using Units = Gamma.Erp.Models.Units;
using Users = Gamma.Erp.Models.Users;

namespace Gamma.Erp.Api;

public static partial class Endpoints
{
    private static void MapCurrenciesAndPayments(WebApplication app, RouteGroupBuilder api)
    {
        // Currencies and their rates by day.
        api.MapGet("/currencies", (Gamma.Erp.Services.Currencies.CurrencyService s, string? language, CancellationToken ct) => s.CurrenciesAsync(language ?? "en", ct))
            .WithTags("currencies").RequireScreen("currencies");
        api.MapPost("/currencies", (Gamma.Erp.Services.Currencies.CurrencyService s, Gamma.Erp.Services.Currencies.SaveCurrencyRequest currency, CancellationToken ct) =>
            s.SaveCurrencyAsync(currency, ct)).WithTags("currencies").RequireScreen("currencies").RequireAdministrator();
        api.MapDelete("/currencies/{id:guid}", async (Gamma.Erp.Services.Currencies.CurrencyService s, Guid id, CancellationToken ct) =>
        {
            await s.SwitchOffCurrencyAsync(id, ct);
            return Results.NoContent();
        }).WithTags("currencies").RequireScreen("currencies").RequireAdministrator();
        api.MapGet("/exchange-rates", (Gamma.Erp.Services.Currencies.CurrencyService s, Guid currency, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            s.RatesAsync(currency, from, to, ct)).WithTags("currencies").RequireScreen("currencies");
        api.MapPost("/exchange-rates", (Gamma.Erp.Services.Currencies.CurrencyService s, Gamma.Erp.Services.Currencies.SetRateRequest rate, CancellationToken ct) =>
            s.SetRateAsync(rate, ct)).WithTags("currencies").RequireScreen("currencies").RequireAdministrator();
        api.MapGet("/exchange-rates/rate", async (Gamma.Erp.Services.Currencies.CurrencyService s, Guid currency, DateOnly date, CancellationToken ct) =>
            Results.Ok(new { rate = await s.RateAsync(currency, date, ct) })).AnyUser("an exchange rate, the same for everyone in the company").WithTags("currencies");
        // Foreign-currency revaluation: the open invoices in another currency at a day's rate, and the draft that posts the differences.
        api.MapGet("/currency-revaluation", (Gamma.Erp.Services.Currencies.CurrencyRevaluation s, DateOnly date, CancellationToken ct) => s.PreviewAsync(date, ct))
            .WithTags("currencies").RequireScreen("currency-revaluation");
        api.MapPost("/currency-revaluation/draft", (Gamma.Erp.Services.Currencies.CurrencyRevaluation s, DateOnly date, CancellationToken ct) => s.MakeDraftAsync(date, ct))
            .WithTags("currencies").RequireScreen("currency-revaluation");
        // Re-map a period: a chart's past entries brought to today's account mapping, as a draft group adjustment.
        api.MapGet("/chart-remap", (Gamma.Erp.Services.Posting.ChartRemap s, Guid chartCategoryId, DateOnly from, DateOnly to, CancellationToken ct) =>
            s.PreviewAsync(new Gamma.Erp.Services.Posting.RemapInput(chartCategoryId, from, to), ct)).WithTags("accounting").RequireScreen("chart-remap");
        api.MapPost("/chart-remap/draft", (Gamma.Erp.Services.Posting.ChartRemap s, Gamma.Erp.Services.Posting.RemapInput input, CancellationToken ct) => s.MakeDraftAsync(input, ct))
            .WithTags("accounting").RequireScreen("chart-remap");
        // Payment runs: the open supplier invoices due by a day, the draft payments that pay them, and the SEPA file of approved or posted payments.
        api.MapGet("/payment-run", (Gamma.Erp.Services.Banking.PaymentRuns s, DateOnly dueBy, [Microsoft.AspNetCore.Mvc.FromQuery] Guid[]? partnerIds, CancellationToken ct) =>
            s.PreviewAsync(dueBy, partnerIds, ct)).WithTags("banking").RequireScreen("payment-run");
        api.MapPost("/payment-run/drafts", (Gamma.Erp.Services.Banking.PaymentRuns s, Gamma.Erp.Services.Banking.PaymentRunInput input, CancellationToken ct) =>
            s.MakeDraftsAsync(input, ct)).WithTags("banking").RequireScreen("payment-run");
        api.MapPost("/payment-run/sepa", async (Gamma.Erp.Services.Banking.PaymentRuns s, Guid[] paymentIds, CancellationToken ct) =>
        {
            var file = await s.SepaAsync(paymentIds, ct).ConfigureAwait(false);
            return Results.File(System.Text.Encoding.UTF8.GetBytes(file.Xml), "application/xml", file.FileName);
        }).WithTags("banking").RequireScreen("payment-run");
    }
}
