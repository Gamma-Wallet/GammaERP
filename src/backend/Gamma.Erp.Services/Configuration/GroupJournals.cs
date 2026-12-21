using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Posting;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Configuration;

/// <summary>Makes a group adjustment journal: the chart it posts to, the journal sheet type to copy, and which of its journals (needed when it has several with an account line).</summary>
public sealed record GroupJournalInput(Guid ChartCategoryId, Guid SheetTypeId, Guid? JournalTypeId = null);

/// <summary>What was made (or found, when the chart has its journal already): the sheet, the journal, their reversal types and the line kind for the chart's accounts.</summary>
public sealed record GroupJournalDto(Guid SheetTypeId, string? SheetCode, Guid JournalTypeId, string? JournalCode, IReadOnlyList<Guid> ReversalTypeIds, Guid? LineTypeId,
    string? LineCode, bool Existed);

/// <summary>
/// Make group adjustment journal (the founder, 2026-12-21; the open-gaps plan's 3b follow-up): the packs ship no group chart, so a company that adds one gets its
/// adjustment journal from the configuration it already has. The chosen journal sheet type is copied with the chosen one of its journals, and their reversal types, each
/// posting to that chart only; the journal keeps only a copy of its account line kind, whose scope takes the chart's accounts, with that line's fill rules and
/// posting scenario. Only configuration rows are added, in one transaction; nothing posted changes. Which types, lines and accounts are copied is read from
/// the configuration, never named here.
/// </summary>
public sealed class GroupJournals(ErpDbContext db, RequestContext request, Visibility visibility)
{
    public async Task<GroupJournalDto> MakeAsync(GroupJournalInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!request.IsAdministrator)
        {
            throw ValidationException.For("configuration", $"{ErrorCodes.NotAllowedError}: only an administrator changes the configuration.");
        }

        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("chartCategoryId", "Choose one of the company's nodes first.");
        var chart = await db.Set<ChartCategory>().FirstOrDefaultAsync(c => c.Id == input.ChartCategoryId && c.Active && c.OwnerId == company, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("chartCategoryId", "There is no such chart in this company.");
        if (chart.IsStatutory)
        {
            throw ValidationException.For("chartCategoryId", $"{ErrorCodes.NotAllowedError}: the statutory chart takes the ordinary journals; choose the group chart.");
        }

        // Made already: the chart's own sheet (a type posting to it with no parent).
        if (await db.Set<DocumentType>().AsNoTracking().FirstOrDefaultAsync(t => t.Active && t.OwnerId == company && t.ChartCategoryId == chart.Id && t.IdSup == null
                && !t.IsReversal, ct).ConfigureAwait(false) is { } made)
        {
            var journal = await db.Set<DocumentType>().AsNoTracking().FirstAsync(t => t.Active && t.IdSup == made.Id && !t.IsReversal, ct).ConfigureAwait(false);
            var reversals = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && (t.ReversedDocumentTypeId == made.Id || t.ReversedDocumentTypeId == journal.Id))
                .Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false);
            return new GroupJournalDto(made.Id, made.Code, journal.Id, journal.Code, reversals, null, null, true);
        }

        var sheet = await db.Set<DocumentType>().AsNoTracking().FirstOrDefaultAsync(t => t.Id == input.SheetTypeId && t.Active && t.OwnerId == company, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("sheetTypeId", "There is no such document type in this company.");
        if (sheet.IdSup is not null || sheet.IsReversal || sheet.ChartCategoryId is not null)
        {
            throw ValidationException.For("sheetTypeId", "Choose a journal sheet type: one that holds journals, posts to the statutory chart and is not a reversal.");
        }

        var children = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.IdSup == sheet.Id && !t.IsReversal).OrderBy(t => t.SortOrder).ToListAsync(ct)
            .ConfigureAwait(false);
        // The journal to copy: the one named, or the sheet's only journal with an account line; with several, the administrator chooses (nothing is guessed).
        var candidates = new List<(DocumentType Type, InterDocumentTypeTransactionType Line, Elements Scope)>();
        foreach (var child in children.Where(c => input.JournalTypeId is not { } wanted || c.Id == wanted))
        {
            if (await AccountLineAsync(child.Id, ct).ConfigureAwait(false) is { } found)
            {
                candidates.Add((child, found.Line, found.Scope));
            }
        }

        if (candidates.Count == 0)
        {
            throw ValidationException.For("journalTypeId", $"{ErrorCodes.NotConfiguredError}: the sheet has no journal with an account line (a line kind whose scope takes accounts).");
        }

        if (candidates.Count > 1)
        {
            throw ValidationException.For("journalTypeId", $"Choose which journal of the sheet to copy: {string.Join(", ", candidates.Select(c => c.Type.Code ?? c.Type.Name.In(TranslatedText.DefaultLanguage)))}.");
        }

        var (source, accountLine, accountScope) = candidates[0];

        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);

        // The scope of the chart's accounts, and the line kind that takes them: copies of the journal's account scope and line kind.
        var scope = Copy(accountScope);
        scope.CategoryId = chart.Id;
        var line = Copy(await db.Set<TransactionType>().AsNoTracking().FirstAsync(t => t.Id == accountLine.TransactionTypeId, ct).ConfigureAwait(false));
        (line.Code, line.Name, line.CodeCurrent) = (Coded(line.Code, chart), Named(line.Name, chart), null);
        foreach (var conf in await db.Set<TransactionTypeConf>().AsNoTracking().Where(c => c.Active && c.TransactionTypeId == accountLine.TransactionTypeId && c.ElementsId == accountScope.Id)
                     .ToListAsync(ct).ConfigureAwait(false))
        {
            var copy = Copy(conf);
            (copy.TransactionTypeId, copy.ElementsId) = (line.Id, scope.Id);
        }

        foreach (var category in await db.Set<InterTransactionTypeCategory>().AsNoTracking().Where(c => c.Active && c.TypeId == accountLine.TransactionTypeId).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(category).TypeId = line.Id;
        }

        // The sheet, the journal under it, and their reversal types (a reversal of the journal sits under the reversal of the sheet, as the originals do).
        var newSheet = CopyType(sheet, chart, null);
        var newJournal = CopyType(source, chart, newSheet.Id);
        var map = new Dictionary<Guid, DocumentType> { [sheet.Id] = newSheet, [source.Id] = newJournal };
        var reversalIds = new List<Guid>();
        foreach (var original in new[] { sheet, source })
        {
            if (await db.Set<DocumentType>().AsNoTracking().FirstOrDefaultAsync(t => t.Active && t.ReversedDocumentTypeId == original.Id, ct).ConfigureAwait(false) is { } reversal)
            {
                var copy = CopyType(reversal, chart, null);
                copy.ReversedDocumentTypeId = map[original.Id].Id;
                map[reversal.Id] = copy;
                reversalIds.Add(copy.Id);
            }
        }

        // A reversal of the journal under the reversal of the sheet: its parent is known only once both are copied.
        foreach (var (old, copy) in map.ToList())
        {
            var original = await db.Set<DocumentType>().AsNoTracking().FirstAsync(t => t.Id == old, ct).ConfigureAwait(false);
            if (original.IsReversal && original.IdSup is { } up && map.TryGetValue(up, out var parent))
            {
                copy.IdSup = parent.Id;
            }
        }

        foreach (var (old, copy) in map)
        {
            await CopyLinksAsync(old, copy.Id, ct).ConfigureAwait(false);
            // The journals' lines: only their account line, as the chart's line kind, with its fill rules and posting scenario.
            if (await db.Set<InterDocumentTypeTransactionType>().AsNoTracking().FirstOrDefaultAsync(l => l.Active && l.DocumentTypeId == old && l.TransactionTypeId == accountLine.TransactionTypeId, ct)
                    .ConfigureAwait(false) is { } account)
            {
                await CopyLineAsync(account, copy.Id, line.Id, accountScope.Id, scope.Id, ct).ConfigureAwait(false);
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return new GroupJournalDto(newSheet.Id, newSheet.Code, newJournal.Id, newJournal.Code, reversalIds, line.Id, line.Code, false);
    }

    /// <summary>The journal's account line: its line kind whose scope takes the statutory chart's accounts (elements of the chart table with a chart category).</summary>
    private async Task<(InterDocumentTypeTransactionType Line, Elements Scope)?> AccountLineAsync(Guid type, CancellationToken ct)
    {
        var statutory = db.Set<ChartCategory>().Where(c => c.IsStatutory).Select(c => (Guid?)c.Id);
        var found = await (from l in db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
                           join c in db.Set<TransactionTypeConf>().AsNoTracking() on l.TransactionTypeId equals c.TransactionTypeId
                           join e in db.Set<Elements>().AsNoTracking() on c.ElementsId equals e.Id
                           where l.Active && c.Active && l.DocumentTypeId == type && statutory.Contains(e.CategoryId)
                           select new { Line = l, Scope = e }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return found is null ? null : (found.Line, found.Scope);
    }

    private DocumentType CopyType(DocumentType source, ChartCategory chart, Guid? parent)
    {
        var copy = Copy(source);
        (copy.Code, copy.Name, copy.CodeCurrent, copy.ChartCategoryId, copy.IdSup) = (Coded(source.Code, chart), Named(source.Name, chart), null, chart.Id, parent);
        return copy;
    }

    /// <summary>What belongs to a type: its categories, users and roles, VAT groups, side scopes, properties (with their choices), line categories and payment methods.</summary>
    private async Task CopyLinksAsync(Guid from, Guid to, CancellationToken ct)
    {
        foreach (var r in await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(r => r.Active && r.TypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).TypeId = to;
        }

        foreach (var r in await db.Set<InterDocumentTypeUser>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var r in await db.Set<InterDocumentTypeVatGroup>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var r in await db.Set<DocumentTypeConfFrom>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var r in await db.Set<DocumentTypeConfTo>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var r in await db.Set<InterDocumentTypeTransactionCategory>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var r in await db.Set<InterPaymentMethodDocumentType>().AsNoTracking().Where(r => r.Active && r.DocumentTypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(r).DocumentTypeId = to;
        }

        foreach (var info in await db.Set<DocumentTypeInfo>().AsNoTracking().Where(r => r.Active && r.TypeId == from).ToListAsync(ct).ConfigureAwait(false))
        {
            var copy = Copy(info);
            copy.TypeId = to;
            foreach (var choice in await db.Set<DocumentTypeInfoChoice>().AsNoTracking().Where(c => c.Active && c.TypeInfoId == info.Id).ToListAsync(ct).ConfigureAwait(false))
            {
                Copy(choice).TypeInfoId = copy.Id;
            }
        }
    }

    /// <summary>The account line of a copied type, as the chart's line kind: the link, its fill rules, and its scenarios with their rows (the account scope becomes the chart's).</summary>
    private async Task CopyLineAsync(InterDocumentTypeTransactionType account, Guid type, Guid line, Guid oldScope, Guid newScope, CancellationToken ct)
    {
        var link = Copy(account);
        (link.DocumentTypeId, link.TransactionTypeId) = (type, line);
        foreach (var fill in await db.Set<TransactionFill>().AsNoTracking().Where(f => f.Active && f.DocumentTypeTransactionTypeId == account.Id).ToListAsync(ct).ConfigureAwait(false))
        {
            Copy(fill).DocumentTypeTransactionTypeId = link.Id;
        }

        foreach (var scenario in await db.Set<Scenario>().AsNoTracking().Where(s => s.Active && s.DocumentTypeTransactionTypeId == account.Id).ToListAsync(ct).ConfigureAwait(false))
        {
            var copy = Copy(scenario);
            (copy.DocumentTypeTransactionTypeId, copy.ElementsId) = (link.Id, scenario.ElementsId == oldScope ? newScope : scenario.ElementsId);
            foreach (var row in await db.Set<ScenarioConf>().AsNoTracking().Where(r => r.Active && r.ScenarioId == scenario.Id).ToListAsync(ct).ConfigureAwait(false))
            {
                Copy(row).ScenarioId = copy.Id;
            }
        }
    }

    /// <summary>A new row with the source's values: its own id, no history, made now by this user (the history interceptor fills the rest).</summary>
    private T Copy<T>(T source) where T : Row
    {
        var copy = (T)db.Entry(source).CurrentValues.ToObject();
        (copy.Id, copy.IdChange, copy.CreatedBy, copy.Active) = (Guid.CreateVersion7(), null, null, true);
        db.Add(copy);
        return copy;
    }

    private static string? Coded(string? code, ChartCategory chart) => code is null ? null : $"{code}{chart.Code}";

    private static TranslatedText Named(TranslatedText name, ChartCategory chart) =>
        new() { Values = new(name.Values.ToDictionary(v => v.Key, v => $"{v.Value} ({chart.Name.In(v.Key) ?? chart.Code})"), StringComparer.OrdinalIgnoreCase) };
}
