using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Entities;

public sealed partial class EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>
{
    // ---------- Types, with their categories, properties and choices ----------

    /// <summary>The types the request uses: its own and below, and its company's.</summary>
    public async Task<IReadOnlyList<ElementTypeDto>> TypesAsync(CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var types = await db.Set<TType>().AsNoTracking().Where(t => t.OwnerId == null || nodes.Contains(t.OwnerId.Value)).OrderBy(t => t.SortOrder)
            .ToListAsync(ct).ConfigureAwait(false);
        var ids = types.Select(t => t.Id).ToList();
        var links = (await db.Set<TTypeCategory>().AsNoTracking().Where(l => ids.Contains(l.TypeId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(l => l.TypeId);
        // A shared type's properties and choices belong to one company each (a company's pack adds its own): only the request's are listed.
        var properties = (await db.Set<TTypeInfo>().AsNoTracking().Where(p => ids.Contains(p.TypeId) && (p.OwnerId == null || nodes.Contains(p.OwnerId.Value)))
            .OrderBy(p => p.SortOrder).ToListAsync(ct).ConfigureAwait(false)).ToLookup(p => p.TypeId);
        var propertyIds = properties.SelectMany(p => p).Select(p => p.Id).ToList();
        var choices = (await db.Set<TChoice>().AsNoTracking().Where(c => propertyIds.Contains(c.TypeInfoId) && (c.OwnerId == null || nodes.Contains(c.OwnerId.Value)))
            .ToListAsync(ct).ConfigureAwait(false)).ToLookup(c => c.TypeInfoId);
        return [.. types.Select(t => ToDto(t, links[t.Id], properties[t.Id], choices))];
    }

    /// <summary>All or nothing: the type, its categories, its properties and their choices are saved one after another, so a property refused
    /// half-way must not leave the ones before it saved.</summary>
    public async Task<ElementTypeDto> SaveTypeAsync(ElementTypeDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        var saved = await SaveTypeCoreAsync(dto, ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        return saved;
    }

    private async Task<ElementTypeDto> SaveTypeCoreAsync(ElementTypeDto dto, CancellationToken ct)
    {
        var name = Text(dto.Name) ?? throw ValidationException.For("name", "A name is required.");
        var all = await db.Set<TType>().ToListAsync(ct).ConfigureAwait(false);
        var type = dto.Id is { } id ? await VisibleAsync(all.FirstOrDefault(t => t.Id == id), ct).ConfigureAwait(false) : null;
        if (dto.Id is not null && type is null)
        {
            throw ValidationException.For("id", "The type does not exist.");
        }

        CheckParent(all, t => t.Id, t => t.IdSup, type?.Id, dto.IdSup, "type");
        // Only the types the request sees, as for categories.
        var seenTypes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var siblings = all.Where(t => t.IdSup == dto.IdSup && t.Active && t.Id != type?.Id && (t.OwnerId is null || seenTypes.Contains(t.OwnerId.Value))).ToList();
        if (type is null && siblings.Any(t => SameName(t.Name, name)))
        {
            throw ValidationException.For("name", $"{ErrorCodes.NameError}: a type with this name is already at this level.");
        }

        if (dto.CodeStart is { } start && dto.CodeEnd is { } end && !(start <= (dto.CodeCurrent ?? start) && (dto.CodeCurrent ?? start) < end))
        {
            throw ValidationException.For("codeCurrent", $"{ErrorCodes.CodeLimitError}: the next code must lie between the first and the last.");
        }

        var categories = await db.Set<TCategory>().Select(c => c.Id).ToListAsync(ct).ConfigureAwait(false);
        if (dto.CategoryIds.Except(categories).Any())
        {
            throw ValidationException.For("categoryIds", "A category does not exist.");
        }

        var duplicate = dto.Properties.Where(p => p.Active).Select(p => Text(p.Name)?.In(TranslatedText.DefaultLanguage)?.ToUpperInvariant())
            .GroupBy(n => n).FirstOrDefault(g => g.Key is not null && g.Count() > 1);
        if (duplicate is not null)
        {
            throw ValidationException.For("properties", $"{ErrorCodes.NameError}: the property {duplicate.Key} is there twice.");
        }

        await CheckShownForAsync(type?.Id, dto.Properties, ct).ConfigureAwait(false);
        if (type is null)
        {
            type = new TType { OwnerId = request.NodeId };
            db.Add(type);
        }
        else if (!dto.Active && all.Any(t => t.IdSup == type.Id && t.Active))
        {
            throw ValidationException.For("active", $"{ErrorCodes.ChildrenExistError}: the type has active types under it.");
        }

        if ((object)type is Gamma.Erp.Models.CostCenters.CostCenterType centres)
        {
            (centres.TakesBankStatements, centres.IsProductionPoint) = (dto.TakesBankStatements, dto.IsProductionPoint);
        }

        if ((object)type is Gamma.Erp.Models.Products.ProductType products)
        {
            products.TracksSerial = dto.TracksSerial;
            (products.TracksLot, products.RefusesExpired) = (dto.TracksLot, dto.RefusesExpired);
            products.VatGroupId = dto.VatGroupId;
            products.FixedAsset = dto.FixedAsset;
        }

        (type.IdSup, type.IsElement, type.Code, type.CodeStart, type.CodeEnd, type.CodeCurrent, type.Name, type.Description, type.SortOrder, type.Active) =
            (dto.IdSup, dto.IsElement, dto.Code, dto.CodeStart, dto.CodeEnd, dto.CodeCurrent ?? dto.CodeStart, name, Text(dto.Description),
             dto.SortOrder == 0 ? all.Count + 1 : dto.SortOrder, dto.Active);
        TranslatedText.Complete(type, await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false));
        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        await LinkAsync<TTypeCategory>(l => l.TypeId == type.Id, l => l.CategoryId, dto.CategoryIds,
            c => new TTypeCategory { TypeId = type.Id, CategoryId = c, OwnerId = type.OwnerId }, ct).ConfigureAwait(false);
        await PropertiesAsync(type, dto.Properties, ct).ConfigureAwait(false);
        // A type just switched off is no longer listed (inactive rows are filtered out): it is answered as it was saved.
        return (await TypesAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => t.Id == type.Id) ?? dto with { Id = type.Id, Active = false };
    }

    /// <summary>
    /// The type's properties become those sent, among the ones the request sees: another company's properties and choices on a shared type are
    /// never switched off or changed. A new one belongs to the type's owner, or on a shared type to the request's company (the founder,
    /// 2026-10-31), as a company's pack rows do.
    /// </summary>
    private async Task PropertiesAsync(TType type, IReadOnlyList<TypeInfoDto> wanted, CancellationToken ct)
    {
        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        var owner = type.OwnerId ?? await visibility.CompanyAsync(ct).ConfigureAwait(false);
        var existing = await db.Set<TTypeInfo>().Where(p => p.TypeId == type.Id && (p.OwnerId == null || nodes.Contains(p.OwnerId.Value)))
            .ToListAsync(ct).ConfigureAwait(false);
        if (wanted.Select((w, i) => (w, i)).FirstOrDefault(x => x.w.Id is { } id && existing.All(p => p.Id != id)) is { w: not null } unknown)
        {
            throw ValidationException.For($"properties[{unknown.i}].id", "The property does not exist.");
        }

        foreach (var gone in existing.Where(p => p.Active && wanted.All(w => w.Id != p.Id)))
        {
            // The engine finds it by its code: removing it would silently switch off what reads it.
            if (PropertyCodes.UsedByErp(gone.Code))
            {
                throw ValidationException.For("properties", $"{gone.Name.In(TranslatedText.DefaultLanguage)} ({gone.Code}) is used by the ERP and can't be removed; rename it instead.");
            }

            gone.Active = false;
        }

        foreach (var (dto, i) in wanted.Select((w, i) => (w, i)))
        {
            var property = dto.Id is { } id ? existing.FirstOrDefault(p => p.Id == id) : null;
            if (property is { Active: true } && PropertyCodes.UsedByErp(property.Code))
            {
                if (!string.Equals(dto.Code?.Trim(), property.Code, StringComparison.OrdinalIgnoreCase))
                {
                    throw ValidationException.For($"properties[{i}].code", $"The code {property.Code} is used by the ERP and can't be changed; the name can.");
                }

                if (!dto.Active)
                {
                    throw ValidationException.For($"properties[{i}].active", $"{property.Code} is used by the ERP and can't be switched off.");
                }
            }

            if (property is null)
            {
                property = new TTypeInfo { TypeId = type.Id, OwnerId = owner };
                db.Add(property);
            }

            if (!Enum.IsDefined(dto.Kind))
            {
                throw ValidationException.For($"properties[{i}].kind", "Unknown kind.");
            }

            property.Code = string.IsNullOrWhiteSpace(dto.Code) ? null : dto.Code.Trim().ToUpperInvariant();
            (property.Name, property.Description, property.Required, property.Kind, property.SortOrder, property.ElementsId, property.IsFile, property.ShownForChoiceId,
                    property.Active) =
                (Text(dto.Name) ?? throw ValidationException.For($"properties[{i}].name", "A name is required."), Text(dto.Description), dto.Required, dto.Kind,
                 dto.SortOrder == 0 ? i + 1 : dto.SortOrder, dto.ElementsId, dto.IsFile, dto.ShownForChoiceId, dto.Active);
            if ((object)property is Gamma.Erp.Models.Employees.EmployeeTypeInfo staff)
            {
                staff.ShownOnPayslip = dto.ShownOnPayslip && Gamma.Erp.Models.Employees.EmployeeTypeInfo.Prints(dto.Kind);
            }

            TranslatedText.Complete(property, await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false));
            await db.SaveChangesAsync(ct).ConfigureAwait(false);

            var choices = await db.Set<TChoice>().Where(c => c.TypeInfoId == property.Id && (c.OwnerId == null || nodes.Contains(c.OwnerId.Value)))
                .ToListAsync(ct).ConfigureAwait(false);
            foreach (var gone in choices.Where(c => c.Active && dto.Choices.All(w => w.Id != c.Id)))
            {
                gone.Active = false;
            }

            foreach (var choiceDto in dto.Choices)
            {
                var choice = choiceDto.Id is { } cid ? choices.FirstOrDefault(c => c.Id == cid) : null;
                if (choice is null)
                {
                    choice = new TChoice { TypeInfoId = property.Id, OwnerId = property.OwnerId ?? owner };
                    db.Add(choice);
                }

                (choice.Name, choice.Description, choice.Active) = (Text(choiceDto.Name) ?? throw ValidationException.For($"properties[{i}].choices", "A choice needs a name."),
                    Text(choiceDto.Description), choiceDto.Active);
                TranslatedText.Complete(choice, await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false));
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A property shown for a choice names a choice of an activating list of the same type, saved before (a list and the
    /// properties it shows are saved in two steps, since a new choice gets its id when it is saved), and never one of its own.
    /// </summary>
    private async Task CheckShownForAsync(Guid? typeId, IReadOnlyList<TypeInfoDto> wanted, CancellationToken ct)
    {
        var linked = wanted.Select((p, i) => (p, i)).Where(x => x.p.Active && x.p.ShownForChoiceId is not null).ToList();
        if (linked.Count == 0)
        {
            return;
        }

        var lists = wanted.Where(p => p.Active && p.Kind == PropertyKind.ActivatingList && p.Id is not null).Select(p => p.Id!.Value).ToHashSet();
        var owners = typeId is null ? [] : await (from c in db.Set<TChoice>().AsNoTracking()
                                                  join p in db.Set<TTypeInfo>().AsNoTracking() on c.TypeInfoId equals p.Id
                                                  where p.TypeId == typeId
                                                  select new { c.Id, c.TypeInfoId }).ToDictionaryAsync(c => c.Id, c => c.TypeInfoId, ct).ConfigureAwait(false);
        foreach (var (p, i) in linked)
        {
            if (!owners.TryGetValue(p.ShownForChoiceId!.Value, out var list) || !lists.Contains(list) || list == p.Id)
            {
                throw ValidationException.For($"properties[{i}].shownForChoiceId", "It must be a saved choice of another activating list of this type.");
            }
        }
    }

    /// <summary>
    /// Copies properties of another type of the entity onto a type (a preset such as brand / model / serial number shared
    /// by fridge, TV and washing machine), with their choices and the activating lists' links; all of them, or those named. A property the type
    /// already has (by name) is left as it is. Saved through <see cref="SaveTypeAsync"/>, so the type's rules apply.
    /// </summary>
    public async Task<ElementTypeDto> CopyPropertiesAsync(Guid typeId, Guid fromTypeId, IReadOnlyList<Guid>? propertyIds, CancellationToken ct)
    {
        // Two saves (the properties, then the lists' choices they are shown for): both or neither.
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        var copied = await CopyPropertiesCoreAsync(typeId, fromTypeId, propertyIds, ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        return copied;
    }

    private async Task<ElementTypeDto> CopyPropertiesCoreAsync(Guid typeId, Guid fromTypeId, IReadOnlyList<Guid>? propertyIds, CancellationToken ct)
    {
        var types = await TypesAsync(ct).ConfigureAwait(false);
        var target = types.FirstOrDefault(t => t.Id == typeId) ?? throw ValidationException.For("id", "The type does not exist.");
        var source = types.FirstOrDefault(t => t.Id == fromTypeId) ?? throw ValidationException.For("fromTypeId", "The type to copy from does not exist.");
        if (propertyIds?.Except(source.Properties.Select(p => p.Id!.Value)).Any() == true)
        {
            throw ValidationException.For("propertyIds", "A property is not one of the type to copy from.");
        }

        var have = target.Properties.Where(p => p.Active).Select(Key).ToHashSet();
        var copied = source.Properties.Where(p => p.Active && (propertyIds is null || propertyIds.Contains(p.Id!.Value)) && !have.Contains(Key(p))).ToList();
        if (copied.Count == 0)
        {
            return target;
        }

        // First the properties and their choices, then the links to the choices they now have (a new choice's id is known once it is saved).
        var order = target.Properties.Count == 0 ? 0 : target.Properties.Max(p => p.SortOrder);
        var saved = await SaveTypeAsync(target with
        {
            Properties = [.. target.Properties, .. copied.Select((p, n) => p with
            {
                Id = null, OwnerId = null, SortOrder = order + n + 1, ShownForChoiceId = null,
                Choices = [.. p.Choices.Where(c => c.Active).Select(c => c with { Id = null })],
            })],
        }, ct).ConfigureAwait(false);
        var sourceChoices = source.Properties.SelectMany(p => p.Choices.Select(c => (Property: Key(p), Choice: Key(c.Name)))).ToList();
        var choiceIds = source.Properties.SelectMany(p => p.Choices).Select(c => c.Id!.Value).ToList();
        var linked = copied.Where(p => p.ShownForChoiceId is { } c && choiceIds.Contains(c))
            .ToDictionary(p => Key(p)!, p => sourceChoices[choiceIds.IndexOf(p.ShownForChoiceId!.Value)]);
        if (linked.Count == 0)
        {
            return saved;
        }

        Guid? NewChoice((string? Property, string? Choice) from) =>
            saved.Properties.FirstOrDefault(l => l.Active && Key(l) == from.Property)?.Choices.FirstOrDefault(c => c.Active && Key(c.Name) == from.Choice)?.Id;
        return await SaveTypeAsync(saved with
        {
            Properties = [.. saved.Properties.Select(p => p.Active && Key(p) is { } k && linked.TryGetValue(k, out var from) && p.ShownForChoiceId is null
                ? p with { ShownForChoiceId = NewChoice(from) }
                : p)],
        }, ct).ConfigureAwait(false);
    }

    private static string? Key(TypeInfoDto property) => Key(property.Name);

    private static string? Key(Dictionary<string, string> name) => name.GetValueOrDefault(TranslatedText.DefaultLanguage)?.Trim().ToUpperInvariant();
}
