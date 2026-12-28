using System.ComponentModel.DataAnnotations.Schema;
using System.Reflection;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Posting;

/// <summary>A re-map of a period: the chart (not the statutory one), the period, and which of the chart's group adjustment journals takes the draft (needed when it has several).</summary>
public sealed record RemapInput(Guid ChartCategoryId, DateOnly From, DateOnly To, Guid? JournalTypeId = null);

/// <summary>
/// One account of the chart over the period: what today's mapping of the statutory entries gives (debit − credit), what the chart holds from mapping and
/// earlier re-maps, and the difference the draft writes (debit when positive, credit when negative).
/// </summary>
public sealed record RemapRowDto(Guid AccountId, string? Account, string? AccountName, decimal Mapped, decimal Held, decimal Difference);

/// <summary>
/// What re-mapping the period would write: the rows that differ, the statutory accounts today's mapping leaves out or names twice (the draft is refused
/// until they are mapped once), the chart's group adjustment journals, and a re-map draft of the chart not posted yet, if there is one.
/// </summary>
public sealed record RemapPreviewDto(Guid ChartCategoryId, string? Chart, DateOnly From, DateOnly To, IReadOnlyList<OptionDto> Journals, IReadOnlyList<string> Unmapped,
    IReadOnlyList<string> MappedTwice, Guid? PendingDraftId, string? PendingDraft, IReadOnlyList<RemapRowDto> Rows);

/// <summary>The re-map draft made: the sheet to open, its categories and how many rows it has.</summary>
public sealed record RemapDraftDto(Guid Id, string? Code, IReadOnlyList<Guid> CategoryIds, int Lines);

/// <summary>
/// Re-map a period (the founder's approval of the open-gaps plan, 2026-12-21, item 3c): a company that changed its account mapping brings a chart's past
/// entries to it. Today's mapping (tbl_inter_chart_chart) is applied to the period's statutory entries and compared, account by account, with what the chart holds from mapping and from earlier re-maps of it (their documents carry the chart, <see cref="Document.RemapsChartCategoryId"/>);
/// adjustments posted by hand to the chart are left out of the comparison. The differences become one draft of the chart's group adjustment journal, for a
/// person to check and post. Entries are never changed; nothing runs by itself and nothing is posted here.
/// </summary>
public sealed class ChartRemap(ErpDbContext db, Visibility visibility, DocumentService documents)
{
    /// <summary>What re-mapping the period would write.</summary>
    public async Task<RemapPreviewDto> PreviewAsync(RemapInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (company, chart) = await ChartAsync(input, ct).ConfigureAwait(false);
        var result = await CompareAsync(company, chart.Id, input.From, input.To, ct).ConfigureAwait(false);
        var journals = await JournalsAsync(company, chart.Id, ct).ConfigureAwait(false);
        var pending = await PendingAsync(chart.Id, ct).ConfigureAwait(false);
        return new RemapPreviewDto(chart.Id, chart.Code, input.From, input.To, journals.Select(j => new OptionDto(j.Id, j.Code, j.Name.In(TranslatedText.DefaultLanguage) ?? "")).ToList(),
            result.Unmapped, result.Twice, pending?.Id, pending?.Code, result.Rows);
    }

