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

using DocumentEntities = EntityService<DocumentCategory, DocumentType, InterDocumentTypeCategory, DocumentTypeInfo, DocumentTypeInfoChoice, Document, DocumentInfo,
    InterDocumentCategory, DocumentAccess>;

/// <summary>
/// Financial documents with their transactions and totals, with these rules:
/// <list type="bullet">
/// <item>A document is an element of the documents entity: its type's tree, its categories, the type's next code; a
/// name and code are unique under the same parent and type. It is made in a company (or one of its cost centres) and starts unposted.</item>
/// <item>A user uses only the document types given to the user or to one of the user's roles.</item>
/// <item>Transactions are never updated: every save switches the document's transactions and totals off and writes them again.
/// Each transaction type, configuration and VAT group must
/// be in the document type's configuration.</item>
/// <item>A line: value = (price − discount per unit) × quantity, VAT = value × the VAT group's rate / 100, each rounded to the cent, value with VAT =
/// value + VAT, discount 0 and quantity 1 by default; each amount in the local currency is the amount × the exchange rate.</item>
/// <item>Posting is final: a posted document and its transactions never change or are switched off; a correction is a new document.</item>
/// <item>A user editing a document holds it: others may read it but not change it until it is released or the hold
/// runs out; holding one releases the user's others.</item>
/// <item>Switching a document off switches off the documents under it and all their transactions.</item>
/// </list>
/// </summary>
/// <summary>What is left to reverse of a line: its quantity and the serial numbers not yet back.</summary>
public sealed record ReversibleLineDto(Guid Id, decimal Left, IReadOnlyList<string> Serials, bool Whole = false);

/// <summary>A document linked to an opportunity, as its panel lists it.</summary>
public sealed record OpportunityDocumentDto(Guid Id, string? Code, string? Type, DateOnly? Date, bool Posted, Guid? CategoryId);

