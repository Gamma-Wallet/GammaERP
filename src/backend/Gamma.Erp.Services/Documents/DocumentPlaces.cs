using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>A cost centre a document's side offers, in the order of the tree; its depth counts from the highest one offered.</summary>
public sealed record PlaceDto(Guid Id, string? Code, string Name, Guid? IdSup, int Depth);

/// <summary>
/// The cost centres a document type takes on its from and to sides, as a tree. The branches ticked for the type (<see cref="DocumentTypePlace"/>) and
/// everything under them; with none ticked, those of the side's scope. Only what the user may read of the cost centre register.
/// </summary>
public sealed class DocumentPlaces(ErpDbContext db, RequestContext request, Visibility visibility)
{
    /// <summary>The most places a list returns: a search narrows a longer one.</summary>
    public const int Limit = 1000;

    /// <summary>The places a side offers; <paramref name="all"/>: every one the user may read, for choosing the branches.</summary>
    public async Task<IReadOnlyList<PlaceDto>> ListAsync(Guid typeId, bool isTo, string? search, bool all, string language, CancellationToken ct)
    {
        var scope = await ScopeAsync(typeId, isTo, ct).ConfigureAwait(false);
        if (scope is null || scope.Table != db.Model.FindEntityType(typeof(CostCenter))!.GetTableName())
        {
            return [];
        }

        var ticked = all ? [] : await TickedAsync(typeId, isTo, ct).ConfigureAwait(false);
        var register = new EntityService<CostCenterCategory, CostCenterType, InterCostCenterTypeCategory, CostCenterTypeInfo, CostCenterTypeInfoChoice, CostCenter, CostCenterInfo,
            InterCostCenterCategory, CostCenterAccess>(db, request, visibility);
        var byScope = !all && ticked.Count == 0;
        if (await register.ReadableAsync(byScope ? scope.CategoryId : null, byScope ? scope.TypeId : null, search, null, ct).ConfigureAwait(false) is not { } query)
        {
            return [];
        }

        var rows = (await query.Where(c => c.Active).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        if (ticked.Count > 0)
        {
            var under = await UnderAsync(ticked, ct).ConfigureAwait(false);
            rows = rows.Where(r => under.Contains(r.Key)).ToDictionary();
        }

        // A place whose parent is not offered stands at the top.
        var children = rows.Values.ToLookup(c => c.IdSup is { } up && up != c.Id && rows.ContainsKey(up) ? up : (Guid?)null);
        var list = new List<PlaceDto>();
        void Walk(Guid? parent, int depth)
        {
            foreach (var place in children[parent].OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id))
            {
                if (list.Count == Limit)
                {
                    return;
                }

                list.Add(new PlaceDto(place.Id, place.Code, place.Name.In(language) ?? place.Code ?? string.Empty, parent, depth));
                Walk(place.Id, depth + 1);
            }
        }

        Walk(null, 0);
        return list;
    }

    /// <summary>What is wrong with the places a document names, by field; nothing when its type has no branches ticked.</summary>
    public async Task<Dictionary<string, string>> ErrorsAsync(DocumentDto document, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        var errors = new Dictionary<string, string>();
        foreach (var isTo in new[] { false, true })
        {
            var ticked = await TickedAsync(document.TypeId, isTo, ct).ConfigureAwait(false);
            if (ticked.Count == 0 || (await ScopeAsync(document.TypeId, isTo, ct).ConfigureAwait(false))?.Table != db.Model.FindEntityType(typeof(CostCenter))!.GetTableName())
            {
                continue;
            }

            var under = await UnderAsync(ticked, ct).ConfigureAwait(false);
            var side = isTo ? "toId" : "fromId";
            const string Refusal = "This document type does not take this cost centre: choose one of its list.";
            if ((isTo ? document.ToId : document.FromId) is { } place && !under.Contains(place))
            {
                errors[side] = Refusal;
            }

            foreach (var (line, i) in document.Transactions.Select((line, i) => (line, i)))
            {
                if ((isTo ? line.ToId : line.FromId) is { } own && !under.Contains(own))
                {
                    errors[$"transactions[{i}].{side}"] = Refusal;
                }
            }
        }

        return errors;
    }

    private async Task<Elements?> ScopeAsync(Guid typeId, bool isTo, CancellationToken ct)
    {
        var scopes = isTo ? db.Set<DocumentTypeConfTo>().AsNoTracking().Where(c => c.DocumentTypeId == typeId).Select(c => c.ElementsId)
            : db.Set<DocumentTypeConfFrom>().AsNoTracking().Where(c => c.DocumentTypeId == typeId).Select(c => c.ElementsId);
        return await scopes.FirstOrDefaultAsync(ct).ConfigureAwait(false) is { } id
            ? await db.Set<Elements>().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct).ConfigureAwait(false) : null;
    }

    private Task<List<Guid>> TickedAsync(Guid typeId, bool isTo, CancellationToken ct) =>
        db.Set<DocumentTypePlace>().AsNoTracking().Where(p => p.Active && p.DocumentTypeId == typeId && p.IsTo == isTo && p.CostCenterId != null)
            .Select(p => p.CostCenterId!.Value).ToListAsync(ct);

    /// <summary>The branches and every cost centre under them, at any depth.</summary>
    private async Task<HashSet<Guid>> UnderAsync(IEnumerable<Guid> branches, CancellationToken ct)
    {
        var children = (await db.Set<CostCenter>().AsNoTracking().Where(c => c.IdSup != null).Select(c => new { c.Id, Parent = c.IdSup!.Value }).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(c => c.Parent, c => c.Id);
        var under = new HashSet<Guid>(branches);
        var queue = new Queue<Guid>(under);
        while (queue.TryDequeue(out var place))
        {
            foreach (var child in children[place].Where(under.Add))
            {
                queue.Enqueue(child);
            }
        }

        return under;
    }
}
