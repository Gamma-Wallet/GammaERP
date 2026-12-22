using Gamma.Erp.Models.Users;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Users;

/// <summary>A saved view as a list offers it: whether the signed-in user wrote it, and who did.</summary>
public sealed record ViewDto(Guid Id, string List, string Name, string Query, bool Shared, bool Mine);

/// <summary>A view to save: the list, its name, the query and whether the company's users see it.</summary>
public sealed record NewView(string? List, string? Name, string? Query, bool Shared);

/// <summary>
/// Saved views of the lists (the 2026-12-22 redesign): each user saves and removes their own, and sees the views the company's users shared.
/// A screen preference: it changes no business data, and a view only rebuilds a list the user may already open.
/// </summary>
public sealed class ViewService(ErpDbContext db, RequestContext request, Visibility visibility)
{
    public const int MaxList = 400;
    public const int MaxName = 200;
    public const int MaxQuery = 2000;
    public const int MaxCount = 100;

    /// <summary>The views of one list: the user's own, then the shared ones of the company, each by name.</summary>
    public async Task<IReadOnlyList<ViewDto>> OfListAsync(string? list, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var user = request.UserId!.Value;
        var key = list?.Trim() ?? "";
        var rows = await db.Set<UserView>().AsNoTracking()
            .Where(v => v.Active && v.OwnerId == company && v.List == key && (v.UserId == user || v.Shared))
            .ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.OrderBy(v => v.UserId == user ? 0 : 1).ThenBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase).Select(v => Dto(v, user))];
    }

    /// <summary>Saves a view; the user's view of the same name on the same list is replaced (a new version, the old one kept in history).</summary>
    public async Task<ViewDto> SaveAsync(NewView made, CancellationToken ct)
    {
        var list = made?.List?.Trim() ?? "";
        var name = made?.Name?.Trim() ?? "";
        var query = (made?.Query ?? "").Trim().TrimStart('?');
        if (!list.StartsWith('/') || list.StartsWith("//", StringComparison.Ordinal) || list.Contains('?') || list.Length > MaxList)
        {
            throw ValidationException.For("list", $"A view belongs to a list's address, from the first slash and without a query, up to {MaxList} characters.");
        }

        if (name.Length is 0 or > MaxName)
        {
            throw ValidationException.For("name", $"A view has a name of 1 to {MaxName} characters.");
        }

        if (query.Length > MaxQuery)
        {
            throw ValidationException.For("query", $"A view's filters take up to {MaxQuery} characters.");
        }

        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var user = request.UserId!.Value;
        var mine = await db.Set<UserView>().Where(v => v.Active && v.OwnerId == company && v.UserId == user).ToListAsync(ct).ConfigureAwait(false);
        if (mine.FirstOrDefault(v => v.List == list && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) is { } same)
        {
            same.Query = query;
            same.Shared = made!.Shared;
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return Dto(same, user);
        }

        if (mine.Count >= MaxCount)
        {
            throw ValidationException.For("name", $"A user keeps up to {MaxCount} saved views: remove one first.");
        }

        var view = new UserView { UserId = user, OwnerId = company, List = list, Name = name, Query = query, Shared = made!.Shared };
        db.Add(view);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Dto(view, user);
    }

    /// <summary>Removes one of the user's own views; a view shared by someone else is theirs to remove.</summary>
    public async Task RemoveAsync(Guid id, CancellationToken ct)
    {
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var user = request.UserId!.Value;
        var view = await db.Set<UserView>().FirstOrDefaultAsync(v => v.Active && v.Id == id && v.OwnerId == company && v.UserId == user, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("id", "There is no such view of yours.");
        view.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Saved views belong to a company: choose one of its nodes.");

    private static ViewDto Dto(UserView v, Guid user) => new(v.Id, v.List, v.Name, v.Query, v.Shared, v.UserId == user);
}