public sealed partial class DocumentService(ErpDbContext db, RequestContext request, Visibility visibility, TimeProvider clock,
    Fiscalisation.PostedDocuments? posted = null)
{
    /// <summary>
    /// The company property (on the Company cost-centre type, next to NIPT, address…) that says how many minutes a hold lasts without
    /// being renewed; empty means it lasts until it is released.
    /// </summary>
    public const string HoldTimeoutCode = PropertyCodes.HoldTimeout;

    private DocumentEntities? _entities;
    private Guid _company;

    // The mode a save or a posting runs in (audit item 20): one record, set for the duration of one call by Within(...), which always puts the
    // previous mode back, so no mode is left behind by an error or carried into the next call.
    private SaveMode _mode = new();

    /// <summary>
    /// The mode of one save or posting.
    /// <list type="bullet">
    /// <item>Reversing: the document a reversal is being made from (ReverseAsync is the only way a reversal is made).</item>
    /// <item>GroupSale: the group's sale a company's draft is made from (SaveForCompanyAsync): its lines may stay open for the company to fill in.</item>
    /// <item>Remaps: the chart a re-map of a period brings to today's mapping (SaveRemapAsync).</item>
    /// <item>SheetTotals: debit and credit of a sheet's journals so far, while the sheet posts them: each may be one-sided, the sheet balances.</item>
    /// <item>JournalsChecked: a sheet whose journals were just posted, each checked against the closed periods of its own charts.</item>
    /// <item>ReversalUnder: the reversal sheet a journal's reversal is made under (ReverseSheetAsync): it posts them together.</item>
    /// <item>TillSource: the contract a till bill is made from (MakeAtTillAsync): the till checked it, the cashier may not see it.</item>
    /// </list>
    /// </summary>
    private sealed record SaveMode(Document? Reversing = null, Guid? GroupSale = null, Guid? Remaps = null, (decimal Debit, decimal Credit)? SheetTotals = null,
        Guid? JournalsChecked = null, Guid? ReversalUnder = null, Guid? TillSource = null);

    /// <summary>Runs in <paramref name="mode"/> until the returned scope is disposed, then puts the previous mode back.</summary>
    private ModeScope Within(SaveMode mode)
    {
        var previous = _mode;
        _mode = mode;
        return new ModeScope(this, previous);
    }

    private readonly struct ModeScope(DocumentService owner, SaveMode previous) : IDisposable
    {
        public void Dispose() => owner._mode = previous;
    }

    private Approvals? _approvals;

    /// <summary>
    /// The approvals as this service's own request and company see them (a group's sale writes in another company: injecting the request's
    /// would ask the wrong company), made once.
    /// </summary>
    private Approvals ApprovalsHere => _approvals ??= new(db, request, visibility, clock);

    /// <summary>The categories, types and lists of documents, as for every entity.</summary>
    public DocumentEntities Entities => _entities ??= new(db, request, visibility) { CodeMakesUnique = true, Fill = FillDocument };

    // ---------- Document types per user ----------

    /// <summary>The active document types the request may use, optionally of one category.</summary>
    public async Task<IReadOnlyList<ElementTypeDto>> AllowedTypesAsync(Guid? categoryId, CancellationToken ct)
    {
        var types = (await Entities.TypesAsync(ct).ConfigureAwait(false)).Where(t => t.Active && (categoryId is null || t.CategoryIds.Contains(categoryId.Value)));
        if (request.IsAdministrator)
        {
            return [.. types];
        }

        var given = await GivenTypesAsync(ct).ConfigureAwait(false);
        return [.. types.Where(t => given.Contains(t.Id!.Value))];
    }

    /// <summary>Gives a document type to exactly these users and roles; for administrators only.</summary>
    public async Task SaveTypeUsersAsync(Guid typeId, IReadOnlyCollection<Guid> userIds, IReadOnlyCollection<Guid> roleIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        ArgumentNullException.ThrowIfNull(roleIds);
        if (!request.IsAdministrator)
        {
            throw ValidationException.For("rights", "Only an administrator gives document types to users.");
        }

        var type = (await Entities.TypesAsync(ct).ConfigureAwait(false)).FirstOrDefault(t => t.Id == typeId)
            ?? throw ValidationException.For("typeId", "The document type does not exist.");
        var links = await db.Set<InterDocumentTypeUser>().Where(l => l.DocumentTypeId == typeId).ToListAsync(ct).ConfigureAwait(false);
        foreach (var gone in links.Where(l => (l.UserId is { } u && !userIds.Contains(u)) || (l.RoleId is { } r && !roleIds.Contains(r))))
        {
            gone.Active = false;
        }

        foreach (var user in userIds.Distinct().Where(u => links.All(l => l.UserId != u)))
        {
            db.Add(new InterDocumentTypeUser { DocumentTypeId = typeId, UserId = user, OwnerId = type.OwnerId });
        }

        foreach (var role in roleIds.Distinct().Where(r => links.All(l => l.RoleId != r)))
        {
            db.Add(new InterDocumentTypeUser { DocumentTypeId = typeId, RoleId = role, OwnerId = type.OwnerId });
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    // ---------- Documents ----------

    /// <summary>One document with its transactions in order, its totals and the documents it was created from; null when not visible.</summary>
    public async Task<DocumentDto?> DocumentAsync(Guid id, CancellationToken ct)
    {
        if (await Entities.ElementAsync(id, ct).ConfigureAwait(false) is not { } element)
        {
            return null;
        }

        var document = await db.Set<Document>().AsNoTracking().FirstAsync(d => d.Id == id, ct).ConfigureAwait(false);
        var transactions = await db.Set<Transaction>().AsNoTracking().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false);
        var totals = await db.Set<DocumentTotal>().AsNoTracking().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false);
        var from = await db.Set<InterDocumentDocument>().AsNoTracking().Where(l => l.Document2Id == id && l.Document1Id != null)
            .Select(l => l.Document1Id!.Value).ToListAsync(ct).ConfigureAwait(false);
        var serials = (await db.Set<TransactionSerial>().AsNoTracking().Where(s => transactions.Select(t => t.Id).Contains(s.TransactionId)).OrderBy(s => s.Id).ToListAsync(ct).ConfigureAwait(false))
            .ToLookup(s => s.TransactionId);
        var lineProducts = transactions.Select(t => t.ElementId).OfType<Guid>().Distinct().ToList();
        var tracked = (await (from p in db.Set<Product>().AsNoTracking() join k in db.Set<ProductType>().AsNoTracking() on p.TypeId equals k.Id
                              where lineProducts.Contains(p.Id) && k.TracksSerial select p.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        var withLots = (await (from p in db.Set<Product>().AsNoTracking() join k in db.Set<ProductType>().AsNoTracking() on p.TypeId equals k.Id
                               where lineProducts.Contains(p.Id) && k.TracksLot select p.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        return new DocumentDto
        {
            Id = element.Id, OwnerId = element.OwnerId, IdSup = element.IdSup, Active = element.Active, CreatedOn = element.CreatedOn, CreatedBy = element.CreatedBy,
            TypeId = element.TypeId, Code = element.Code, Name = element.Name, Description = element.Description, IsComposite = element.IsComposite,
            CategoryIds = element.CategoryIds, Values = element.Values, AccessUserIds = element.AccessUserIds, AccessRoleIds = element.AccessRoleIds,
            CompanyId = document.CompanyId, PostingDate = document.PostingDate, DocumentDate = document.DocumentDate, FromId = document.FromId,
            FromName = document.FromName, ToId = document.ToId, ToName = document.ToName, Posted = document.Posted, ExternalNumber = document.ExternalNumber, DueDate = document.DueDate, OpportunityId = document.OpportunityId,
            PaymentMethodId = document.PaymentMethodId, TableId = document.TableId,
            Transactions = [.. transactions.OrderBy(Line).Select(t => ToDto(t) with { TracksSerial = t.ElementId is { } product && tracked.Contains(product), TracksLot = t.ElementId is { } lotted && withLots.Contains(lotted),
                Serials = [.. serials[t.Id].Select(s => new TransactionSerialDto(s.Serial, s.PartNumber))] })], CreatedFromIds = from, Totals = [.. totals.Select(ToDto)],
            ReversedDocumentId = document.ReversedDocumentId, ReversedDocumentCode = document.ReversedDocumentCode, ArchiveReference = document.ArchiveReference,
        };
    }

    /// <summary>
    /// Creates or changes a document with its transactions. Everything is checked first, and the whole save is one database transaction,
    /// so a refused save leaves nothing behind.
    /// </summary>
    public async Task<DocumentDto> SaveAsync(DocumentDto dto, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(dto);
        // An empty line (null in the list) is refused like any other wrong line, not left to fail further on.
        dto = dto with { Transactions = dto.Transactions ?? [] };
        var empty = dto.Transactions.Select((line, i) => (line, i)).Where(x => x.line is null).ToDictionary(x => $"transactions[{x.i}]", _ => "The line is empty.");
        if (empty.Count > 0)
        {
            throw new ValidationException(empty);
        }

        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false)
            ?? throw ValidationException.For("ownerId", "Documents are made in a company or one of its cost centres, not at the corporate.");
        var type = await AllowedTypeAsync(dto.TypeId, ct).ConfigureAwait(false);
        // A reversal is made only by reversing the document it reverses (the founder's rule, 2026-10-30): a document of a reversal type is
        // never saved on its own, nor changed afterwards.
        if (_mode.Reversing is null && await db.Set<DocumentType>().AsNoTracking().AnyAsync(t => t.Id == dto.TypeId && t.IsReversal, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("typeId", $"{ErrorCodes.ReversalError}: a reversal is made only by reversing the document it reverses.");
        }

        // Its places are of the branches ticked for the document type; a reversal takes the places of the document it reverses.
        if (_mode.Reversing is null && await new DocumentPlaces(db, request, visibility).ErrorsAsync(dto, ct).ConfigureAwait(false) is { Count: > 0 } misplaced)
        {
            throw new ValidationException(misplaced);
        }

        // A payment method is one the document type allows (when it names any).
        if (dto.PaymentMethodId is { } method)
        {
            var allowed = await db.Set<Models.Payments.InterPaymentMethodDocumentType>().AsNoTracking().Where(l => l.DocumentTypeId == dto.TypeId && l.PaymentMethodId != null)
                .Select(l => l.PaymentMethodId!.Value).ToListAsync(ct).ConfigureAwait(false);
            if (!await db.Set<Models.Payments.PaymentMethod>().AnyAsync(p => p.Id == method, ct).ConfigureAwait(false) || (allowed.Count > 0 && !allowed.Contains(method)))
            {
                throw ValidationException.For("paymentMethodId", $"{ErrorCodes.NotConfiguredError}: the document type does not take this payment method.");
            }
        }

        if (dto.Id is { } id)
        {
            var existing = await db.Set<Document>().AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct).ConfigureAwait(false)
                ?? throw ValidationException.For("id", "The document does not exist.");
            // Changing a document needs the right to write it, as posting it does (the 2026-12-22 review).
            if (!await Entities.MayWriteElementAsync(id, ct).ConfigureAwait(false))
            {
                throw ValidationException.For("id", "The document does not exist, or you may not write it.");
            }

            await CheckOpenAsync(existing, ct).ConfigureAwait(false);
        }

        var lines = await LinesAsync(type.Id!.Value, dto, ct).ConfigureAwait(false);
        // An order at a point of sale that needs a shift is refused without one: the order is never posted, so its save is where that is checked.
        if (await db.Set<Models.Products.PointOfSaleSetting>().AsNoTracking().AnyAsync(s => s.Active && s.OrderTypeId == type.Id, ct).ConfigureAwait(false)
            && await new Pos.PosShifts(db, request, visibility, clock).RefusalAsync(new Document { TypeId = type.Id!.Value, FromId = dto.FromId, CompanyId = company }, lines, ct).ConfigureAwait(false) is { } noShift)
        {
            throw ValidationException.For("shift", noShift);
        }

        // The opportunity a document is for is one of the company's.
        if (dto.OpportunityId is { } opportunity)
        {
            var seenNodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
            if (!await db.Set<Gamma.Erp.Models.Opportunities.Opportunity>().AsNoTracking()
                    .AnyAsync(o => o.Id == opportunity && o.Active && (o.OwnerId == null || seenNodes.Contains(o.OwnerId.Value)), ct).ConfigureAwait(false))
            {
                throw ValidationException.For("opportunityId", "The opportunity does not exist in this company.");
            }
        }

        // A line can't take more than its warehouse has (the founder's rule): refused already on saving, with the places that have it. A type that is
        // never posted (an offer, an order, a contract) moves nothing, so it is not checked.
        if (!await db.Set<DocumentType>().AsNoTracking().AnyAsync(t => t.Id == type.Id && t.NeverPosted, ct).ConfigureAwait(false))
        {
            await new MovementService(db).PlanAsync(new Document { TypeId = type.Id!.Value, FromId = dto.FromId, ToId = dto.ToId, CompanyId = company, OwnerId = request.NodeId },
                lines, ct).ConfigureAwait(false);
        }
        foreach (var source in dto.CreatedFromIds)
        {
            if (source == dto.Id || (source != _mode.TillSource && await Entities.ElementAsync(source, ct).ConfigureAwait(false) is null))
            {
                throw ValidationException.For("createdFromIds", "A document it was created from does not exist.");
            }
        }

        // A line may point at the line it comes from (id_sup, e.g. the sold line a reversal reverses), only one of a document it was made from.
        var sourceLines = dto.Transactions.Where(t => t.IdSup is not null).Select(t => t.IdSup!.Value).ToList();
        if (sourceLines.Count > 0)
        {
            var sources = dto.CreatedFromIds.ToList();
            var known = await db.Set<Transaction>().AsNoTracking().Where(t => sourceLines.Contains(t.Id) && t.DocumentId != null && sources.Contains(t.DocumentId.Value))
                .Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false);
            if (sourceLines.Except(known).Any())
            {
                throw ValidationException.For("transactions", "A line can only come from a line of a document this one was created from.");
            }
        }

        _company = company;
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        var named = dto.Name.Values.Any(v => !string.IsNullOrWhiteSpace(v)) ? dto : dto with { Name = type.Name };
        var saved = await Entities.SaveElementAsync(named, ct).ConfigureAwait(false);
        var document = await db.Set<Document>().FirstAsync(d => d.Id == saved.Id, ct).ConfigureAwait(false);
        await SwitchOffLinesAsync(document.Id, ct).ConfigureAwait(false);
        foreach (var (line, i) in lines.Select((l, i) => (l, i)))
        {
            (line.DocumentId, line.CompanyId, line.OwnerId, line.Code) = (document.Id, document.CompanyId, document.OwnerId, (i + 1).ToString(CultureInfo.InvariantCulture));
            db.Add(line);
            db.AddRange(dto.Transactions[i].Serials.Where(s => !string.IsNullOrWhiteSpace(s.Serial)).Select(s => new TransactionSerial
            {
                TransactionId = line.Id, Serial = s.Serial.Trim(), PartNumber = string.IsNullOrWhiteSpace(s.PartNumber) ? null : s.PartNumber.Trim(), OwnerId = document.OwnerId,
            }));
        }

        foreach (var total in Totals(lines, await LineSigns.ReadAsync(db, document.TypeId, ct).ConfigureAwait(false)))
        {
            (total.DocumentId, total.CompanyId, total.OwnerId) = (document.Id, document.CompanyId, document.OwnerId);
            db.Add(total);
        }

        var links = await db.Set<InterDocumentDocument>().Where(l => l.Document2Id == document.Id).ToListAsync(ct).ConfigureAwait(false);
        foreach (var gone in links.Where(l => l.Document1Id is not { } s || !dto.CreatedFromIds.Contains(s)))
        {
            gone.Active = false;
        }

        foreach (var source in dto.CreatedFromIds.Distinct().Where(s => links.All(l => l.Document1Id != s)))
        {
            db.Add(new InterDocumentDocument { Document1Id = source, Document2Id = document.Id, OwnerId = document.OwnerId });
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        return (await DocumentAsync(document.Id, ct).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Saves the purchase a group's sale makes in this company (<see cref="GroupPurchaseService"/>): what the company has no match for stays
    /// empty on the lines, and posting checks them again.
    /// </summary>
    internal async Task<DocumentDto> SaveForCompanyAsync(DocumentDto dto, Guid groupSale, CancellationToken ct)
    {
        using (Within(_mode with { GroupSale = groupSale }))
        {
            return await SaveAsync(dto, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Saves a re-map of a period (<see cref="Posting.ChartRemap"/>): the sheet and its rows carry the chart they bring to today's mapping.</summary>
    internal async Task<SheetDto> SaveRemapAsync(SheetDto dto, Guid chartCategory, CancellationToken ct)
    {
        using (Within(_mode with { Remaps = chartCategory }))
        {
            return await SaveSheetAsync(dto, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Switches a document off with the documents under it and all their transactions and totals.</summary>
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var document = await WritableAsync(id, ct).ConfigureAwait(false);
        if (document.ArchiveReference is not null || (document.Posted && await db.Set<DocumentType>().AsNoTracking().AnyAsync(t => t.Id == document.TypeId && t.NeverPosted, ct).ConfigureAwait(false)))
        {
            // It booked nothing (an offer, a contract, an order, a bill brought in from the system used before), so switching it off cancels it; only another user's hold stops it.
            if (await HolderAsync(document.Id, ct).ConfigureAwait(false) is { } holder && holder != request.UserId)
            {
                throw ValidationException.For("working", $"{ErrorCodes.LockedError}: another user is editing the document.");
            }
        }
        else
        {
            await CheckOpenAsync(document, ct).ConfigureAwait(false);
        }

        if (await (from l in db.Set<InterDocumentDocument>().AsNoTracking() join d in db.Set<Document>().AsNoTracking() on l.Document2Id equals d.Id
                   where l.Active && l.Document1Id == id && d.Active select d.Id).AnyAsync(ct).ConfigureAwait(false))
        {
            throw ValidationException.For("active", "Documents were made from it: switch those off first.");
        }

        var children = await db.Set<Document>().Where(d => d.IdSup == id).ToListAsync(ct).ConfigureAwait(false);
        if (children.Any(c => c.Posted))
        {
            throw ValidationException.For("posted", $"{ErrorCodes.PostedError}: a document under it is posted.");
        }

        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        foreach (var child in children)
        {
            await SwitchOffLinesAsync(child.Id, ct).ConfigureAwait(false);
            child.Active = false;
        }

        await SwitchOffLinesAsync(id, ct).ConfigureAwait(false);
        await ReleaseAsync(id, everyone: true, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await Entities.DeleteElementAsync(id, ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Posts a document: its entries through the scenarios (<see cref="PostingService"/>), then the document and its
    /// transactions marked posted. All or nothing: every entry is worked out and
    /// checked first, and everything is written in one database transaction. From then on the document is final.
    /// </summary>
    private async Task<DocumentDto> PostOneAsync(Guid id, CancellationToken ct)
    {
        // The transaction first, and the document held in it: everything below is read and written inside it, so a second posting of the same
        // document waits and then finds it posted, and nothing it reads can change under it before it writes (PostingLocks).
        await using var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false) : null;
        await PostingLocks.HoldDocumentAsync(db, id, ct).ConfigureAwait(false);
        var document = await WritableAsync(id, ct).ConfigureAwait(false);
        if (db.Entry(document).State == EntityState.Unchanged)
        {
            // Read before the hold (earlier in the same request): as stored now.
            await db.Entry(document).ReloadAsync(ct).ConfigureAwait(false);
        }

        await CheckOpenAsync(document, ct).ConfigureAwait(false);
        // A type that books nothing (an offer, a contract, an order; the founder, 2026-11-04): posting writes no entry, moves no stock and opens no invoice,
        // it only makes the document final. Its posting date is its document date when none is given.
        var booksNothing = await db.Set<DocumentType>().AsNoTracking().AnyAsync(t => t.Id == document.TypeId && t.NeverPosted, ct).ConfigureAwait(false);
        if (booksNothing)
        {
            document.PostingDate ??= document.DocumentDate;
        }

        if (document.PostingDate is null)
        {
            throw ValidationException.For("postingDate", "A document is posted on its posting date: it has none.");
        }

        var closed = _mode.JournalsChecked == document.Id ? null : await PostingLocks.ClosedUntilAsync(db, document.CompanyId, document.TypeId, ct).ConfigureAwait(false);
        if (closed is { } until && document.PostingDate <= until)
        {
            throw ValidationException.For("postingDate", $"{ErrorCodes.PeriodClosedError}: the period is closed up to {until:yyyy-MM-dd}.");
        }

        if (booksNothing)
        {
            // A point of sale's order stays as the till uses it (the founder, 2026-11-04): open on its table until it is billed there.
            if (await db.Set<Models.Products.PointOfSaleSetting>().AsNoTracking().AnyAsync(p => p.Active && p.OrderTypeId == document.TypeId, ct).ConfigureAwait(false))
            {
                throw ValidationException.For("typeId", "A point-of-sale order is billed at the till, not posted.");
            }

            if (await ApprovalsHere.RefusalAsync(document, ct).ConfigureAwait(false) is { } waiting)
            {
                throw ValidationException.For("approval", $"{ErrorCodes.NotAllowedError}: {waiting}");
            }

            document.Posted = true;
            foreach (var line in await db.Set<Transaction>().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false))
            {
                line.Posted = true;
            }

            await ReleaseAsync(id, everyone: true, ct).ConfigureAwait(false);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            if (transaction is not null)
            {
                await transaction.CommitAsync(ct).ConfigureAwait(false);
            }

            return (await DocumentAsync(id, ct).ConfigureAwait(false))!;
        }

        // Everything is checked again: a saved document may still have lines left open (a purchase made from a sale of the group).
        await LinesAsync(document.TypeId, (await DocumentAsync(id, ct).ConfigureAwait(false))!, ct).ConfigureAwait(false);
        var lines = (await db.Set<Transaction>().Where(t => t.DocumentId == id).ToListAsync(ct).ConfigureAwait(false)).OrderBy(Line).ToList();
        if (lines.Any(l => l.ExchangeRate is null))
        {
            throw ValidationException.For("exchangeRate", "A foreign currency needs its exchange rate: set it on the document and save it.");
        }

        // The founder (2026-11-03): a document over its writer's approval limit is not posted either, not only kept from making the next one.
        if (await ApprovalsHere.RefusalAsync(document, ct).ConfigureAwait(false) is { } waits)
        {
            throw ValidationException.For("approval", $"{ErrorCodes.NotAllowedError}: {waits}");
        }

        if (await new Pos.PosShifts(db, request, visibility, clock).RefusalAsync(document, lines, ct).ConfigureAwait(false) is { } noShift)
        {
            throw ValidationException.For("shift", noShift);
        }

        await CheckCalculatedAsync(document, lines, ct).ConfigureAwait(false);

        // The payment's cover first: it writes the exchange difference each line carries, which the partner's balance and the entries read.
        var openItems = new OpenItems(db, visibility);
        var kind = await db.Set<DocumentType>().AsNoTracking().FirstAsync(t => t.Id == document.TypeId, ct).ConfigureAwait(false);
        // What the posting reads and then writes is held from here: the stock and cost layers of its products, the partner's open items.
        await PostingLocks.HoldForPostingAsync(db, document, lines, kind.PaysOpenItems, ct).ConfigureAwait(false);
        if (kind.PaysOpenItems)
        {
            await openItems.CoverAsync(document, lines, ct).ConfigureAwait(false);
        }

        // A foreign-currency revaluation: its line types say whether they revalue receivables or payables.
        var revalues = await db.Set<InterDocumentTypeTransactionType>().AsNoTracking()
            .Where(l => l.DocumentTypeId == document.TypeId && l.TransactionTypeId != null && l.RevaluesReceivables != null)
            .ToDictionaryAsync(l => l.TransactionTypeId!.Value, l => l.RevaluesReceivables!.Value, ct).ConfigureAwait(false);
        if (revalues.Count > 0)
        {
            await openItems.RevalueAsync(document, lines, revalues, ct).ConfigureAwait(false);
        }

        // The movements next: they give each line the stock cost it took (first in, first out), which the entries can read.
        var movements = await new MovementService(db).PostingPlanAsync(document, lines, ct).ConfigureAwait(false);

        if (kind.HoldsOpenItem && document.DueDate is null)
        {
            document.DueDate = await openItems.DueDateAsync(document, ct).ConfigureAwait(false);
        }

        var assets = new Depreciation.AssetSale(db);
        await assets.FillAsync(document, lines, ct).ConfigureAwait(false);
        var posting = new PostingService(db);
        var entries = await posting.EntriesAsync(document, lines, ct, balanced: _mode.SheetTotals is null).ConfigureAwait(false);
        if (_mode.SheetTotals is var (sheetDebit, sheetCredit))
        {
            _mode = _mode with { SheetTotals = (sheetDebit + entries.Sum(e => e.Debit), sheetCredit + entries.Sum(e => e.Credit)) };
        }

        posting.Write(document, entries);
        await movements.ApplyAsync(ct).ConfigureAwait(false);
        await assets.CloseAsync(document, lines, ct).ConfigureAwait(false);
        await new Payroll.PayslipDetails(db, visibility).KeepAsync(document, ct).ConfigureAwait(false);
        document.Posted = true;
        foreach (var line in lines)
        {
            line.Posted = true;
        }

        await ReleaseAsync(id, everyone: true, ct).ConfigureAwait(false);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        // A sale from the group is the company's purchase: made here, so one refused refuses the posting.
        await new GroupPurchaseService(db, request, clock).MakeDraftAsync(document, lines, ct).ConfigureAwait(false);
        if (transaction is not null)
        {
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }

        // Fiskalizimi: reported once the request's database work is committed (a bill of a transaction that rolls back is not posted then, and is skipped).
        posted?.Add(id);
        return (await DocumentAsync(id, ct).ConfigureAwait(false))!;
    }
}
