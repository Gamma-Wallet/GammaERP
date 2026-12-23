using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Fiscalisation;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>
/// Where a button of the home page leads: a screen of the menu (its key, parameter and document category), or, with a <c>NewTypeId</c>, an empty document of
/// that type in <c>DocumentCategoryId</c>. <c>Query</c> is what the screen opens filtered on.
/// </summary>
public sealed record HomeTargetDto(string? Screen, string? Parameter, Guid? DocumentCategoryId, Guid? NewTypeId, IReadOnlyDictionary<string, string> Query);

/// <summary>A button of a panel.</summary>
public sealed record HomeTileDto(Guid Id, string? Code, string? Name, string? Icon, HomeTargetDto Opens);

/// <summary>A panel of operations with the buttons the user may use, in their order.</summary>
public sealed record HomePanelDto(Guid Id, string? Code, string? Name, string? Icon, IReadOnlyList<HomeTileDto> Tiles);

/// <summary>The home page's operations, and which to-do figures the user has.</summary>
public sealed record HomeDto(IReadOnlyList<HomePanelDto> Panels, IReadOnlyList<string> ToDo);

/// <summary>A to-do figure: how many, for how much where it is money, in the company's currency, and the screen that deals with it.</summary>
public sealed record HomeToDoDto(Guid Id, string? Code, string? Name, string? Detail, string Kind, string? Icon, int Count, decimal? Amount, HomeTargetDto Opens);

public sealed record HomeToDoListDto(string? Currency, IReadOnlyList<HomeToDoDto> Items);

