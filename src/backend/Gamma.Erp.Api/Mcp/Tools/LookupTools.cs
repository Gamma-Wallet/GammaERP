using System.ComponentModel;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Pos;
using Gamma.Erp.Services.Stock;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>
/// Small answers the screens read while a person works (the founder, 2026-12-19: everything also from Claude): the rate a document of a day takes, the lots a
/// place holds of a product, one shift's summary and the point of sale a place works as. Read only, with the same rights as their routes.
/// </summary>
[McpServerToolType]
public sealed class LookupTools(ErpDbContext db, RequestContext request, Visibility visibility, CurrencyService currencies, LotService lots, PosShifts shifts)
{
    [AnyUser("a currency's rate on a day, as the document editor proposes it")]
    [McpServerTool(Name = "exchange_rate_on", Title = "The rate a document of a day takes", ReadOnly = true)]
    [Description("The exchange rate a document of a day takes for a currency: the latest saved rate on or before that day (one unit in the company's own currency); null when none is saved.")]
    public Task<object> RateOnAsync([Description("The currency's id (list_currencies).")] Guid currency, [Description("The day (yyyy-mm-dd).")] DateOnly date,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return new { currency, date, rate = await currencies.RateAsync(currency, date, ct).ConfigureAwait(false) };
        });

    [AnyUser("which lots a place holds, as the document editor offers them on a line")]
    [McpServerTool(Name = "lots_held", Title = "Lots a place holds of a product", ReadOnly = true)]
    [Description("The lots a place holds of a product (with quantity, expiry, and expired: true when it expired and its type refuses expired lots, so a bill to a client is refused), to choose lots on a document line; left out the product, the ids of the products tracked by lots.")]
    public Task<object> LotsHeldAsync([Description("Optional: the product (id, code or name).")] string? product = null, [Description("With product: the place, the holder (id, code or name).")] string? holder = null,
        [Description("Optional: the unit (id, code or name).")] string? unit = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            if (string.IsNullOrWhiteSpace(product))
            {
                return new { trackedProducts = await lots.TrackedAsync(ct).ConfigureAwait(false) };
            }

            var p = await Registers.ElementAsync(s => Registers.Products(db, request, visibility).LookupAsync(null, null, s, Registers.English, 1, Registers.MaxPage, ct), product, "product")
                .ConfigureAwait(false);
            var h = await Registers.ElementAsync(s => Registers.CostCenters(db, request, visibility).LookupAsync(null, null, s, Registers.English, 1, Registers.MaxPage, ct),
                holder ?? throw new McpException("Give the holder (the place)."), "cost centre").ConfigureAwait(false);
            Guid? u = string.IsNullOrWhiteSpace(unit) ? null
                : await Registers.ElementAsync(s => Registers.Units(db, request, visibility).LookupAsync(null, null, s, Registers.English, 1, Registers.MaxPage, ct), unit, "unit").ConfigureAwait(false);
            return await lots.HeldAsync(p, h, u, ct).ConfigureAwait(false);
        });

    [Screen("pos")]
    [McpServerTool(Name = "pos_shift_detail", Title = "One shift's summary", ReadOnly = true)]
    [Description("One till shift's summary by its id (pos_shift list gives the ids): opened and closed by and when, the opening cash, what it took by payment method and, for a closed shift, the counted cash and the difference. Needs the POS screen.")]
    public Task<object> ShiftAsync([Description("The shift's id.")] Guid shift, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return await shifts.SummaryAsync(shift, Registers.English, ct).ConfigureAwait(false);
        });

    [AnyUser("which till a place sells from")]
    [McpServerTool(Name = "point_of_sale_of", Title = "The point of sale a place works as", ReadOnly = true)]
    [Description("The point of sale a place works as (a till works as its shop); null when it is none.")]
    public Task<object> PointOfSaleOfAsync([Description("The place's (cost centre's) id.")] Guid place, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return new { place, pointOfSaleId = await PosPlaces.PointOfSaleOfAsync(db, place, ct).ConfigureAwait(false) };
        });
}
