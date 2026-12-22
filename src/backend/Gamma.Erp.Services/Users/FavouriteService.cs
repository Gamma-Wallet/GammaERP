using Gamma.Erp.Models.Users;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Users;

/// <summary>A pinned screen as the side menu shows it.</summary>
public sealed record FavouriteDto(Guid Id, string Route, string Title, int SortOrder);

/// <summary>A screen to pin: its address and the name shown.</summary>
public sealed record NewFavourite(string? Route, string? Title);

/// <summary>
/// The signed-in user's favourites in the company they work in (the 2026-12-22 redesign): each user pins, orders and removes only their own.
/// A screen preference: it changes no business data.
/// </summary>
public sealed class FavouriteService(ErpDbContext db, RequestContext request, Visibility visibility)
{
    public const int MaxRoute = 400;
    public const int MaxTitle = 200;
    public const int MaxCount = 50;

    public async Task<IReadOnlyList<FavouriteDto>> MineAsync(CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        return [.. (await Mine(company).AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.CreatedOn).ToListAsync(ct).ConfigureAwait(false)).Select(Dto)];
    }

    /// <summary>Pins a screen at the end of the list; one already pinned is returned as it is.</summary>
    public async Task<FavouriteDto> AddAsync(NewFavourite made, CancellationToken ct)
    {
        var route = made?.Route?.Trim() ?? "";
        var title = made?.Title?.Trim() ?? "";
        if (!route.StartsWith('/') || route.StartsWith("//", StringComparison.Ordinal) || route.Length > MaxRoute)
        {
            throw ValidationException.For("route", $"A favourite is a screen's address, from the first slash, up to {MaxRoute} characters.");
        }

        if (title.Length is 0 or > MaxTitle)
        {
            throw ValidationException.For("title", $"A favourite has a name of 1 to {MaxTitle} characters.");
        }

        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var mine = await Mine(company).ToListAsync(ct).ConfigureAwait(false);
        if (mine.FirstOrDefault(f => f.Route == route) is { } found)
        {
            return Dto(found);
        }

        if (mine.Count >= MaxCount)
        {
            throw ValidationException.For("route", $"A user keeps up to {MaxCount} favourites: remove one first.");
        }

        var favourite = new UserFavourite { UserId = request.UserId!.Value, OwnerId = company, Route = route, Title = title, SortOrder = mine.Count == 0 ? 1 : mine.Max(f => f.SortOrder) + 1 };
        db.Add(favourite);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Dto(favourite);
    }

    public async Task RemoveAsync(Guid id, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var favourite = await Mine(company).FirstOrDefaultAsync(f => f.Id == id, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("id", "There is no such favourite.");
        favourite.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Puts the user's favourites in the order given; those not named keep their place after them.</summary>
    public async Task<IReadOnlyList<FavouriteDto>> OrderAsync(IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var mine = await Mine(company).OrderBy(f => f.SortOrder).ThenBy(f => f.CreatedOn).ToListAsync(ct).ConfigureAwait(false);
        var ordered = (ids ?? []).Distinct().Select(id => mine.FirstOrDefault(f => f.Id == id) ?? throw ValidationException.For("ids", "There is no such favourite."))
            .Concat(mine.Where(f => !(ids ?? []).Contains(f.Id))).ToList();
        for (var i = 0; i < ordered.Count; i++)
        {
            if (ordered[i].SortOrder != i + 1)
            {
                ordered[i].SortOrder = i + 1;
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return [.. ordered.Select(Dto)];
    }

    private IQueryable<UserFavourite> Mine(Guid company) =>
        db.Set<UserFavourite>().Where(f => f.Active && f.UserId == request.UserId!.Value && f.OwnerId == company);

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Favourites belong to a company: choose one of its nodes.");

    private static FavouriteDto Dto(UserFavourite f) => new(f.Id, f.Route, f.Title, f.SortOrder);
}
