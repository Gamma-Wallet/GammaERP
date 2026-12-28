using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Entities;

public sealed partial class EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>
{
    // ---------- Elements ----------

    /// <summary>The largest page a list returns.</summary>
    public const int MaxPageSize = 500;

    /// <summary>
    /// One page of the elements of a category and those below it, optionally of one type and matching a name or code. Paged in the
    /// database: page numbers from 1, in the order the rows were made (the ids are
    /// time-ordered), with the number of pages.
    /// </summary>
    public async Task<PageDto<ElementDto>> ElementsAsync(Guid categoryId, Guid? typeId, string? search, int page, int pageSize, CancellationToken ct)
    {
        (page, pageSize) = (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));
        if (await VisibleInCategoryAsync(categoryId, search, ct).ConfigureAwait(false) is not { } query)
        {
            return new PageDto<ElementDto>([], 0, page, pageSize);
        }

        if (typeId is { } t)
        {
            query = query.Where(e => e.TypeId == t);
        }

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var rows = await query.OrderBy(e => e.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct).ConfigureAwait(false);
        return new PageDto<ElementDto>([.. rows.Select(e => ToDto(e, [], [], [], []))], total, page, pageSize);
    }

    /// <summary>The rows the request's nodes hold that are in no active category (a user whose roles were all switched off); administrators only.</summary>
    public async Task<IReadOnlyList<ElementDto>> WithoutCategoryAsync(CancellationToken ct)
    {
        if (!request.IsAdministrator)
        {
            return [];
        }

        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var activeCategories = db.Set<TCategory>().Where(c => c.Active).Select(c => c.Id);
        var linked = db.Set<TElementCategory>().Where(l => activeCategories.Contains(l.CategoryId)).Select(l => l.ElementId);
        var rows = await db.Set<TElement>().AsNoTracking().Where(e => e.Active && (e.OwnerId == null || nodes.Contains(e.OwnerId.Value)) && !linked.Contains(e.Id))
            .OrderBy(e => e.Code).Take(MaxPageSize).ToListAsync(ct).ConfigureAwait(false);
        return [.. rows.Select(e => ToDto(e, [], [], [], []))];
    }

    /// <summary>
    /// The active elements of a category and of every category below it that the request may see (its rights on each category, its nodes — what they own, and
    /// the cost centres that are themselves one of them (B15) — and for "read own" only the elements given to the user or one of the user's roles),
    /// matching the search when there is one; null when it may read none of these categories.
    /// </summary>
    public async Task<IQueryable<TElement>?> VisibleInCategoryAsync(Guid categoryId, string? search, CancellationToken ct) =>
        await VisibleAsync(await BelowAsync(categoryId, ct).ConfigureAwait(false), search, null, ct).ConfigureAwait(false);

    /// <summary>
    /// What a scope offers of this entity: the elements of a category and those below it, or of every category the request may read, optionally of one
    /// type; null when it may read none of them.
    /// </summary>
    public async Task<IQueryable<TElement>?> ReadableAsync(Guid? categoryId, Guid? typeId, string? search, Guid? within, CancellationToken ct)
    {
        var categories = categoryId is { } one ? await BelowAsync(one, ct).ConfigureAwait(false)
            : (await CategoriesAsync(ct).ConfigureAwait(false)).Where(c => c.Id is not null).Select(c => c.Id!.Value).ToHashSet();
        var query = await VisibleAsync(categories, search, within, ct).ConfigureAwait(false);
        return typeId is { } type ? query?.Where(e => e.TypeId == type) : query;
    }

    private async Task<IQueryable<TElement>?> VisibleAsync(IReadOnlyCollection<Guid> categories, string? search, Guid? within, CancellationToken ct)
    {
        var rights = await visibility.RightsAsync(Table, categories, ct).ConfigureAwait(false);
        var seesAll = rights.Where(r => r.Value.SeesAll).Select(r => r.Key).ToList();
        var readsOwn = rights.Where(r => !r.Value.SeesAll && r.Value.ReadOwn).Select(r => r.Key).ToList();
        if (seesAll.Count == 0 && readsOwn.Count == 0)
        {
            return null;
        }

        var nodes = await visibility.NodesWithinAsync(within, ct).ConfigureAwait(false);
        var userId = request.UserId;
        var roles = request.RoleIds.ToList();
        var inAll = db.Set<TElementCategory>().Where(l => seesAll.Contains(l.CategoryId)).Select(l => l.ElementId);
        // Read own: only the elements given to the user or to one of the user's roles.
        var inOwn = db.Set<TElementCategory>().Where(l => readsOwn.Contains(l.CategoryId)).Select(l => l.ElementId);
        var given = db.Set<TAccess>().Where(a => (a.UserId != null && a.UserId == userId) || (a.RoleId != null && roles.Contains(a.RoleId.Value)))
            .Select(a => a.ElementId);
        return (string.IsNullOrWhiteSpace(search) ? db.Set<TElement>() : Matching(search.Trim())).AsNoTracking()
            .Where(e => (e.OwnerId == null || nodes.Contains(e.OwnerId.Value) || nodes.Contains(e.Id)) && (inAll.Contains(e.Id) || (inOwn.Contains(e.Id) && given.Contains(e.Id))));
    }

    /// <summary>A category and every active category below it, at any depth: a list or a lookup of "Products" holds the products of its groups too, as posting reads it.</summary>
    private async Task<HashSet<Guid>> BelowAsync(Guid categoryId, CancellationToken ct)
    {
        var children = (await db.Set<TCategory>().AsNoTracking().Where(c => c.Active && c.IdSup != null).Select(c => new { c.Id, Parent = c.IdSup!.Value }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(c => c.Parent, c => c.Id);
        var below = new HashSet<Guid> { categoryId };
        var queue = new Queue<Guid>([categoryId]);
        while (queue.TryDequeue(out var category))
        {
            foreach (var child in children[category].Where(below.Add))
            {
                queue.Enqueue(child);
            }
        }

        return below;
    }

    /// <summary>
    /// The choices of a lookup property on this entity: the elements of one category and those below it, or of every category the
    /// request may read when none is named, optionally of one type and matching a code or name; by code, a page at a time. The same rights
    /// as the lists: read all / write / forward show the category's elements, read own only those given to the user or the user's roles.
    /// <paramref name="within"/>, a node above the request's up to its company, also lists the elements owned there and below it
    /// (<see cref="Visibility.NodesWithinAsync"/>).
    /// </summary>
    public async Task<PageDto<LookupOptionDto>> LookupAsync(Guid? categoryId, Guid? typeId, string? search, string language, int page, int pageSize,
        CancellationToken ct, Guid? within = null)
    {
        (page, pageSize) = (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));
        if (await ReadableAsync(categoryId, typeId, search, within, ct).ConfigureAwait(false) is not { } query)
        {
            return new PageDto<LookupOptionDto>([], 0, page, pageSize);
        }

        var total = await query.CountAsync(ct).ConfigureAwait(false);
        var rows = await query.OrderBy(e => e.Code).ThenBy(e => e.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct).ConfigureAwait(false);
        return new PageDto<LookupOptionDto>([.. rows.Select(e => new LookupOptionDto(e.Id, e.Code, e.Name.In(language) ?? ""))], total, page, pageSize);
    }

    /// <summary>One element with its categories, values and access; null when the request may not see it.</summary>
    public async Task<ElementDto?> ElementAsync(Guid id, CancellationToken ct)
    {
        var element = await VisibleAsync(await db.Set<TElement>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        if (element is null)
        {
            return null;
        }

        var categories = await db.Set<TElementCategory>().AsNoTracking().Where(l => l.ElementId == id).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        var access = await db.Set<TAccess>().AsNoTracking().Where(a => a.ElementId == id).ToListAsync(ct).ConfigureAwait(false);
        // An administrator sees every row, as in the lists (a user who lost every role is opened to give it one).
        if (!request.IsAdministrator && !await MaySeeAsync(categories, access, ct).ConfigureAwait(false))
        {
            return null;
        }

        // An employee's details (social insurance number, IBAN…) are for those who keep the staff register: whoever only picks staff on another screen
        // (a cashier) sees the name.
        var values = typeof(TElement) == typeof(Gamma.Erp.Models.Employees.Employee) && !await MayWriteElementAsync(id, ct).ConfigureAwait(false)
            && !await visibility.OpensScreenAsync(["entities"], ["employees"], ct).ConfigureAwait(false)
            ? [] : await db.Set<TInfo>().AsNoTracking().Where(v => v.ElementId == id).ToListAsync(ct).ConfigureAwait(false);
        return ToDto(element, categories, values, access.Where(a => a.UserId is not null).Select(a => a.UserId!.Value), access.Where(a => a.RoleId is not null).Select(a => a.RoleId!.Value));
    }

    public async Task<ElementDto> SaveElementAsync(ElementDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var name = Text(dto.Name) ?? throw ValidationException.For("name", "A name is required.");
        if (dto.CategoryIds.Count == 0)
        {
            throw ValidationException.For("categoryIds", "An element is in at least one category.");
        }

        if (!await MayWriteAsync(dto.CategoryIds, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("rights", "You may not write elements of this category.");
        }

        var type = await db.Set<TType>().FirstOrDefaultAsync(t => t.Id == dto.TypeId && t.Active, ct).ConfigureAwait(false);
        if (type is null || (type.OwnerId is { } owner && !(await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false)).Contains(owner)))
        {
            throw ValidationException.For("typeId", "The type does not exist.");
        }
        var element = dto.Id is { } id ? await VisibleAsync(await db.Set<TElement>().FirstOrDefaultAsync(e => e.Id == id, ct).ConfigureAwait(false), ct).ConfigureAwait(false) : null;
        if (dto.Id is not null && element is null)
        {
            throw ValidationException.For("id", "The element does not exist.");
        }

        // A change also needs the right to write the element where it is now, not only in the categories it goes to: a category the user only
        // reads is never left through a save (the 2026-12-22 review).
        if (element is not null && !await MayWriteElementAsync(element.Id, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("rights", "You may not write elements of this category.");
        }

        var parent = await ParentAsync(element?.Id, dto.IdSup, ct).ConfigureAwait(false);
        // Under a parent of the type above its own (a cash desk under a company), past folders of types (a restaurant, a kind of point of sale,
        // under a company), or of its own type (cm under m) — the founder, 2026-10-31.
        var above = type.IdSup;
        while (above is { } a && (parent is null || a != parent.TypeId)
            && await db.Set<TType>().AsNoTracking().Where(t => t.Id == a && !t.IsElement).Select(t => new { t.IdSup }).FirstOrDefaultAsync(ct).ConfigureAwait(false) is { } folder)
        {
            above = folder.IdSup;
        }

        if (parent is null ? above is not null : above != parent.TypeId && type.Id != parent.TypeId)
        {
            throw ValidationException.For("typeId", $"{ErrorCodes.TypeError}: an element's type must be a child of its parent's type or the same; one without a parent needs a top-level type.");
        }

        // Everything is checked before anything is added or a code is taken, so a refused save leaves nothing behind.
        if (Check is not null)
        {
            await Check(dto, ct).ConfigureAwait(false);
        }

        var values = await CheckValuesAsync(type.Id, dto.Values, ct).ConfigureAwait(false);
        // Only the siblings with the same name are read (the name is compared in SQL), never the whole table.
        var selfId = element?.Id;
        var idSup = dto.IdSup;
        var siblings = await Named(name).AsNoTracking().Where(e => e.IdSup == idSup && e.Id != selfId).ToListAsync(ct).ConfigureAwait(false);
        if (element is null)
        {
            var categoryIds = dto.CategoryIds.ToList();
            var candidates = siblings.Where(e => e.TypeId == dto.TypeId).Select(e => e.Id).ToList();
            var twins = await db.Set<TElementCategory>().Where(l => categoryIds.Contains(l.CategoryId) && candidates.Contains(l.ElementId))
                .Select(l => l.ElementId).ToListAsync(ct).ConfigureAwait(false);
            var code = string.IsNullOrWhiteSpace(dto.Code) ? null : dto.Code;
            if (siblings.Any(e => twins.Contains(e.Id)
                && (!CodeMakesUnique || (code is not null && string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase)))))
            {
                throw ValidationException.For("name", $"{ErrorCodes.NameError}: an element of this type with this name is already here in this category.");
            }

            element = new TElement { OwnerId = request.NodeId, Code = code ?? await NextCodeAsync(type, ct).ConfigureAwait(false) };
            db.Add(element);
        }
        else
        {
            if (!dto.Active && await db.Set<TElement>().AnyAsync(e => e.IdSup == element.Id, ct).ConfigureAwait(false))
            {
                throw ValidationException.For("active", $"{ErrorCodes.ChildrenExistError}: the element has active elements under it.");
            }

            var code = string.IsNullOrWhiteSpace(dto.Code) ? element.Code : dto.Code;
            if (siblings.Any(e => SameText(e.Description, Text(dto.Description))
                && (!CodeMakesUnique || string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase))))
            {
                throw ValidationException.For("name", $"{ErrorCodes.NameError}: an element with this name and description is already here.");
            }

            element.Code = string.IsNullOrWhiteSpace(dto.Code) ? element.Code : dto.Code;
        }

        (element.IdSup, element.TypeId, element.Name, element.Description, element.IsComposite, element.Active) =
            (dto.IdSup, dto.TypeId, name, Text(dto.Description), dto.IsComposite, dto.Active);
        TranslatedText.Complete(element, await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false));
        if (element is Gamma.Erp.Models.Products.Product product)
        {
            product.VatGroupId = dto.DefaultVatGroupId;
        }

        if (element is Gamma.Erp.Models.Partners.Partner partner)
        {
            if (dto.PaymentDays < 0)
            {
                throw ValidationException.For("paymentDays", "Payment days can't be below zero.");
            }

            partner.PaymentDays = dto.PaymentDays;
            if (!dto.Active && partner.Id != Guid.Empty)
            {
                await GeneralClientInUseAsync(partner.Id, ct).ConfigureAwait(false);
            }
        }

        if (element is Gamma.Erp.Models.Opportunities.Opportunity opportunity)
        {
            if (dto.Opportunity is not { PartnerId: not null, StageId: not null } fields)
            {
                throw ValidationException.For("opportunity", "An opportunity needs a client and a stage.");
            }

            // A stage whose outcome is lost (2) needs the reason, as a move on the Pipeline does.
            if (string.IsNullOrWhiteSpace(fields.LostReason)
                && await db.Set<Gamma.Erp.Models.Opportunities.OpportunityStage>().AsNoTracking().AnyAsync(s => s.Id == fields.StageId && s.Outcome == 2, ct).ConfigureAwait(false))
            {
                throw ValidationException.For("lostReason", "A lost opportunity needs the reason it was lost.");
            }

            (opportunity.PartnerId, opportunity.StageId, opportunity.Amount, opportunity.CurrencyId, opportunity.ExpectedClose, opportunity.OwnerUserId, opportunity.LostReason) =
                (fields.PartnerId, fields.StageId, fields.Amount, fields.CurrencyId, fields.ExpectedClose, fields.OwnerUserId, fields.LostReason);
        }

        Fill?.Invoke(element, dto, db.Entry(element).State == EntityState.Added);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        await ValuesAsync(element, values, ct).ConfigureAwait(false);
        await LinkAsync<TElementCategory>(l => l.ElementId == element.Id, l => l.CategoryId, dto.CategoryIds,
            c => new TElementCategory { ElementId = element.Id, CategoryId = c, OwnerId = element.OwnerId }, ct).ConfigureAwait(false);
        await LinkAsync<TAccess>(a => a.ElementId == element.Id && a.UserId != null, a => a.UserId!.Value, dto.AccessUserIds,
            u => new TAccess { ElementId = element.Id, UserId = u, OwnerId = element.OwnerId }, ct).ConfigureAwait(false);
        await LinkAsync<TAccess>(a => a.ElementId == element.Id && a.RoleId != null, a => a.RoleId!.Value, dto.AccessRoleIds,
            r => new TAccess { ElementId = element.Id, RoleId = r, OwnerId = element.OwnerId }, ct).ConfigureAwait(false);
        return (await ElementAsync(element.Id, ct).ConfigureAwait(false))!;
    }

    /// <summary>Every element the request sees, with its categories and values (the migration's export), read at once.</summary>
    public async Task<IReadOnlyList<ElementDto>> AllElementsAsync(CancellationToken ct)
    {
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var elements = await db.Set<TElement>().AsNoTracking().Where(e => e.OwnerId == null || nodes.Contains(e.OwnerId.Value)).OrderBy(e => e.Code).ToListAsync(ct).ConfigureAwait(false);
        var ids = elements.Select(e => e.Id).ToList();
        var categories = (await db.Set<TElementCategory>().AsNoTracking().Where(l => ids.Contains(l.ElementId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.ElementId, l => l.CategoryId);
        var access = (await db.Set<TAccess>().AsNoTracking().Where(a => ids.Contains(a.ElementId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(a => a.ElementId);
        var values = (await db.Set<TInfo>().AsNoTracking().Where(v => ids.Contains(v.ElementId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(v => v.ElementId);
        var seen = new List<ElementDto>();
        foreach (var element in elements)
        {
            var given = access[element.Id].ToList();
            if (request.IsAdministrator || await MaySeeAsync([.. categories[element.Id]], given, ct).ConfigureAwait(false))
            {
                seen.Add(ToDto(element, [.. categories[element.Id]], [.. values[element.Id]], given.Where(a => a.UserId is not null).Select(a => a.UserId!.Value),
                    given.Where(a => a.RoleId is not null).Select(a => a.RoleId!.Value)));
            }
        }

        return seen;
    }

    /// <summary>How many elements the request's nodes hold.</summary>
    public async Task<int> CountElementsAsync(CancellationToken ct)
    {
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        return await db.Set<TElement>().AsNoTracking().CountAsync(e => e.OwnerId == null || nodes.Contains(e.OwnerId.Value), ct).ConfigureAwait(false);
    }

    /// <summary>Switches an element off (nothing is deleted); refused while active elements sit under it.</summary>
    /// <summary>A client that a point of sale's settings sell to (its general client) stays on while they point to it.</summary>
    private async Task GeneralClientInUseAsync(Guid partner, CancellationToken ct)
    {
        if (await db.Set<Gamma.Erp.Models.Products.PointOfSaleSetting>().AsNoTracking().AnyAsync(s => s.Active && s.WalkInClientId == partner, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("active", "This client is the general client of a point of sale's settings: choose another client there first.");
        }
    }

    public async Task DeleteElementAsync(Guid id, CancellationToken ct)
    {
        var element = await VisibleAsync(await db.Set<TElement>().FirstOrDefaultAsync(e => e.Id == id, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            ?? throw ValidationException.For("id", "The element does not exist.");
        var categories = await db.Set<TElementCategory>().Where(l => l.ElementId == id).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        if (!await MayWriteAsync(categories, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("rights", "You may not write elements of this category.");
        }

        if (typeof(TElement) == typeof(Gamma.Erp.Models.Partners.Partner))
        {
            await GeneralClientInUseAsync(id, ct).ConfigureAwait(false);
        }

        if (await db.Set<TElement>().AnyAsync(e => e.IdSup == id, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("active", $"{ErrorCodes.ChildrenExistError}: the element has active elements under it.");
        }

        element.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Whether the request may write the element: it sees it and may write one of its categories.</summary>
    public async Task<bool> MayWriteElementAsync(Guid id, CancellationToken ct)
    {
        if (await VisibleAsync(await db.Set<TElement>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct).ConfigureAwait(false), ct).ConfigureAwait(false) is null)
        {
            return false;
        }

        var categories = await db.Set<TElementCategory>().AsNoTracking().Where(l => l.ElementId == id).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        return await MayWriteAsync(categories, ct).ConfigureAwait(false);
    }

    /// <summary>The element's earlier states, newest first, following id_change through its disabled copies.</summary>
    public async Task<IReadOnlyList<HistoryEntryDto>> HistoryAsync(Guid id, CancellationToken ct)
    {
        if (await ElementAsync(id, ct).ConfigureAwait(false) is null)
        {
            return [];
        }

        var history = new List<HistoryEntryDto>();
        var cursor = (await db.Set<TElement>().AsNoTracking().FirstAsync(e => e.Id == id, ct).ConfigureAwait(false)).IdChange;
        while (cursor is { } c)
        {
            var copy = await db.Set<TElement>().IgnoreQueryFilters().AsNoTracking().FirstAsync(e => e.Id == c, ct).ConfigureAwait(false);
            history.Add(new HistoryEntryDto(copy.Id, copy.CreatedOn, copy.CreatedBy, JsonSerializer.SerializeToNode(ToDto(copy, [], [], [], []))!.AsObject()));
            cursor = copy.IdChange;
        }

        return history;
    }
}
