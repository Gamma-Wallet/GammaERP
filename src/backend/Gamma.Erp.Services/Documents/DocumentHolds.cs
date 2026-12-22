using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Models.Units;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Posting;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

public sealed partial class DocumentService
{
    // ---------- Holding a document while editing it ----------

    /// <summary>
    /// The request's user holds the document to edit it: the user's other holds are released, and calling
    /// it again renews the hold. A posted document is final and is not held; one another user holds is refused.
    /// </summary>
    public async Task HoldAsync(Guid id, CancellationToken ct)
    {
        var user = request.UserId ?? throw ValidationException.For("user", "Only a user holds a document.");
        var document = await WritableAsync(id, ct).ConfigureAwait(false);
        await CheckOpenAsync(document, ct).ConfigureAwait(false);
        var rows = await db.Set<DocumentWorking>().Where(w => (w.UserId == user && w.Working) || w.DocumentId == id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var other in rows.Where(w => w.DocumentId != id))
        {
            other.Working = false;
        }

        if (rows.FirstOrDefault(w => w.DocumentId == id) is { } row)
        {
            (row.UserId, row.Working) = (user, true);
            db.Entry(row).Property(r => r.UserId).IsModified = true; // renews the hold (its time) even when nothing else changes
        }
        else
        {
            db.Add(new DocumentWorking { DocumentId = id, CompanyId = document.CompanyId, UserId = user, Working = true, OwnerId = document.OwnerId });
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Releases the request's user's hold on a document.</summary>
    public async Task ReleaseAsync(Guid id, CancellationToken ct)
    {
        await ReleaseAsync(id, everyone: false, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Releases every document the request's user holds, e.g. on signing out.</summary>
    public async Task ReleaseAllAsync(CancellationToken ct)
    {
        foreach (var row in await db.Set<DocumentWorking>().Where(w => w.UserId == request.UserId && w.Working).ToListAsync(ct).ConfigureAwait(false))
        {
            row.Working = false;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The user holding the document, or null when no one does. A hold runs out after the company's hold timeout
    /// (<see cref="HoldTimeoutCode"/>); with none set it lasts until it is released.
    /// </summary>
    public async Task<Guid?> HolderAsync(Guid id, CancellationToken ct)
    {
        var holds = db.Set<DocumentWorking>().AsNoTracking().Where(w => w.DocumentId == id && w.Working);
        var company = await db.Set<Document>().AsNoTracking().Where(d => d.Id == id).Select(d => (Guid?)d.CompanyId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (company is { } c && await HoldTimeoutAsync(c, ct).ConfigureAwait(false) is { } minutes)
        {
            var since = clock.GetUtcNow() - TimeSpan.FromMinutes((double)minutes);
            holds = holds.Where(w => w.CreatedOn > since);
        }

        return await holds.Select(w => w.UserId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The company's hold timeout in minutes: its value of the Company type's <see cref="HoldTimeoutCode"/> property, or null.</summary>
    private async Task<decimal?> HoldTimeoutAsync(Guid company, CancellationToken ct)
    {
        var values = await (from v in db.Set<CostCenterInfo>().AsNoTracking()
                            join p in db.Set<CostCenterTypeInfo>().AsNoTracking() on v.TypeInfoId equals p.Id
                            where v.ElementId == company && p.Kind == PropertyKind.Number && p.Code == HoldTimeoutCode
                            select new { v.Value }).ToListAsync(ct).ConfigureAwait(false);
        var value = values.FirstOrDefault()?.Value;
        return value is null ? null : value.GetValue<decimal>();
    }

    private async Task ReleaseAsync(Guid id, bool everyone, CancellationToken ct)
    {
        foreach (var row in await db.Set<DocumentWorking>().Where(w => w.DocumentId == id && w.Working && (everyone || w.UserId == request.UserId))
            .ToListAsync(ct).ConfigureAwait(false))
        {
            row.Working = false;
        }
    }
}
