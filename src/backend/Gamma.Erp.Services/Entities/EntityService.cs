using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Entities;

/// <summary>
/// The categories, types (with their properties and choices) and elements of one entity, with their rules. Written once for every entity: partners, products,
/// cost centres, documents, transactions, charts, units, employees, users.
/// <list type="bullet">
/// <item>Visibility: the request's node and the nodes below it, never above (<see cref="Visibility"/>).</item>
/// <item>Lists are per category; read all / write / forward show every element of it, read own only those given to the user or the
/// user's roles (the element access).</item>
/// <item>Trees: a parent of the same table, never the row itself or one below it; an element without a parent needs a top-level type,
/// otherwise its type must be a child of the parent element's type (<see cref="ErrorCodes.TypeError"/>).</item>
/// <item>No two active siblings with the same name (<see cref="ErrorCodes.NameError"/>); a row with active children is not switched off
/// (<see cref="ErrorCodes.ChildrenExistError"/>); a category with elements is not moved (<see cref="ErrorCodes.ElementsExistError"/>); a
/// type's codes stay within its range (<see cref="ErrorCodes.CodeLimitError"/>).</item>
/// <item>Nothing is deleted: rows are switched off (active = false), never removed, and every change keeps the old state as a disabled
/// copy (the history interceptor).</item>
/// </list>
/// </summary>
public sealed partial class EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>(
    ErpDbContext db, RequestContext request, Visibility visibility) : IEntityRows
    where TCategory : Category, new()
    where TType : ElementType, new()
    where TTypeCategory : InterTypeCategory, new()
    where TTypeInfo : TypeInfo, new()
    where TChoice : TypeInfoChoice, new()
    where TElement : Element, new()
    where TInfo : ElementInfo, new()
    where TElementCategory : InterElementCategory, new()
    where TAccess : ElementAccess, new()
{
    /// <summary>The entity's element table, as the rights name it (tbl_elements.table).</summary>
    public string Table { get; } = db.Model.FindEntityType(typeof(TElement))!.GetTableName()!;

    /// <summary>
    /// Whether the code is part of what makes a new element unique, beside its name:
    /// documents of a type all carry the type's name, and their codes tell them apart.
    /// </summary>
    public bool CodeMakesUnique { get; init; }

    /// <summary>Sets the entity's own columns, beyond the element's, before an element is saved (e.g. a document's company and dates); true for a new one.</summary>
    public Action<TElement, ElementDto, bool>? Fill { get; init; }

    /// <summary>A rule of the entity's own, checked before an element is saved (e.g. where a company may sit in the cost centre tree).</summary>
    public Func<ElementDto, CancellationToken, Task>? Check { get; init; }

    // ---------- Categories ----------

    /// <summary>The categories the request uses: its own and below, and its company's (configuration applies to all of a company's cost centres).</summary>
    public async Task<IReadOnlyList<CategoryDto>> CategoriesAsync(CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        return [.. (await db.Set<TCategory>().AsNoTracking().Where(c => c.OwnerId == null || nodes.Contains(c.OwnerId.Value))
            .OrderBy(c => c.SortOrder).ToListAsync(ct).ConfigureAwait(false)).Select(ToDto)];
    }

    public async Task<CategoryDto> SaveCategoryAsync(CategoryDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);
        var name = Text(dto.Name) ?? throw ValidationException.For("name", "A name is required.");
        var all = await db.Set<TCategory>().ToListAsync(ct).ConfigureAwait(false);
        var category = dto.Id is { } id ? await VisibleAsync(all.FirstOrDefault(c => c.Id == id), ct).ConfigureAwait(false) : null;
        if (dto.Id is not null && category is null)
        {
            throw ValidationException.For("id", "The category does not exist.");
        }

        CheckParent(all, c => c.Id, c => c.IdSup, category?.Id, dto.IdSup, "category");
        // Only the categories the request sees: another company's of the same name is its own (a group's companies each have "Weight").
        var seen = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var siblings = all.Where(c => c.IdSup == dto.IdSup && c.Active && c.Id != category?.Id && (c.OwnerId is null || seen.Contains(c.OwnerId.Value))).ToList();
        if (category is null)
        {
            if (siblings.Any(c => SameName(c.Name, name)))
            {
                throw ValidationException.For("name", $"{ErrorCodes.NameError}: a category with this name is already at this level.");
            }

            category = new TCategory { OwnerId = request.NodeId, SortOrder = dto.SortOrder == 0 ? all.Count + 1 : dto.SortOrder };
            db.Add(category);
        }
        else
        {
            if (!dto.Active && all.Any(c => c.IdSup == category.Id && c.Active))
            {
                throw ValidationException.For("active", $"{ErrorCodes.ChildrenExistError}: the category has active categories under it.");
            }

            if (dto.IdSup != category.IdSup && await db.Set<TElementCategory>().AnyAsync(l => l.CategoryId == category.Id, ct).ConfigureAwait(false))
            {
                throw ValidationException.For("idSup", $"{ErrorCodes.ElementsExistError}: the category has elements; it cannot be moved.");
            }

            if (siblings.Any(c => SameName(c.Name, name) && SameText(c.Description, Text(dto.Description))))
            {
                throw ValidationException.For("name", $"{ErrorCodes.NameError}: a category with this name and description is already at this level.");
            }

            category.SortOrder = dto.SortOrder;
        }

        (category.IdSup, category.IsElement, category.Code, category.Name, category.Description, category.Active) =
            (dto.IdSup, dto.IsElement, dto.Code, name, Text(dto.Description), dto.Active);
        TranslatedText.Complete(category, await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return ToDto(category);
    }
}
