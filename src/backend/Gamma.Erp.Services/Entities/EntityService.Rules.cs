using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Entities;

public sealed partial class EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>
{
    // ---------- Rules ----------

    /// <summary>The parent is a row of the same table, never the row itself or one below it.</summary>
    private static void CheckParent<T>(List<T> all, Func<T, Guid> idOf, Func<T, Guid?> parentOf, Guid? self, Guid? parent, string what)
    {
        if (parent is not { } p)
        {
            return;
        }

        if (all.All(r => idOf(r) != p))
        {
            throw ValidationException.For("idSup", $"The parent {what} does not exist.");
        }

        for (Guid? cursor = p; cursor is { } c; cursor = all.FirstOrDefault(r => idOf(r) == c) is { } row ? parentOf(row) : null)
        {
            if (c == self)
            {
                throw ValidationException.For("idSup", $"A {what} cannot be placed under itself or under one below it.");
            }
        }
    }

    /// <summary>The parent element, when it exists and is visible, and is neither the element itself nor one below it.</summary>
    private async Task<TElement?> ParentAsync(Guid? self, Guid? parentId, CancellationToken ct)
    {
        if (parentId is not { } p)
        {
            return null;
        }

        var parent = await VisibleAsync(await db.Set<TElement>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == p, ct).ConfigureAwait(false), ct).ConfigureAwait(false)
            ?? throw ValidationException.For("idSup", "The parent element does not exist.");
        // Up the tree one row at a time: only the chain above the parent is read.
        for (Guid? cursor = p; cursor is { } c; cursor = await db.Set<TElement>().Where(e => e.Id == c).Select(e => e.IdSup).FirstOrDefaultAsync(ct).ConfigureAwait(false))
        {
            if (c == self)
            {
                throw ValidationException.For("idSup", "An element cannot be placed under itself or under one below it.");
            }
        }

