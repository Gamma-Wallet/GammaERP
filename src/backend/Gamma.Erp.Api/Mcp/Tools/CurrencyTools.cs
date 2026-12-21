using System.ComponentModel;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Entities;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>An exchange rate as Claude gives it.</summary>
public sealed record RateInput(
    [property: Description("The currency: code (e.g. EUR) or id.")] string Currency,
    [property: Description("The day (yyyy-mm-dd).")] DateOnly Date,
    [property: Description("One unit of the currency in the company's own currency, above 0.")] decimal Rate);

/// <summary>Currencies and their daily rates, behind the Currencies screen as their routes are; setting rates is for administrators, as there.</summary>
[McpServerToolType]
public sealed class CurrencyTools(CurrencyService currencies, CurrencyRevaluation revaluation, ErpDbContext db, RequestContext request, Visibility visibility)
{
    private const string Screen = "currencies";
    private const string RevaluationScreen = "currency-revaluation";

    [McpServerTool(Name = "list_currencies", Title = "Currencies", ReadOnly = true)]
    [Description("The company's currencies: id, code, name, and which is its own (base) currency, the LCU.")]
    public Task<object> ListCurrenciesAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            return await currencies.CurrenciesAsync(Registers.English, ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "exchange_rates", Title = "Exchange rates of a currency", ReadOnly = true)]
    [Description("A currency's saved daily rates in a period (one unit in the company's own currency), oldest first. A document of a day takes the latest rate on or before that day.")]
    public Task<object> ExchangeRatesAsync([Description("The currency: code or id.")] string currency,
        [Description("Optional: from (yyyy-mm-dd).")] DateOnly? from = null, [Description("Optional: to (yyyy-mm-dd).")] DateOnly? to = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            var id = await CurrencyAsync(currency, ct).ConfigureAwait(false);
            var rates = await currencies.RatesAsync(id, from, to, ct).ConfigureAwait(false);
            return rates.Select(r => new { date = r.RateDate, r.Rate });
        });

    [McpServerTool(Name = "set_exchange_rates", Title = "Save exchange rates", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Saves one or more daily exchange rates (a rate already saved for that day is changed, the old one kept as history). All are saved or none. Administrators only. First show the user the rates and where they come from and get an explicit yes; then confirm=true. Returns what was saved.")]
    public Task<object> SetExchangeRatesAsync(
        [Description("True only after the user said yes to these rates.")] bool confirm,
        [Description("The rates: currency, day, rate (one unit in the company's own currency).")] IReadOnlyList<RateInput> rates, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the rates to save and their source");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            Registers.Administrator(request);
            if (rates is not { Count: > 0 })
            {
                throw new McpException("Give at least one rate.");
            }

            var ids = new List<Guid>();
            foreach (var rate in rates)
            {
                ids.Add(await CurrencyAsync(rate.Currency, ct).ConfigureAwait(false));
            }

            var saved = new List<object>();
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            foreach (var (rate, i) in rates.Select((r, i) => (r, i)))
            {
                var row = await currencies.SetRateAsync(new SetRateRequest(ids[i], rate.Date, rate.Rate), ct).ConfigureAwait(false);
                saved.Add(new { currency = rate.Currency.Trim().ToUpperInvariant(), date = row.RateDate, row.Rate });
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return new { saved };
        });

    [McpServerTool(Name = "revalue_currency_preview", Title = "Foreign-currency revaluation: preview", ReadOnly = true)]
    [Description("The open invoices in another currency on a day and what revaluing them at that day's rate would write: open in their currency, the rate (null when the day has none: set it first), what each carries in the company's currency, its value at the rate and the difference (positive = exchange gain, negative = loss). Also the document type that posts it. Changes nothing. Needs the Revalue foreign currency screen.")]
    public Task<object> RevalueCurrencyPreviewAsync([Description("The day (yyyy-mm-dd), usually a month end.")] DateOnly date, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, RevaluationScreen, ct).ConfigureAwait(false);
            return await revaluation.PreviewAsync(date, ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "revalue_currency_make_draft", Title = "Foreign-currency revaluation: make the draft", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Makes a DRAFT revaluation of a day (never posted): a Revaluation sheet with one journal row per open invoice in another currency whose value changed at the day's rate. Posting the sheet (post_document with the returned id) writes each difference as an exchange gain or loss on the client's or supplier's account; later payments count from the revalued amount. First show the user the preview and get an explicit yes; then confirm=true. Needs the Revalue foreign currency screen.")]
    public Task<object> RevalueCurrencyMakeDraftAsync(
        [Description("True only after the user said yes to the preview.")] bool confirm,
        [Description("The day (yyyy-mm-dd).")] DateOnly date, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the revaluation preview of that day");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, RevaluationScreen, ct).ConfigureAwait(false);
            var draft = await revaluation.MakeDraftAsync(date, ct).ConfigureAwait(false);
            return new { draft.Id, draft.Code, draft.Lines, posted = false };
        });

    private async Task<Guid> CurrencyAsync(string given, CancellationToken ct)
    {
        var key = given.Trim();
        var all = await currencies.CurrenciesAsync(Registers.English, ct).ConfigureAwait(false);
        return all.FirstOrDefault(c => Registers.Is(c.Id, key) || string.Equals(c.Code, key, StringComparison.OrdinalIgnoreCase))?.Id
            ?? throw new McpException($"The company has no currency \"{key}\". It has: {string.Join(", ", all.Select(c => c.Code))}.");
    }
}