/// <summary>
/// The home page: the panels of operations and the "To do today" figures the company configured (<see cref="HomeTile"/>). A button that opens a screen shows
/// to whoever has that screen in their menu; one that opens a new document, to whoever was given its type. Nothing here writes, posts or sends.
/// </summary>
public sealed class HomeService(ErpDbContext db, RequestContext request, Visibility visibility, DocumentService documents, Approvals approvals, OpenItems openItems,
    ContractBillingService billing, EasyPosFiscalisation fiscal, TimeProvider clock)
{
    public const string ToApprove = nameof(ToApprove), Drafts = nameof(Drafts), OverdueClients = nameof(OverdueClients), DueSuppliers = nameof(DueSuppliers), BankLines = nameof(BankLines),
        NotFiscalised = nameof(NotFiscalised), Renewals = nameof(Renewals);

    /// <summary>What can be counted.</summary>
    public static readonly IReadOnlyList<string> Counts = [ToApprove, Drafts, OverdueClients, DueSuppliers, BankLines, NotFiscalised, Renewals];

    /// <summary>How far ahead a contract's end is on the list: what the Renewals screen opens on.</summary>
    private const int RenewalDays = 60;

    /// <summary>The panels and their buttons, those the user may use; a panel with none is left out.</summary>
    public async Task<HomeDto> HomeAsync(string language, CancellationToken ct)
    {
        var (tiles, menu, shown) = await ReadAsync(ct).ConfigureAwait(false);
        var types = (await documents.Entities.TypesAsync(ct).ConfigureAwait(false)).Where(t => t.Active && t.Id is not null).ToDictionary(t => t.Id!.Value);
        var given = await documents.AllowedTypesAsync(null, ct).ConfigureAwait(false);
        var allowed = given.Select(t => t.Id!.Value).ToHashSet();
        // As in the menu: a documents item with no type the user was given is left out.
        var listed = given.SelectMany(t => t.CategoryIds).ToHashSet();
        var children = tiles.Where(t => t.Count is null).ToLookup(t => t.IdSup);
        var panels = new List<HomePanelDto>();
        foreach (var panel in children[null].Where(t => t.MenuId is null && t.DocumentTypeId is null))
        {
            var buttons = new List<HomeTileDto>();
            foreach (var tile in children[panel.Id])
            {
                if (tile.MenuId is { } menuId)
                {
                    // The type of a button that opens a screen: a company that does not work with it (no point of sale, no repairs) does not see the button.
                    if (menu.TryGetValue(menuId, out var item) && shown.Contains(menuId) && (item.DocumentCategoryId is not { } documentsOf || listed.Contains(documentsOf))
                        && (tile.DocumentTypeId is not { } needed || types.ContainsKey(needed)))
                    {
                        buttons.Add(new HomeTileDto(tile.Id, tile.Code, tile.Name?.In(language) ?? item.Name?.In(language), tile.Icon ?? item.Icon, Opens(tile, item)));
                    }
                }
                else if (tile.DocumentTypeId is { } typeId && allowed.Contains(typeId) && types[typeId] is { } type
                    && (tile.DocumentCategoryId is { } own && type.CategoryIds.Contains(own) ? own : type.CategoryIds.Cast<Guid?>().FirstOrDefault()) is { } category)
                {
                    buttons.Add(new HomeTileDto(tile.Id, tile.Code, tile.Name?.In(language) ?? type.Name.GetValueOrDefault(language) ?? type.Name.GetValueOrDefault("en"), tile.Icon,
                        new HomeTargetDto(null, null, category, typeId, QueryOf(tile))));
                }
            }

            if (buttons.Count > 0)
            {
                panels.Add(new HomePanelDto(panel.Id, panel.Code, panel.Name?.In(language), panel.Icon, buttons));
            }
        }

        return new HomeDto(panels, [.. ToDoTiles(tiles, menu, shown).Select(t => t.Count!).Distinct()]);
    }

    /// <summary>What waits for the user today: each configured figure whose screen they have, those above zero only.</summary>
    public async Task<HomeToDoListDto> ToDoAsync(string language, CancellationToken ct)
    {
        var (tiles, menu, shown) = await ReadAsync(ct).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        IReadOnlyList<OpenItemDto>? open = null;
        async Task<IReadOnlyList<OpenItemDto>> OpenAsync() => open ??= await openItems.ListAsync(today, null, ct).ConfigureAwait(false);

        var items = new List<HomeToDoDto>();
        foreach (var tile in ToDoTiles(tiles, menu, shown))
        {
            if (tile.Count == Drafts)
            {
                // A figure per documents item of the menu, or of the one item named: each opens its own list of drafts.
                var lists = menu.Values.Where(m => m.IsElement && m.DocumentCategoryId is not null && shown.Contains(m.Id) && (tile.MenuId is null || m.Id == tile.MenuId))
                    .OrderBy(m => m.SortOrder).ThenBy(m => m.Code, StringComparer.Ordinal);
                foreach (var list in lists)
                {
                    if (await documents.DraftsToPostAsync(list.DocumentCategoryId!.Value, ct).ConfigureAwait(false) is > 0 and var drafts)
                    {
                        items.Add(Item(tile, list, drafts, null, list.Name?.In(language)));
                    }
                }

                continue;
            }

            var item = menu[tile.MenuId!.Value];
            var (count, amount) = tile.Count switch
            {
                ToApprove => ((await approvals.WaitingAsync(language, ct).ConfigureAwait(false)).Count(a => a.CanApprove), (decimal?)null),
                OverdueClients => Sum((await OpenAsync().ConfigureAwait(false)).Where(i => i.Receivable && i.DaysOverdue > 0)),
                DueSuppliers => Sum((await OpenAsync().ConfigureAwait(false)).Where(i => !i.Receivable && (i.DueDate ?? i.Date) <= today)),
                BankLines => (await BankLinesAsync(ct).ConfigureAwait(false), null),
                NotFiscalised => (await NotFiscalisedAsync(ct).ConfigureAwait(false), null),
                Renewals => ((await billing.RenewalsAsync(RenewalDays, ct).ConfigureAwait(false)).Count, null),
                _ => (0, null),
            };
            if (count > 0)
            {
                items.Add(Item(tile, item, count, amount, null));
            }
        }

        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false);
        var currency = await db.Set<Currency>().AsNoTracking().Where(c => c.Active && c.OwnerId == company && c.IsBase).Select(c => c.Code).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return new HomeToDoListDto(currency, items);

        HomeToDoDto Item(HomeTile tile, Menu screen, int count, decimal? amount, string? detail) =>
            new(tile.Id, tile.Code, tile.Name?.In(language) ?? screen.Name?.In(language), detail, tile.Count!, tile.Icon ?? screen.Icon, count, amount, Opens(tile, screen));
    }

    private static (int Count, decimal? Amount) Sum(IEnumerable<OpenItemDto> items)
    {
        var list = items.ToList();
        return (list.Count, list.Sum(i => i.Open));
    }

    /// <summary>The company's rows, in their order, and the menu with what the user sees of it.</summary>
    private async Task<(List<HomeTile> Tiles, Dictionary<Guid, Menu> Menu, HashSet<Guid> Shown)> ReadAsync(CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var tiles = await db.Set<HomeTile>().AsNoTracking().Where(t => t.Active && t.OwnerId != null && nodes.Contains(t.OwnerId.Value)).OrderBy(t => t.SortOrder).ThenBy(t => t.Code)
            .ToListAsync(ct).ConfigureAwait(false);
        var (menu, shown) = await visibility.MenuAsync(ct).ConfigureAwait(false);
        return (tiles, menu.ToDictionary(m => m.Id), shown);
    }

    // A figure shows to whoever has the screen that deals with it; drafts with no screen named, to anyone with a documents item.
    private static IEnumerable<HomeTile> ToDoTiles(List<HomeTile> tiles, Dictionary<Guid, Menu> menu, HashSet<Guid> shown) =>
        tiles.Where(t => t.Count is not null && (t.MenuId is { } id ? menu.ContainsKey(id) && shown.Contains(id) : t.Count == Drafts));

    private static HomeTargetDto Opens(HomeTile tile, Menu item)
    {
        var query = new Dictionary<string, string>(QueryOf(tile), StringComparer.Ordinal);
        if (tile.PartnerCategoryId is { } partners)
        {
            query["category"] = partners.ToString();
        }

        if (tile.DocumentCategoryId is { } category)
        {
            query["documentCategory"] = category.ToString();
        }

        return new HomeTargetDto(item.Screen, item.Parameter, item.DocumentCategoryId, null, query);
    }

    private static Dictionary<string, string> QueryOf(HomeTile tile) =>
        (tile.Query ?? "").Split('&', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Split('=', 2)).Where(p => p.Length == 2 && p[0].Length > 0)
            .GroupBy(p => p[0], StringComparer.Ordinal).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.Last()[1]), StringComparer.Ordinal);

    // The lines of the bank statements no document is matched to and nobody set aside.
    private async Task<int> BankLinesAsync(CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        var statements = db.Set<BankStatement>().Where(s => s.Active && s.OwnerId != null && companies.Contains(s.OwnerId.Value)).Select(s => s.Id);
        return await db.Set<BankStatementLine>().AsNoTracking().CountAsync(l => l.Active && l.DocumentId == null && !l.Ignored && statements.Contains(l.StatementId), ct).ConfigureAwait(false);
    }

    // The fiscal register belongs to administrators: receipts refused or without an answer, and posted documents that have no receipt at all.
    private async Task<int> NotFiscalisedAsync(CancellationToken ct)
    {
        if (!request.IsAdministrator || await visibility.CompanyAsync(ct).ConfigureAwait(false) is not { } company)
        {
            return 0;
        }

        var open = await db.Set<FiscalReceipt>().AsNoTracking().CountAsync(r => r.Active && r.OwnerId == company && (r.Status == "Declared" || r.Status == "Refused"), ct).ConfigureAwait(false);
        return open + (await fiscal.NotSentAsync(1, ct).ConfigureAwait(false)).Total;
    }
}