    /// <summary>Makes the re-map draft of the period (never posted): one row of the chart's group adjustment journal per account that differs; the rows' place is the company.</summary>
    public async Task<RemapDraftDto> MakeDraftAsync(RemapInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        var (company, chart) = await ChartAsync(input, ct).ConfigureAwait(false);
        if (await PendingAsync(chart.Id, ct).ConfigureAwait(false) is { } pending)
        {
            throw ValidationException.For("chartCategoryId", $"{pending.Code} is a re-map of this chart not posted yet: post it or delete it first.");
        }

        var result = await CompareAsync(company, chart.Id, input.From, input.To, ct).ConfigureAwait(false);
        if (result.Unmapped.Count > 0 || result.Twice.Count > 0)
        {
            throw ValidationException.For("chartCategoryId", $"{ErrorCodes.MappingError}: in chart {chart.Code}, "
                + string.Join("; ", new[] { result.Unmapped.Count > 0 ? $"{string.Join(", ", result.Unmapped)} has no account" : null,
                    result.Twice.Count > 0 ? $"{string.Join(", ", result.Twice)} has more than one" : null }.OfType<string>()) + ".");
        }

        if (result.Rows.Count == 0)
        {
            throw ValidationException.For("from", $"There is nothing to re-map from {input.From:yyyy-MM-dd} to {input.To:yyyy-MM-dd}: the chart {chart.Code} holds what today's mapping gives.");
        }

        var journals = await JournalsAsync(company, chart.Id, ct).ConfigureAwait(false);
        var journal = input.JournalTypeId is { } wanted
            ? journals.FirstOrDefault(j => j.Id == wanted) ?? throw ValidationException.For("journalTypeId", "Choose one of the chart's group adjustment journals.")
            : journals.Count switch
            {
                0 => throw ValidationException.For("journalTypeId",
                    $"{ErrorCodes.NotConfiguredError}: the chart {chart.Code} has no group adjustment journal; make one (System settings › Document types › Make a group adjustment journal)."),
                1 => journals[0],
                _ => throw ValidationException.For("journalTypeId", $"Choose which group adjustment journal takes the re-map: {string.Join(", ", journals.Select(j => j.Code ?? j.Name.In(TranslatedText.DefaultLanguage)))}."),
            };

        var form = await documents.FormAsync(journal.Id, TranslatedText.DefaultLanguage, ct).ConfigureAwait(false);
        var kinds = form.LineKinds.SelectMany(k => k.Scopes.Select(s => (Kind: k.TransactionTypeId, Conf: (Guid?)s.ConfId))).ToList();
        if (kinds.Count != 1)
        {
            throw ValidationException.For("journalTypeId", $"{ErrorCodes.NotConfiguredError}: {journal.Code} needs exactly one kind of line, the one for the chart's accounts.");
        }

        var (kind, conf) = kinds[0];
        var costCenterTable = typeof(CostCenter).GetCustomAttribute<TableAttribute>()?.Name;
        var onFrom = form.From?.Table == costCenterTable;
        var onTo = !onFrom && form.To?.Table == costCenterTable;
        var zero = form.VatGroups.FirstOrDefault(v => v.Rate == 0)?.Id;
        var rows = result.Rows.Select(r =>
        {
            var (debit, credit) = r.Difference > 0 ? (r.Difference, 0m) : (0m, -r.Difference);
            return new DocumentDto
            {
                TypeId = journal.Id, CategoryIds = [], FromId = company, ToId = company, PostingDate = input.To, DocumentDate = input.To,
                Transactions =
                [
                    new TransactionDto
                    {
                        TypeId = kind, TypeConfId = conf, ElementId = r.AccountId, ElementName = r.AccountName, Quantity = 1, Price = debit + credit, Debit = debit, Credit = credit,
                        VatGroupId = zero, FromId = onFrom ? company : null, ToId = onTo ? company : null,
                    },
                ],
            };
        }).ToList();
        var sheetType = journal.IdSup!.Value;
        var category = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.TypeId == sheetType).Select(l => l.CategoryId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var header = new DocumentDto
        {
            TypeId = sheetType, CategoryIds = category == Guid.Empty ? [] : [category], FromId = company, ToId = company, PostingDate = input.To, DocumentDate = input.To,
            Description = new Dictionary<string, string> { [TranslatedText.DefaultLanguage] = $"Re-map of {chart.Code} {input.From:yyyy-MM-dd} – {input.To:yyyy-MM-dd}" },
        };
        var saved = await documents.SaveRemapAsync(new SheetDto(header, rows), chart.Id, ct).ConfigureAwait(false);
        return new RemapDraftDto(saved.Sheet.Id!.Value, saved.Sheet.Code, saved.Sheet.CategoryIds, saved.Journals.Count);
    }

    private async Task<(Guid Company, ChartCategory Chart)> ChartAsync(RemapInput input, CancellationToken ct)
    {
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Choose a company first.");
        if (input.From > input.To)
        {
            throw ValidationException.For("from", "The period starts after it ends.");
        }

        var chart = await db.Set<ChartCategory>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == input.ChartCategoryId && c.Active && c.OwnerId == company, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("chartCategoryId", "There is no such chart in this company.");
        if (chart.IsStatutory)
        {
            throw ValidationException.For("chartCategoryId", $"{ErrorCodes.NotAllowedError}: the statutory chart holds the entries themselves; choose a chart they are mapped to.");
        }

        return (company, chart);
    }

