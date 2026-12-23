using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Seed;

/// <summary>An update of a country's pack: its name and title, how many rows it holds, and when the company applied it (null: not yet).</summary>
public sealed record PackUpdateInfo(string Name, string Title, string Country, int Rows, DateTimeOffset? AppliedOn);

/// <summary>
/// One row of an update as it would go for the company: <c>Op</c> add / change / off; <c>Outcome</c> add (a new row), exists (the company has it
/// already), change, off, left out (with the reason: the company changed the row, or lacks a row it needs) or nothing (a row to switch off the
/// company does not have).
/// </summary>
public sealed record PackUpdateRow(string Op, string Model, string Key, string What, string Outcome, string? Reason);

/// <summary>What applying an update does to the company, row by row; <c>Applied</c> when it was applied already (then it does nothing).</summary>
public sealed record PackUpdatePlan(string Name, string Title, string Country, bool Applied, int Add, int Change, int Off, int LeftOut, IReadOnlyList<PackUpdateRow> Rows);

/// <summary>
/// Pack updates (the founder's approval, 2026-12-21): what changed in a country's pack after a company was made, for that company. A new company
/// loads the whole pack; one made earlier applies each update by hand. The update files (<c>Packs/&lt;country&gt;/_updates/&lt;name&gt;.json</c>) are
/// written by <c>tools/starter-packs/make_update.py</c> from the difference between two builds of the packs.
/// <para>A company keeps no pack keys, so every row an update names or points at carries an anchor: its code, or all its columns, matched through
/// the anchors of the rows it points at. The engine guarantees integrity only: it adds, changes and switches off rows (nothing is deleted, the
/// history interceptor keeps the old values), all or nothing; a row whose anchor the company lacks, or that the company changed, is left out with
/// the rows that need it, and the plan says so. An update is applied once per company and recorded (<see cref="PackUpdate"/>).</para>
/// </summary>
public static class PackUpdates
{
    private const string Add = "add";
    private const string Change = "change";
    private const string Off = "off";

    /// <summary>The updates of a country's pack, oldest first, and when the company applied each.</summary>
    public static async Task<IReadOnlyList<PackUpdateInfo>> ListAsync(ErpDbContext db, string country, Guid companyId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var applied = await AppliedAsync(db, companyId, ct).ConfigureAwait(false);
        return [.. Names(country).Select(n => Read(country, n)!).Select(u => new PackUpdateInfo((string)u["name"]!, (string?)u["title"] ?? "", country,
            u["entries"]!.AsArray().Count, applied.TryGetValue((string)u["name"]!, out var on) ? on : null))];
    }

    /// <summary>
    /// Records every update of the country's pack as applied to a company just made from that pack: the pack already holds what its updates bring,
    /// so the Configuration updates screen must not offer them again (applying one twice adds rows twice). Saving is the caller's.
    /// Returns the updates recorded.
    /// </summary>
    public static int RecordMadeFromPack(ErpDbContext db, string country, Guid tenantId, Guid companyId)
    {
        ArgumentNullException.ThrowIfNull(db);
        var count = 0;
        foreach (var name in Names(country.ToUpperInvariant()))
        {
            db.Add(new PackUpdate { TenantId = tenantId, OwnerId = companyId, Name = name, Country = country.ToUpperInvariant(), Report = new JsonArray() });
            count++;
        }

        return count;
    }

    /// <summary>What applying the update would do to the company; nothing is changed.</summary>
    public static async Task<PackUpdatePlan> PlanAsync(ErpDbContext db, string country, string name, Guid tenantId, Guid companyId, IReadOnlyCollection<Guid> nodes, CancellationToken ct) =>
        (await WorkAsync(db, country, name, tenantId, companyId, nodes, ct).ConfigureAwait(false)).Plan;

