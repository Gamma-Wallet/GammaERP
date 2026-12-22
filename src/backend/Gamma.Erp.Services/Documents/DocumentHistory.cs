using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Users;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>A version of a document's header: when it was written, by whom, and its fields as they were then.</summary>
public sealed record HeaderVersionDto(DateTimeOffset On, Guid? ById, string? By, bool Posted, DateOnly? PostingDate, DateOnly? DocumentDate, DateOnly? DueDate,
    string? ExternalNumber, string? FromName, string? ToName, Guid? PaymentMethodId);

/// <summary>A version of one line: when it was written, by whom, whether it was still on the document, and what it held.</summary>
public sealed record LineVersionDto(DateTimeOffset On, Guid? ById, string? By, bool Active, string? Element, decimal? Quantity, string? Unit, decimal? Price, decimal? Discount);

/// <summary>A line and its versions, the newest first.</summary>
public sealed record LineHistoryDto(Guid Id, IReadOnlyList<LineVersionDto> Versions);

/// <summary>A document's history (the 2026-12-22 redesign): every version of its header and of each of its lines, with who wrote it.</summary>
public sealed record DocumentHistoryDto(IReadOnlyList<HeaderVersionDto> Header, IReadOnlyList<LineHistoryDto> Lines);

public sealed partial class DocumentService
{
    /// <summary>
    /// Who changed what on a document, read from the copies every change keeps: the header's versions, the newest first, and each line's versions
    /// (a line switched off was removed). Null when the user may not see the document.
    /// </summary>
    public async Task<DocumentHistoryDto?> DocumentHistoryAsync(Guid id, CancellationToken ct)
    {
        if (await DocumentAsync(id, ct).ConfigureAwait(false) is null)
        {
            return null;
        }

        var header = new List<Models.Documents.Document>();
        var current = await db.Set<Models.Documents.Document>().AsNoTracking().FirstAsync(d => d.Id == id, ct).ConfigureAwait(false);
        header.Add(current);
        for (var cursor = current.IdChange; cursor is { } c;)
        {
            var copy = await db.Set<Models.Documents.Document>().IgnoreQueryFilters().AsNoTracking().FirstAsync(d => d.Id == c, ct).ConfigureAwait(false);
            header.Add(copy);
            cursor = copy.IdChange;
        }

        // Every row of the document's lines, the history copies and the switched-off ones included.
        var rows = await db.Set<Transaction>().IgnoreQueryFilters().AsNoTracking().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false);
        var byId = rows.ToDictionary(r => r.Id);
        var copies = rows.Where(r => r.IdChange is not null).Select(r => r.IdChange!.Value).ToHashSet();
        var chains = rows.Where(r => !copies.Contains(r.Id)).Select(head =>
        {
            var chain = new List<Transaction> { head };
            for (var cursor = head.IdChange; cursor is { } c && byId.TryGetValue(c, out var copy);)
            {
                chain.Add(copy);
                cursor = copy.IdChange;
            }

            return chain;
        }).OrderBy(chain => chain[^1].CreatedOn).ToList();

        var userIds = header.Select(h => h.CreatedBy).Concat(rows.Select(r => r.CreatedBy)).OfType<Guid>().Distinct().ToList();
        var users = (await db.Set<User>().IgnoreQueryFilters().AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(u => u.Id).ToDictionary(g => g.Key, g => g.First().Name.Values.Values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? g.First().Username);
        string? Who(Guid? by) => by is { } b ? users.GetValueOrDefault(b) : null;

        return new DocumentHistoryDto(
            [.. header.Select(h => new HeaderVersionDto(h.CreatedOn, h.CreatedBy, Who(h.CreatedBy), h.Posted, h.PostingDate, h.DocumentDate, h.DueDate, h.ExternalNumber, h.FromName, h.ToName, h.PaymentMethodId))],
            [.. chains.Select(chain => new LineHistoryDto(chain[0].Id,
                [.. chain.Select((t, i) => new LineVersionDto(t.CreatedOn, t.CreatedBy, Who(t.CreatedBy), i == 0 ? t.Active : true, t.ElementName, t.Quantity, t.UnitName, t.Price, t.Discount))]))]);
    }
}