    /// <summary>The chart's group adjustment journals: active journal types (under a sheet) posting to it only, not reversals.</summary>
    private Task<List<DocumentType>> JournalsAsync(Guid company, Guid chart, CancellationToken ct) =>
        db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.OwnerId == company && t.ChartCategoryId == chart && t.IdSup != null && !t.IsReversal)
            .OrderBy(t => t.Code).ToListAsync(ct);

    /// <summary>A re-map sheet of the chart that is not posted yet.</summary>
    private Task<Document?> PendingAsync(Guid chart, CancellationToken ct) =>
        db.Set<Document>().AsNoTracking().Where(d => d.Active && !d.Posted && d.IdSup == null && d.RemapsChartCategoryId == chart).OrderBy(d => d.Id).FirstOrDefaultAsync(ct);

    private sealed record Comparison(IReadOnlyList<RemapRowDto> Rows, IReadOnlyList<string> Unmapped, IReadOnlyList<string> Twice);

    private async Task<Comparison> CompareAsync(Guid company, Guid chart, DateOnly first, DateOnly last, CancellationToken ct)
    {
        // The period's entries, summed by account, with what decides whether they count: the type's own chart, whether the document wrote statutory entries, and the re-map the
        // document belongs to (its own, its sheet's, or, for a reversal, the reversed document's or its sheet's).
        var sums = await (from v in db.Set<ChartValue>().AsNoTracking()
                          join d in db.Set<Document>().AsNoTracking() on v.DocumentId equals d.Id
                          join t in db.Set<DocumentType>().AsNoTracking() on d.TypeId equals t.Id
                          join s in db.Set<Document>().AsNoTracking() on d.IdSup equals s.Id into sheets
                          from s in sheets.DefaultIfEmpty()
                          join r in db.Set<Document>().AsNoTracking() on d.ReversedDocumentId equals r.Id into reversed
                          from r in reversed.DefaultIfEmpty()
                          join rs in db.Set<Document>().AsNoTracking() on r.IdSup equals rs.Id into reversedSheets
                          from rs in reversedSheets.DefaultIfEmpty()
                          where v.CompanyId == company && v.Active && v.ChartId != null && v.PostingDate >= first && v.PostingDate <= last
                          group v by new
                          {
                              ChartId = v.ChartId!.Value, Own = t.ChartCategoryId,
                              // Whether the document wrote statutory entries too: then its entries on other charts are mapped ones.
                              Statutory = db.Set<ChartValue>().Any(x => x.DocumentId == v.DocumentId && x.Active && db.Set<InterChartCategory>().Any(c => c.Active && c.ElementId == x.ChartId
                                  && db.Set<ChartCategory>().Any(k => k.Id == c.CategoryId && k.IsStatutory && k.OwnerId == company))),
                              Remap = d.RemapsChartCategoryId ?? s.RemapsChartCategoryId ?? r.RemapsChartCategoryId ?? rs.RemapsChartCategoryId,
                          } into g
                          select new { g.Key.ChartId, g.Key.Own, g.Key.Statutory, g.Key.Remap, Value = g.Sum(v => (v.Debit ?? 0) - (v.Credit ?? 0)) })
            .ToListAsync(ct).ConfigureAwait(false);

        // The company's own statutory chart: the group's, which the company sees too, takes mapped entries like any other chart.
        var statutory = (await (from c in db.Set<InterChartCategory>().AsNoTracking()
                                join k in db.Set<ChartCategory>().AsNoTracking() on c.CategoryId equals k.Id
                                where c.Active && k.Active && k.IsStatutory && k.OwnerId == company
                                select c.ElementId).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var inChart = (await db.Set<InterChartCategory>().AsNoTracking().Where(c => c.Active && c.CategoryId == chart).Select(c => c.ElementId)
            .ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var mapping = (await db.Set<InterChartChart>().AsNoTracking().Where(m => m.OwnerId == company && m.Active && m.Chart1Id != null && m.Chart2Id != null)
                .Select(m => new { From = m.Chart1Id!.Value, To = m.Chart2Id!.Value }).ToListAsync(ct).ConfigureAwait(false))
            .Where(m => inChart.Contains(m.To)).GroupBy(m => m.From).ToDictionary(g => g.Key, g => g.Select(m => m.To).Distinct().ToList());

        // Mapped: the statutory entries of ordinary documents (a type with a chart of its own is never mapped), on today's account.
        var mapped = new Dictionary<Guid, decimal>();
        var unmapped = new HashSet<Guid>();
        var twice = new HashSet<Guid>();
        foreach (var e in sums.Where(e => e.Own == null && statutory.Contains(e.ChartId) && !inChart.Contains(e.ChartId)))
        {
            if (!mapping.TryGetValue(e.ChartId, out var targets))
            {
                unmapped.Add(e.ChartId);
                continue;
            }

            if (targets.Count > 1)
            {
                twice.Add(e.ChartId);
                continue;
            }

            mapped[targets[0]] = mapped.GetValueOrDefault(targets[0]) + e.Value;
        }

        // Held: the chart's entries from mapping (documents that wrote statutory entries too) and from earlier re-maps of it; adjustments posted to it by hand are left out.
        var held = new Dictionary<Guid, decimal>();
        foreach (var e in sums.Where(e => inChart.Contains(e.ChartId) && (e.Statutory || e.Remap == chart)))
        {
            held[e.ChartId] = held.GetValueOrDefault(e.ChartId) + e.Value;
        }

        var keys = mapped.Keys.Union(held.Keys).Where(k => mapped.GetValueOrDefault(k) != held.GetValueOrDefault(k)).ToList();
        var accountIds = keys.Concat(unmapped).Concat(twice).Distinct().ToList();
        var accounts = await db.Set<Chart>().AsNoTracking().Where(c => accountIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct).ConfigureAwait(false);
        var rows = keys.Select(k =>
            {
                var (m, h) = (mapped.GetValueOrDefault(k), held.GetValueOrDefault(k));
                var account = accounts.GetValueOrDefault(k);
                return new RemapRowDto(k, account?.Code, account?.Name.In(TranslatedText.DefaultLanguage), m, h, m - h);
            })
            .OrderBy(r => r.Account, StringComparer.Ordinal).ToList();
        string? Code(Guid id) => accounts.GetValueOrDefault(id)?.Code;
        return new Comparison(rows, unmapped.Select(Code).OfType<string>().Order(StringComparer.Ordinal).ToList(),
            twice.Select(Code).OfType<string>().Order(StringComparer.Ordinal).ToList());
    }
}