    /// <summary>
    /// Applies the update to the company, all or nothing, and records it (saving is done here, in one transaction); refused when it was applied
    /// already. Returns the plan as it went.
    /// </summary>
    public static async Task<PackUpdatePlan> ApplyAsync(ErpDbContext db, string country, string name, Guid tenantId, Guid companyId, IReadOnlyCollection<Guid> nodes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var work = await WorkAsync(db, country, name, tenantId, companyId, nodes, ct).ConfigureAwait(false);
        if (work.Plan.Applied)
        {
            throw new InvalidOperationException($"The update {name} was applied to this company already.");
        }

        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        foreach (var step in work.Steps)
        {
            await step(ct).ConfigureAwait(false);
        }

        var plan = work.Plan;
        db.Add(new PackUpdate
        {
            TenantId = tenantId, OwnerId = companyId, Name = name, Country = country, Added = plan.Add, Changed = plan.Change, SwitchedOff = plan.Off, LeftOut = plan.LeftOut,
            Report = JsonSerializer.SerializeToNode(plan.Rows, JsonSerializerOptions.Web),
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        return plan;
    }

    private sealed record Work(PackUpdatePlan Plan, IReadOnlyList<Func<CancellationToken, Task>> Steps);

    private static async Task<Work> WorkAsync(ErpDbContext db, string country, string name, Guid tenantId, Guid companyId, IReadOnlyCollection<Guid> nodes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var update = Read(country, name) ?? throw new ArgumentException($"The {country} pack has no update {name}.", nameof(name));
        var applied = (await AppliedAsync(db, companyId, ct).ConfigureAwait(false)).ContainsKey(name);
        var resolver = new Resolver(db, tenantId, companyId, nodes, update["anchors"] as JsonObject ?? []);
        var entries = update["entries"]!.AsArray().OfType<JsonObject>().ToList();
        var adds = entries.Where(e => (string?)e["op"] == Add).ToDictionary(e => (string)e["key"]!, StringComparer.Ordinal);
        resolver.Added = adds;

        // The rows to add first, each after the added rows it points at: new, there already, or left out for what it needs.
        foreach (var key in adds.Keys)
        {
            await resolver.DecideAsync(key, ct).ConfigureAwait(false);
        }

        var rows = new List<PackUpdateRow>();
        var steps = new List<Func<CancellationToken, Task>>();
        foreach (var entry in entries)
        {
            var op = (string)entry["op"]!;
            var model = (string)entry["model"]!;
            var key = (string)entry["key"]!;
            var type = StarterPacks.Models.GetValueOrDefault(model) ?? throw new InvalidOperationException($"The update {name} has rows of an unknown model {model}.");
            if (op == Add)
            {
                var decision = resolver.Decisions[key];
                var row = (JsonObject)entry["row"]!;
                rows.Add(new PackUpdateRow(op, model, key, What(row), decision.Outcome, decision.Reason));
                if (decision.Outcome == Add)
                {
                    steps.Add(_ =>
                    {
                        db.Add(Build(type, row, tenantId, companyId, resolver.IdOf));
                        return Task.CompletedTask;
                    });
                }

                continue;
            }

            var found = await resolver.ResolveAsync(key, ct).ConfigureAwait(false);
            var label = What(resolver.Anchor(key)?["match"] as JsonObject) is { Length: > 0 } l && l != "" ? l : key;
            if (found is not { } id)
            {
                rows.Add(op == Off
                    ? new PackUpdateRow(op, model, key, label, "nothing", "The company does not have this row.")
                    : new PackUpdateRow(op, model, key, label, "left out", $"The company changed this row or does not have it: its own stays. ({resolver.Missing(key)})"));
                continue;
            }

            if (op == Off)
            {
                rows.Add(new PackUpdateRow(op, model, key, label, Off, null));
                steps.Add(async c =>
                {
                    var tracked = (Row)(await db.FindAsync(type, [id], c).ConfigureAwait(false))!;
                    tracked.Active = false;
                });
                continue;
            }

            // A change goes only where the company still has what the pack had: a row the company changed itself stays as it is.
            var current = (Row)(await db.FindAsync(type, [id], ct).ConfigureAwait(false))!;
            var before = entry["before"] as JsonObject ?? [];
            var after = entry["after"] as JsonObject ?? [];
            var differs = new List<string>();
            foreach (var (column, value) in before)
            {
                if (await resolver.EqualsAsync(current, type, column, value, ct).ConfigureAwait(false) is not true)
                {
                    differs.Add(column);
                }
            }

            var needs = await resolver.NeedsAsync(after, type, ct).ConfigureAwait(false);
            if (differs.Count > 0 || needs is not null)
            {
                rows.Add(new PackUpdateRow(op, model, key, label, "left out",
                    needs ?? $"The company changed {string.Join(", ", differs)}: its own value stays."));
                continue;
            }

            rows.Add(new PackUpdateRow(op, model, key, label, Change, string.Join(", ", after.Select(p => p.Key))));
            steps.Add(_ =>
            {
                foreach (var (column, value) in after)
                {
                    var property = type.GetProperty(column)!;
                    property.SetValue(current, StarterPacks.Convert(value, property.PropertyType, resolver.IdOf));
                }

                return Task.CompletedTask;
            });
        }

        var plan = new PackUpdatePlan(name, (string?)update["title"] ?? "", country, applied, rows.Count(r => r.Outcome == Add), rows.Count(r => r.Outcome == Change),
            rows.Count(r => r.Outcome == Off), rows.Count(r => r.Outcome == "left out"), rows);
        return new Work(plan, applied ? [] : steps);
    }

    private static Row Build(Type type, JsonObject row, Guid tenantId, Guid companyId, Func<string, Guid> id)
    {
        var item = (Row)Activator.CreateInstance(type, nonPublic: true)!;
        foreach (var (name, value) in row)
        {
            if (name == "Key")
            {
                item.Id = id(value!.GetValue<string>());
                continue;
            }

            var property = type.GetProperty(name) ?? throw new InvalidOperationException($"{type.Name} has no {name}.");
            property.SetValue(item, StarterPacks.Convert(value, property.PropertyType, id));
        }

        (item.TenantId, item.OwnerId, item.Active) = (tenantId, companyId, true);
        return item;
    }

    /// <summary>A row as a person reads it: its code, else its English name, else what it posts (a scenario line's value).</summary>
    private static string What(JsonObject? row) =>
        row is null ? "" : row["Code"]?.ToString() ?? (row["Name"] as JsonObject)?["en"]?.ToString() ?? row["ValueName"]?.ToString() ?? "";

    private static async Task<Dictionary<string, DateTimeOffset>> AppliedAsync(ErpDbContext db, Guid companyId, CancellationToken ct) =>
        (await db.Set<PackUpdate>().AsNoTracking().Where(u => u.Active && u.OwnerId == companyId).Select(u => new { u.Name, u.CreatedOn }).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(u => u.Name).ToDictionary(g => g.Key, g => g.Min(u => u.CreatedOn), StringComparer.Ordinal);

    private static IEnumerable<string> Names(string country) =>
        StarterPacks.Files.Keys.Where(n => n.StartsWith($"Packs/{country}/_updates/", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .Select(n => Path.GetFileNameWithoutExtension(n)).Order(StringComparer.Ordinal);

    private static JsonObject? Read(string country, string name)
    {
        using var stream = StarterPacks.Files.TryGetValue($"Packs/{country}/_updates/{name}.json", out var file) ? typeof(StarterPacks).Assembly.GetManifestResourceStream(file) : null;
        return stream is null ? null : JsonNode.Parse(stream) as JsonObject;
    }

    /// <summary>Finds the rows an update names in the company, by their anchors, and decides what becomes of each row to add.</summary>
    private sealed class Resolver(ErpDbContext db, Guid tenantId, Guid companyId, IReadOnlyCollection<Guid> nodes, JsonObject anchors)
    {
        private readonly Dictionary<string, Guid?> found = new(StringComparer.Ordinal);
        private readonly Dictionary<string, IReadOnlySet<Guid>> candidatesOf = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Guid?> settable = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> missing = new(StringComparer.Ordinal);
        private readonly Dictionary<Type, List<Row>> rowsOf = [];
        private readonly HashSet<string> deciding = new(StringComparer.Ordinal);

        public Dictionary<string, JsonObject> Added { get; set; } = new(StringComparer.Ordinal);

        public Dictionary<string, (string Outcome, string? Reason, Guid Id)> Decisions { get; } = new(StringComparer.Ordinal);

        public JsonObject? Anchor(string key) => anchors[key] as JsonObject;

        public string Missing(string key) => missing.GetValueOrDefault(key) ?? $"The company has no row {Describe(key)}.";

        /// <summary>The id a key has in the company: a row added by the update, one it has already, or one its anchor finds.</summary>
        public Guid IdOf(string key) =>
            Decisions.TryGetValue(key, out var decision) ? decision.Id
            : found.TryGetValue(key, out var id) && id is { } value ? value
            : settable.TryGetValue(key, out var any) && any is { } alike ? alike
            : throw new InvalidOperationException($"The update points at {key}, which was not found.");

        /// <summary>What becomes of a row to add: a new row, one the company has already, or left out for a row it needs.</summary>
        public async Task<(string Outcome, string? Reason, Guid Id)> DecideAsync(string key, CancellationToken ct)
        {
            if (Decisions.TryGetValue(key, out var done))
            {
                return done;
            }

            if (!deciding.Add(key))
            {
                // A loop among rows to add: each of them is new. (History copies are switched off, so active rows are the live ones.)
                return ("add", null, Guid.Empty);
            }

            var entry = Added[key];
            var row = (JsonObject)entry["row"]!;
            var type = StarterPacks.Models[(string)entry["model"]!];
            string? reason = null;
            foreach (var (column, value) in row)
            {
                if (column == "Key" || !IsReference(type, column, value, out var target) || target == key)
                {
                    continue;
                }

                if (Added.ContainsKey(target))
                {
                    var needed = await DecideAsync(target, ct).ConfigureAwait(false);
                    if (needed.Outcome == "left out")
                    {
                        reason = $"It needs {Describe(target)}, which is left out.";
                        break;
                    }
                }
                else if (await SettableAsync(target, ct).ConfigureAwait(false) is null)
                {
                    reason = Missing(target);
                    break;
                }
            }

            (string, string?, Guid) decision;
            if (reason is not null)
            {
                decision = ("left out", reason, Guid.Empty);
            }
            else if (entry["match"] is JsonObject match && match.Count > 0 && await FindAsync(type, match, ct).ConfigureAwait(false) is { } existing)
            {
                decision = ("exists", "The company has this row already.", existing);
            }
            else
            {
                decision = ("add", null, Guid.CreateVersion7());
            }

            Decisions[key] = decision;
            return decision;
        }

        /// <summary>The company's row an anchor names, or null (with the reason kept for <see cref="Missing"/>).</summary>
        public async Task<Guid?> ResolveAsync(string key, CancellationToken ct)
        {
            if (found.TryGetValue(key, out var known))
            {
                return known;
            }

            found[key] = null;
            Guid? id = null;
            if (Decisions.TryGetValue(key, out var decision))
            {
                id = decision.Outcome == "left out" ? null : decision.Id;
            }
            else if (anchors[key] is JsonObject anchor && anchor["organisation"] is { } organisation)
            {
                id = await OrganisationAsync((string)organisation!, ct).ConfigureAwait(false);
            }
            else if (anchors[key] is JsonObject named && StarterPacks.Models.GetValueOrDefault((string?)named["model"] ?? "") is { } type && named["match"] is JsonObject match)
            {
                id = await FindAsync(type, match, ct).ConfigureAwait(false);
            }

            found[key] = id;
            return id;
        }

        /// <summary>
        /// The row a new value may point at: the one the anchor names; or, for elements (the pack makes some of them alike, e.g. several "cost centres",
        /// and they hold nothing of their own), the first of the rows it matches when these are the same in every column but the name's translations.
        /// </summary>
        private async Task<Guid?> SettableAsync(string key, CancellationToken ct)
        {
            if (await ResolveAsync(key, ct).ConfigureAwait(false) is { } one)
            {
                return one;
            }

            if (settable.TryGetValue(key, out var known))
            {
                return known;
            }

            Guid? id = null;
            if (!Decisions.ContainsKey(key) && anchors[key] is JsonObject anchor && (string?)anchor["model"] == nameof(Elements) && anchor["match"] is JsonObject match)
            {
                var hits = (await HitsAsync(typeof(Elements), match, ct).ConfigureAwait(false)).Cast<Elements>().OrderBy(e => e.Id).ToList();
                if (hits.Count > 0 && hits.Select(e => (e.IdSup, e.ElementsTypeId, e.Table, e.Category, e.CategoryId, e.Type, e.TypeId, e.Record, e.RecordId, e.DocumentConf, e.Code)).Distinct().Count() == 1)
                {
                    id = hits[0].Id;
                }
            }

            settable[key] = id;
            return id;
        }

        /// <summary>Whether a row's column holds what the pack's value says (a reference through its anchor).</summary>
        public async Task<bool?> EqualsAsync(Row row, Type type, string column, JsonNode? value, CancellationToken ct)
        {
            var property = type.GetProperty(column);
            if (property is null)
            {
                return false;
            }

            var current = property.GetValue(row);
            if (IsReference(type, column, value, out var target))
            {
                if (Added.ContainsKey(target))
                {
                    var decision = await DecideAsync(target, ct).ConfigureAwait(false);
                    return decision.Outcome == "exists" && Equals(current, decision.Id);
                }

                // Matching only: rows the pack makes alike (e.g. several "cost centres" elements) are interchangeable, so any of them counts.
                var candidates = await CandidatesAsync(target, ct).ConfigureAwait(false);
                return candidates.Count == 0 ? null : current is Guid guid && candidates.Contains(guid);
            }

            if (value is JsonObject text && property.PropertyType == typeof(TranslatedText))
            {
                var values = (current as TranslatedText)?.Values;
                return text.All(p => values is not null && values.TryGetValue(p.Key, out var s) && s == p.Value?.ToString());
            }

            object? expected;
            try
            {
                expected = StarterPacks.Convert(value, property.PropertyType, _ => Guid.Empty);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
            {
                return false;
            }

            return Same(current, expected);
        }

        /// <summary>Why the new values of a change cannot be set (a row they point at is missing), or null.</summary>
        public async Task<string?> NeedsAsync(JsonObject values, Type type, CancellationToken ct)
        {
            foreach (var (column, value) in values)
            {
                if (!IsReference(type, column, value, out var target))
                {
                    continue;
                }

                if (Added.ContainsKey(target) ? (await DecideAsync(target, ct).ConfigureAwait(false)).Outcome == "left out" : await SettableAsync(target, ct).ConfigureAwait(false) is null)
                {
                    return Missing(target);
                }
            }

            return null;
        }

        /// <summary>
        /// Every row a key can stand for when a row is being recognised: its one row when it resolves, otherwise every row its anchor matches (the
        /// pack makes some rows alike in every column). A value that is set still needs the one row of <see cref="ResolveAsync"/>.
        /// </summary>
        private async Task<IReadOnlySet<Guid>> CandidatesAsync(string key, CancellationToken ct)
        {
            if (candidatesOf.TryGetValue(key, out var known))
            {
                return known;
            }

            candidatesOf[key] = new HashSet<Guid>();
            IReadOnlySet<Guid> ids = await ResolveAsync(key, ct).ConfigureAwait(false) is { } id
                ? new HashSet<Guid> { id }
                : !Decisions.ContainsKey(key) && anchors[key] is JsonObject named && named["organisation"] is null
                  && StarterPacks.Models.GetValueOrDefault((string?)named["model"] ?? "") is { } type && named["match"] is JsonObject match
                    ? (await HitsAsync(type, match, ct).ConfigureAwait(false)).Select(r => r.Id).ToHashSet()
                    : new HashSet<Guid>();
            candidatesOf[key] = ids;
            return ids;
        }

        private async Task<Guid?> FindAsync(Type type, JsonObject match, CancellationToken ct)
        {
            var hits = await HitsAsync(type, match, ct).ConfigureAwait(false);
            return hits.Count == 1 ? hits[0].Id : null;
        }

        private async Task<List<Row>> HitsAsync(Type type, JsonObject match, CancellationToken ct)
        {
            var candidates = await RowsAsync(type, ct).ConfigureAwait(false);
            var hits = new List<Row>();
            foreach (var row in candidates)
            {
                var all = true;
                foreach (var (column, value) in match)
                {
                    if (await EqualsAsync(row, type, column, value, ct).ConfigureAwait(false) is not true)
                    {
                        all = false;
                        break;
                    }
                }

                if (all)
                {
                    hits.Add(row);
                }
            }

            return hits;
        }

        private async Task<List<Row>> RowsAsync(Type type, CancellationToken ct)
        {
            if (rowsOf.TryGetValue(type, out var rows))
            {
                return rows;
            }

            var set = (IQueryable<Row>)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(type).Invoke(db, null)!;
            rows = await set.AsNoTracking().Where(r => r.Active && r.TenantId == tenantId && (r.OwnerId == null || nodes.Contains(r.OwnerId.Value)))
                .ToListAsync(ct).ConfigureAwait(false);
            rowsOf[type] = rows;
            return rows;
        }

        private async Task<Guid?> OrganisationAsync(string name, CancellationToken ct) => name switch
        {
            "CompanyType" => await db.Set<CostCenter>().AsNoTracking().Where(c => c.Id == companyId).Select(c => (Guid?)c.TypeId).FirstOrDefaultAsync(ct).ConfigureAwait(false),
            "CompanyCategory" => await db.Set<CostCenterCategory>().AsNoTracking().Where(c => c.TenantId == tenantId && c.OwnerId == null && c.Code == "COMPANIES" && c.Active)
                .Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false),
            _ => null,
        };

        private string Describe(string key)
        {
            if (anchors[key] is JsonObject anchor && anchor["match"] is JsonObject match)
            {
                var what = What(match);
                if (what.Length == 0)
                {
                    what = string.Join(", ", match.Where(p => p.Value is JsonValue).Select(p => $"{p.Key} {p.Value}"));
                }

                return $"{(string?)anchor["model"]} {what}";
            }

            return Added.TryGetValue(key, out var entry) ? $"{(string?)entry["model"]} {What(entry["row"] as JsonObject)}" : key;
        }

        private static bool IsReference(Type type, string column, JsonNode? value, out string target)
        {
            target = "";
            var property = type.GetProperty(column);
            if (property is null || (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) != typeof(Guid) || value is not JsonValue v || !v.TryGetValue<string>(out var s))
            {
                return false;
            }

            target = s;
            return true;
        }

        private static bool Same(object? a, object? b) => a switch
        {
            null => b is null,
            decimal x when b is decimal y => x == y,
            IStructuralEquatable when b is not null => StructuralComparisons.StructuralEqualityComparer.Equals(a, b),
            _ => a.Equals(b),
        };
    }
}
