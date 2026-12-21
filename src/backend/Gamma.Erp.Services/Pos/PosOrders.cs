using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Pos;

/// <summary>
/// Bills open orders: those named, or a table's; with items, only those order lines and quantities (split bills, where the point of sale's settings allow it).
/// </summary>
public sealed record BillOrdersRequest(Guid BillTypeId, Guid OrderTypeId, Guid? TableId = null, IReadOnlyList<Guid>? OrderIds = null, Guid? PaymentMethodId = null,
    IReadOnlyList<BillItem>? Items = null, Guid? PointOfSaleId = null);

/// <summary>An order line and the quantity of it a split bill takes.</summary>
public sealed record BillItem(Guid LineId, decimal Quantity);

/// <summary>
/// Orders at the point of sale (the founder, 2026-11-02): a waiter sends an order, which moves no stock; the bill comes later, at payment, one bill from all the open orders of the table,
/// and takes what was produced from the point of sale. Whether a type makes the other is configuration (tbl_document_type_flow). A bill waits until a production point produced everything
/// routed to it. A cancelled order simply stops: what was produced stays in stock.
/// </summary>
public sealed class PosOrders(ErpDbContext db, Visibility visibility, DocumentService documents, ProductionDisplay display, PosService pos, TimeProvider clock)
{
    /// <summary>The open orders of a type, of one table or all.</summary>
    public async Task<IReadOnlyList<UnpaidBillDto>> OpenAsync(Guid orderType, Guid? table, CancellationToken ct)
    {
        var companies = await visibility.CompaniesAsync(ct).ConfigureAwait(false);
        return await PosService.OpenOrdersAsync(db, companies, orderType, table, ct).ConfigureAwait(false);
    }

    /// <summary>The items of the open orders still to bill, of one table or all: what a split by items chooses from.</summary>
    public async Task<IReadOnlyList<OrderItemDto>> ItemsAsync(Guid orderType, Guid? table, CancellationToken ct)
    {
        var open = await OpenAsync(orderType, table, ct).ConfigureAwait(false);
        return await PosService.OrderLinesLeftAsync(db, [.. open.Select(o => o.Id)], ct).ConfigureAwait(false);
    }

    /// <summary>One posted bill from the open orders, each of its lines pointing at the order's line.</summary>
    public async Task<DocumentDto> BillAsync(BillOrdersRequest bill, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bill);
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("billTypeId", "Bills belong to a company: choose one of its nodes.");
        if (!await db.Set<DocumentTypeFlow>().AsNoTracking().AnyAsync(f => f.SourceTypeId == bill.OrderTypeId && f.TargetTypeId == bill.BillTypeId, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("billTypeId", $"{ErrorCodes.NotConfiguredError}: this order does not make documents of that type.");
        }

        var open = await OpenAsync(bill.OrderTypeId, bill.TableId, ct).ConfigureAwait(false);
        var ids = open.Where(o => bill.OrderIds is not { Count: > 0 } named || named.Contains(o.Id)).Select(o => o.Id).ToList();
        if (ids.Count == 0)
        {
            throw ValidationException.For("orderIds", "There is no open order to bill.");
        }

        // What is left to bill of each line; with items, only those lines and quantities.
        var left = (await PosService.OrderLinesLeftAsync(db, ids, ct).ConfigureAwait(false)).ToDictionary(i => i.LineId);
        Dictionary<Guid, decimal> take;
        if (bill.Items is { Count: > 0 } items)
        {
            if (bill.PointOfSaleId is not { } at || !(await pos.SettingsAsync(at, TranslatedText.DefaultLanguage, ct).ConfigureAwait(false)).SplitBills)
            {
                throw ValidationException.For("items", $"{ErrorCodes.NotAllowedError}: this point of sale does not split bills; an administrator allows it in Point-of-sale settings (Split bills).");
            }

            take = [];
            foreach (var group in items.GroupBy(i => i.LineId))
            {
                var quantity = group.Sum(i => i.Quantity);
                if (!left.TryGetValue(group.Key, out var item))
                {
                    throw ValidationException.For("items", "An item is not on an open order of this table.");
                }

                if (quantity <= 0 || quantity > item.Left)
                {
                    throw ValidationException.For("items", $"{item.Product}: choose more than 0 and at most {item.Left:0.###}.");
                }

                take[group.Key] = quantity;
            }

            ids = [.. ids.Where(id => left.Values.Any(i => i.OrderId == id && take.ContainsKey(i.LineId)))];
        }
        else
        {
            take = left.ToDictionary(i => i.Key, i => i.Value.Left);
        }

        if (await display.NotProducedAsync(company, ids, ct).ConfigureAwait(false) is { Count: > 0 } waiting)
        {
            throw ValidationException.For("orderIds", $"{ErrorCodes.NotAllowedError}: not produced yet: {string.Join(", ", waiting)}.");
        }

        var orders = new List<DocumentDto>();
        foreach (var id in ids)
        {
            orders.Add((await documents.DocumentAsync(id, ct).ConfigureAwait(false))!);
        }

        var first = orders[0];
        var categories = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.TypeId == bill.BillTypeId).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        var day = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        var saved = await documents.SaveAsync(new DocumentDto
        {
            TypeId = bill.BillTypeId, CategoryIds = categories, DocumentDate = day, PostingDate = day, FromId = first.FromId, FromName = first.FromName, ToId = first.ToId, ToName = first.ToName,
            PaymentMethodId = bill.PaymentMethodId ?? first.PaymentMethodId, TableId = first.TableId, CreatedFromIds = ids,
            Transactions = [.. orders.SelectMany(o => o.Transactions).Where(l => l.Id is { } line && take.ContainsKey(line))
                .Select(l => Part(l, take[l.Id!.Value]) with { IdSup = l.Id, Id = null, Code = null, DocumentId = null, Posted = false })],
        }, ct).ConfigureAwait(false);
        var posted = await documents.PostAsync(saved.Id!.Value, ct).ConfigureAwait(false);
        await transaction.CommitAsync(ct).ConfigureAwait(false);
        return posted;
    }

    /// <summary>
    /// The line as billed: whole, or a part of its quantity (split bills). A part keeps the unit price and the discount (both per unit); the amounts are worked out again
    /// on saving from the price and quantity.
    /// </summary>
    private static TransactionDto Part(TransactionDto line, decimal quantity) =>
        line.Quantity == quantity ? line : line with
        {
            Quantity = quantity,
            Value = null, Vat = null, ValueVat = null, ValueLcu = null, VatLcu = null, ValueVatLcu = null, DiscountLcu = null,
        };

    /// <summary>Cancels an order not billed yet. What was produced for it stays in stock.</summary>
    public async Task CancelAsync(Guid id, CancellationToken ct)
    {
        if (await (from l in db.Set<InterDocumentDocument>().AsNoTracking() join d in db.Set<Document>().AsNoTracking() on l.Document2Id equals d.Id
                   where l.Active && d.Active && l.Document1Id == id select d.Id).AnyAsync(ct).ConfigureAwait(false))
        {
            throw ValidationException.For("id", $"{ErrorCodes.NotAllowedError}: this order is billed; reverse the bill instead.");
        }

        await documents.DeleteAsync(id, ct).ConfigureAwait(false);
    }
}