        return parent;
    }

    /// <summary>A model's table, schema-qualified, from the model (never from input).</summary>
    private string Qualified<T>()
    {
        var entity = db.Model.FindEntityType(typeof(T))!;
        return $"\"{entity.GetSchema()}\".\"{entity.GetTableName()}\"";
    }

    /// <summary>The elements whose name agrees with <paramref name="name"/> in a language both have (<see cref="SameName"/>, in SQL).</summary>
    private IQueryable<TElement> Named(TranslatedText name)
    {
        var sql = $"SELECT * FROM {Qualified<TElement>()} WHERE EXISTS (SELECT 1 FROM jsonb_each_text(name) a JOIN jsonb_each_text({{0}}::jsonb) b " +
            "ON lower(a.key) = lower(b.key) AND lower(btrim(a.value)) = lower(btrim(b.value)))";
        return db.Set<TElement>().FromSqlRaw(sql, JsonSerializer.Serialize(name.Values));
    }

    /// <summary>The elements whose code or name, in any language, contains <paramref name="term"/> (case aside; % and _ are literal).</summary>
    private IQueryable<TElement> Matching(string term)
    {
        var pattern = "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var sql = $"SELECT * FROM {Qualified<TElement>()} WHERE code ILIKE {{0}} OR EXISTS (SELECT 1 FROM jsonb_each_text(name) n WHERE n.value ILIKE {{0}})";
        return db.Set<TElement>().FromSqlRaw(sql, pattern);
    }

    /// <summary>The next code of a type, within its range; counted in the type row without a history copy.</summary>
    private async Task<string?> NextCodeAsync(TType type, CancellationToken ct)
    {
        if (type.CodeStart is null && type.CodeEnd is null && type.CodeCurrent is null)
        {
            return null;
        }

        var table = Qualified<TType>();
        // Only the table's own name (from the model, never from input) is spliced in; the id is a parameter.
        var sql = $"UPDATE {table} SET code_current = COALESCE(code_current, code_start, 0) + 1 WHERE id = {{0}} " +
            "AND (code_end IS NULL OR COALESCE(code_current, code_start, 0) < code_end) RETURNING code_current - 1 AS \"Value\"";
        var numbers = await db.Database.SqlQueryRaw<int>(sql, type.Id).ToListAsync(ct).ConfigureAwait(false);
        if (numbers.Count == 0)
        {
            throw ValidationException.For("code", $"{ErrorCodes.CodeLimitError}: the type has used all its codes.");
        }

        return $"{type.Code}{numbers[0]}";
    }

    private async Task<Dictionary<Guid, JsonNode?>> CheckValuesAsync(Guid typeId, Dictionary<Guid, JsonNode?> input, CancellationToken ct)
    {
        var properties = await db.Set<TTypeInfo>().AsNoTracking().Where(p => p.TypeId == typeId).ToListAsync(ct).ConfigureAwait(false);
        var ids = properties.Select(p => p.Id).ToList();
        var choiceRows = await db.Set<TChoice>().AsNoTracking().Where(c => ids.Contains(c.TypeInfoId)).ToListAsync(ct).ConfigureAwait(false);
        var choices = choiceRows.ToLookup(c => c.TypeInfoId, c => c.Id);
        var errors = input.Keys.Where(k => properties.All(p => p.Id != k)).ToDictionary(k => $"values.{k}", _ => "is not a property of the type");
        // A lookup value may be given by the code (or the exact English name) of the row it picks; an id must be a row of the property's scope.
        input = new Dictionary<Guid, JsonNode?>(input);
        foreach (var property in properties.Where(p => p.Kind == PropertyKind.Lookup && input.GetValueOrDefault(p.Id) is JsonValue))
        {
            if (await LookupAsync(property, input[property.Id] is { } given && given.GetValueKind() == JsonValueKind.String ? given.GetValue<string>() : input[property.Id]?.ToJsonString(), ct).ConfigureAwait(false) is var (picked, error) && error is not null)
            {
                errors[Key(property)] = error;
            }
            else
            {
                input[property.Id] = picked is null ? null : JsonValue.Create(picked.Value.ToString());
            }
        }

        var checkedValues = properties.ToDictionary(p => p.Id, p => PropertyValues.Check(p, input.GetValueOrDefault(p.Id), choices[p.Id].ToHashSet()));

        // A property shown for a choice of an activating list counts only while that list (itself shown) has the choice picked; otherwise it is
        // neither required nor kept.
        var byId = properties.ToDictionary(p => p.Id);
        var listOf = choiceRows.ToDictionary(c => c.Id, c => c.TypeInfoId);
        bool Shown(TTypeInfo p, int depth) => p.ShownForChoiceId is not { } choice
            || (depth < properties.Count && listOf.TryGetValue(choice, out var list) && Shown(byId[list], depth + 1)
                && checkedValues[list].Value is JsonArray picked && picked.Any(n => n?.GetValue<string>() == choice.ToString()));

        var values = new Dictionary<Guid, JsonNode?>();
        foreach (var property in properties)
        {
            var (value, error) = Shown(property, 0) ? checkedValues[property.Id] : (null, null);
            if (error is not null && !errors.ContainsKey(Key(property)))
            {
                errors[Key(property)] = $"{property.Name.In(TranslatedText.DefaultLanguage)} {error}";
            }

            values[property.Id] = value;
        }

        return errors.Count == 0 ? values : throw new ValidationException(errors);
    }

    // A property's error is keyed by its code when it has one (values.TAX_NUMBER), which a caller reads more easily than an id.
    private static string Key(TTypeInfo property) => $"values.{(string.IsNullOrWhiteSpace(property.Code) ? property.Id.ToString() : property.Code)}";

    /// <summary>
    /// A lookup value worked out: an id must be an active row of the property's scope (its table, and the scope's type, category or record);
    /// any other text is the code, or else the exact English name, of exactly one such row the request may see. Null and an empty text clear it.
    /// </summary>
    private async Task<(Guid? Id, string? Error)> LookupAsync(TTypeInfo property, string? given, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(given))
        {
            return (null, null);
        }

        var label = property.Name.In(TranslatedText.DefaultLanguage);
        var scope = property.ElementsId is { } scopeId
            ? await db.Set<Models.Platform.Elements>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == scopeId, ct).ConfigureAwait(false) : null;
        var entity = scope?.Table is { } table ? db.Model.GetEntityTypes().FirstOrDefault(e => e.GetTableName() == table && e.ClrType.IsAssignableTo(typeof(Row))) : null;
        if (scope is null || entity is null)
        {
            return Guid.TryParse(given, out var id) ? (id, null) : (null, $"{ErrorCodes.NotConfiguredError}: {label} picks from no table, so give an id.");
        }

        // Names from the model, never from a request; the values are parameters.
        string Column(string name) => entity.FindProperty(name) is { } p ? "\"" + p.GetColumnName() + "\"" : string.Empty;
        var from = "\"" + entity.GetSchema() + "\".\"" + entity.GetTableName() + "\"";
        var owned = Column(nameof(Row.OwnerId));
        var nodes = (await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false)).ToArray();
        var seen = owned.Length == 0 ? string.Empty : " AND (" + owned + " IS NULL OR " + owned + " = ANY({1}))";
        object[] Parameters(object value) => owned.Length == 0 ? [value] : [value, nodes];
        Task<List<Guid>> RowsAsync(string where, object value)
        {
            var sql = "SELECT id AS \"Value\" FROM " + from + " WHERE active AND " + where + seen;
            return db.Database.SqlQueryRaw<Guid>(sql, Parameters(value)).ToListAsync(ct);
        }

        var code = Column("Code");
        var name = entity.FindProperty("Name") is { } named && named.GetColumnType() == "jsonb" ? Column("Name") : string.Empty;
        var candidates = Guid.TryParse(given, out var asId) ? await RowsAsync("id = {0}", asId).ConfigureAwait(false)
            : code.Length > 0 ? await RowsAsync("lower(" + code + ") = lower({0})", given.Trim()).ConfigureAwait(false) : [];
        if (candidates.Count == 0 && asId == Guid.Empty && name.Length > 0)
        {
            candidates = await RowsAsync(name + " ->> '" + TranslatedText.DefaultLanguage + "' = {0}", given.Trim()).ConfigureAwait(false);
        }

        if (entity.ClrType.IsAssignableTo(typeof(Element)))
        {
            var posting = new Posting.PostingService(db);
            var held = new List<Guid>();
            foreach (var candidate in candidates)
            {
                if (await posting.HoldsAsync(scope, candidate, ct).ConfigureAwait(false))
                {
                    held.Add(candidate);
                }
            }

            candidates = held;
        }

        var what = scope.Name?.In(TranslatedText.DefaultLanguage) ?? "rows";
        return candidates.Count switch
        {
            1 => (candidates[0], null),
            0 => (null, $"{label} has no \"{given.Trim()}\" among its {what}."),
            _ => (null, $"{label} has several {what} called \"{given.Trim()}\": give the id."),
        };
    }

    private async Task ValuesAsync(TElement element, Dictionary<Guid, JsonNode?> values, CancellationToken ct)
    {
        var existing = await db.Set<TInfo>().Where(v => v.ElementId == element.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var (propertyId, value) in values)
        {
            var row = existing.FirstOrDefault(v => v.TypeInfoId == propertyId);
            if (value is null)
            {
                if (row is not null)
                {
                    row.Active = false;
                }
            }
            else if (row is null)
            {
                db.Add(new TInfo { ElementId = element.Id, TypeInfoId = propertyId, Value = value, OwnerId = element.OwnerId });
            }
            else if (!JsonNode.DeepEquals(row.Value, value))
            {
                row.Value = value;
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Makes a link table hold exactly <paramref name="wanted"/>: new links added, links no longer wanted switched off.</summary>
    private async Task LinkAsync<TLink>(System.Linq.Expressions.Expression<Func<TLink, bool>> of, Func<TLink, Guid> target, IEnumerable<Guid> wanted,
        Func<Guid, TLink> create, CancellationToken ct)
        where TLink : Row
    {
        var want = wanted.ToHashSet();
        var links = await db.Set<TLink>().Where(of).ToListAsync(ct).ConfigureAwait(false);
        foreach (var gone in links.Where(l => !want.Contains(target(l))))
        {
            gone.Active = false;
        }

        foreach (var id in want.Where(w => links.All(l => target(l) != w)))
        {
            db.Add(create(id));
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private async Task<bool> MaySeeAsync(IReadOnlyList<Guid> categories, IReadOnlyList<TAccess> access, CancellationToken ct)
    {
        foreach (var category in categories)
        {
            var rights = await visibility.RightsAsync(Table, category, ct).ConfigureAwait(false);
            if (rights.SeesAll || (rights.ReadOwn && access.Any(a => (a.UserId is not null && a.UserId == request.UserId)
                || (a.RoleId is not null && request.RoleIds.Contains(a.RoleId.Value)))))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<bool> MayWriteAsync(IEnumerable<Guid> categories, CancellationToken ct)
    {
        foreach (var category in categories)
        {
            if ((await visibility.RightsAsync(Table, category, ct).ConfigureAwait(false)).Write)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The row when the request's node may see it (its owner is the node or one below, or it has no owner), else null. A cost centre that is
    /// itself the node or one below it is seen too, whoever made it (B15, the founder 2026-10-31): a bar arranges and adds the tables below it
    /// although the company made them. Only cost centres are nodes, so this changes nothing for the other registers.
    /// </summary>
    private async Task<T?> VisibleAsync<T>(T? row, CancellationToken ct)
        where T : Row
    {
        if (row is null)
        {
            return null;
        }

        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        return row.OwnerId is null || nodes.Contains(row.OwnerId.Value) || nodes.Contains(row.Id) ? row : null;
    }
}
