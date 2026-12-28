using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>
/// Whether each kind of line of a document type adds to its total (1), takes away from it (-1) or stays out of it (0), as the type's configuration says
/// (<see cref="InterDocumentTypeTransactionType.TotalSign"/>). A kind that says nothing adds.
/// </summary>
public sealed class LineSigns
{
    private readonly Dictionary<Guid, int> signs;

    private LineSigns(Dictionary<Guid, int> signs) => this.signs = signs;

    public static async Task<LineSigns> ReadAsync(ErpDbContext db, Guid documentTypeId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var rows = await db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
            .Where(l => l.DocumentTypeId == documentTypeId && l.TransactionTypeId != null && l.TotalSign != null)
            .Select(l => new { Type = l.TransactionTypeId!.Value, Sign = l.TotalSign!.Value }).ToListAsync(ct).ConfigureAwait(false);
        return new LineSigns(rows.GroupBy(r => r.Type).ToDictionary(g => g.Key, g => Math.Sign(g.First().Sign)));
    }

    public int Of(Transaction line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return Of(line.TypeId);
    }

    public int Of(Guid lineType) => signs.GetValueOrDefault(lineType, 1);
}
