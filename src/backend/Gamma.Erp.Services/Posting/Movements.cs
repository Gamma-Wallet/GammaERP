using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Platform;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Gamma.Erp.Services.Posting;

/// <summary>The balance, stock and product-value changes of one posting, applied in posting's own database transaction.</summary>
public sealed class Movements(ErpDbContext db, Document document, CostLayerBook? layers = null)
{
    private readonly List<Func<CancellationToken, Task>> _changes = [];

    // The specific products already found or made, so a line of the same product reads nothing again.
    private readonly Dictionary<(Guid Product, Guid Unit), Guid> _specifics = [];

    internal void Balance(IEntityType table, IEntityType element, Guid holder, Transaction t, decimal debit, decimal credit, decimal debitLcu, decimal creditLcu) =>
        _changes.Add(_ =>
        {
            var row = Activator.CreateInstance(table.ClrType)!;
            MovementService.Set(row, nameof(Row.OwnerId), document.OwnerId);
            MovementService.Set(row, "CompanyId", document.CompanyId);
            MovementService.Set(row, $"{element.ClrType.Name}Id", holder);
            MovementService.Set(row, "DocumentId", document.Id);
            MovementService.Set(row, "CurrencyId", t.CurrencyId);
            MovementService.Set(row, "ExchangeRate", t.ExchangeRate);
            MovementService.Set(row, "Debit", debit);
            MovementService.Set(row, "Credit", credit);
            MovementService.Set(row, "DebitLcu", debitLcu);
            MovementService.Set(row, "CreditLcu", creditLcu);
            db.Add(row);
            return Task.CompletedTask;
        });

    internal void ProductValue(Transaction t, Guid product, Guid unit, decimal debit, decimal credit, decimal debitLcu, decimal creditLcu, bool recordPrice) =>
        _changes.Add(async ct =>
        {
            var specific = await SpecificAsync(product, unit, ct).ConfigureAwait(false);
            db.Add(new ProductBalance
            {
                OwnerId = document.OwnerId, CompanyId = document.CompanyId, ProductSpecificUnitId = specific, DocumentId = document.Id, CurrencyId = t.CurrencyId,
                ExchangeRate = t.ExchangeRate, Debit = debit, Credit = credit, DebitLcu = debitLcu, CreditLcu = creditLcu,
            });
            if (recordPrice)
            {
                db.Add(new ProductPurchasePrice
                {
                    OwnerId = document.OwnerId, CompanyId = document.CompanyId, ProductId = t.ElementId, ProductSpecificUnitId = specific, DocumentId = document.Id,
                    VatGroupId = t.VatGroupId, CurrencyId = t.CurrencyId, Value = t.Value, ExchangeRate = t.ExchangeRate, ValueLcu = t.ValueLcu,
                });
            }
        });

    /// <summary>A serial number goes to who now holds it: its register row, made the first time, and its line's link to it.</summary>
    internal void Serial(TransactionSerial line, ProductSerial? known, Guid product, string? holderTable, Guid? holder) =>
        _changes.Add(ct =>
        {
            var row = known;
            if (row is null)
            {
                row = new ProductSerial { CompanyId = document.CompanyId, ProductId = product, Serial = line.Serial, PartNumber = line.PartNumber, OwnerId = document.OwnerId };
                db.Add(row);
            }

            (row.HolderTable, row.HolderId) = (holderTable, holder);
            line.ProductSerialId = row.Id;
            return Task.CompletedTask;
        });

    /// <summary>A line's quantity of a lot goes from one holder to the other; the lot is made the first time.</summary>
    internal void Lot(Transaction t, Guid product, Guid unit, string number, DateOnly? expiry, string? fromTable, Guid? from, decimal taken, string? toTable, Guid? to, decimal quantity) =>
        _changes.Add(async ct =>
        {
            var lot = db.ChangeTracker.Entries<ProductLot>().Select(e => e.Entity).FirstOrDefault(l => l.Active && l.CompanyId == document.CompanyId && l.ProductId == product && l.Lot == number)
                ?? await db.Set<ProductLot>().FirstOrDefaultAsync(l => l.Active && l.CompanyId == document.CompanyId && l.ProductId == product && l.Lot == number, ct).ConfigureAwait(false);
            if (lot is null)
            {
                lot = new ProductLot { CompanyId = document.CompanyId, ProductId = product, Lot = number, OwnerId = document.OwnerId };
                db.Add(lot);
            }

            lot.ExpiryDate ??= expiry;
            t.ProductLotId = lot.Id;
            if (from is { } giver && taken != 0)
            {
                await LotStockAsync(lot, unit, fromTable, giver, -taken, ct).ConfigureAwait(false);
            }

            if (to is { } taker)
            {
                await LotStockAsync(lot, unit, toTable, taker, quantity, ct).ConfigureAwait(false);
            }
        });

    private async Task LotStockAsync(ProductLot lot, Guid unit, string? table, Guid holder, decimal change, CancellationToken ct)
    {
        var row = db.ChangeTracker.Entries<ProductLotStock>().Select(e => e.Entity).FirstOrDefault(s => s.Active && s.ProductLotId == lot.Id && s.UnitId == unit && s.HolderId == holder)
            ?? await db.Set<ProductLotStock>().FirstOrDefaultAsync(s => s.Active && s.ProductLotId == lot.Id && s.UnitId == unit && s.HolderId == holder, ct).ConfigureAwait(false);
        if (row is null)
        {
            row = new ProductLotStock { CompanyId = document.CompanyId, ProductLotId = lot.Id, UnitId = unit, HolderTable = table, HolderId = holder, OwnerId = document.OwnerId };
            db.Add(row);
        }

        row.Quantity += change;
    }

    internal void Settlement(Guid product, Guid unit, decimal difference) =>
        _changes.Add(async ct => db.Add(new ProductBalance
        {
            OwnerId = document.OwnerId, CompanyId = document.CompanyId, ProductSpecificUnitId = await SpecificAsync(product, unit, ct).ConfigureAwait(false), DocumentId = document.Id,
            ExchangeRate = 1, Debit = difference < 0 ? -difference : 0, Credit = difference > 0 ? difference : 0, DebitLcu = difference < 0 ? -difference : 0,
            CreditLcu = difference > 0 ? difference : 0,
        }));

    internal void Stock(IEntityType table, string holderColumn, Guid holder, Guid product, Guid unit, Guid? specific, decimal change) =>
        _changes.Add(async ct =>
        {
            var id = specific ?? await SpecificAsync(product, unit, ct).ConfigureAwait(false);
            var set = (IQueryable<object>)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(table.ClrType).Invoke(db, null)!;
            var row = await set.FirstOrDefaultAsync(r => EF.Property<Guid?>(r, holderColumn) == holder && EF.Property<Guid?>(r, "ProductSpecificUnitId") == id, ct)
                .ConfigureAwait(false);
            if (row is null)
            {
                row = Activator.CreateInstance(table.ClrType)!;
                MovementService.Set(row, nameof(Row.OwnerId), document.OwnerId);
                MovementService.Set(row, "CompanyId", document.CompanyId);
                MovementService.Set(row, holderColumn, holder);
                MovementService.Set(row, "ProductSpecificUnitId", id);
                MovementService.Set(row, "Quantity", 0m);
                db.Add(row);
            }

            // The row keeps its id; the history interceptor keeps the stock as it was before as a disabled copy.
            MovementService.Set(row, "Quantity", ((decimal?)MovementService.Get(row, "Quantity") ?? 0) + change);
            MovementService.Set(row, "DocumentId", document.Id);
            MovementService.Set(row, "DocumentQuantity", change);
        });

    /// <summary>Writes the changes; called inside posting's database transaction, before it saves.</summary>
    public async Task ApplyAsync(CancellationToken ct)
    {
        // Looking for a tracked row compares every tracked row with its first values each time: with thousands of lines that takes minutes. Nothing
        // here reads what that finds (new rows are added themselves), and saving does it once for all.
        var detects = db.ChangeTracker.AutoDetectChangesEnabled;
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        try
        {
            foreach (var change in _changes)
            {
                await change(ct).ConfigureAwait(false);
            }

            if (layers is not null)
            {
                await layers.ApplyAsync(SpecificAsync, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            db.ChangeTracker.AutoDetectChangesEnabled = detects;
        }
    }

    /// <summary>The specific product (product × unit), made on first use.</summary>
    private async Task<Guid> SpecificAsync(Guid product, Guid unit, CancellationToken ct)
    {
        if (_specifics.TryGetValue((product, unit), out var known))
        {
            return known;
        }

        var local = db.ChangeTracker.Entries<InterProductSpecificUnit>().Select(e => e.Entity).FirstOrDefault(s => s.ProductId == product && s.UnitId == unit);
        var existing = local ?? await db.Set<InterProductSpecificUnit>().FirstOrDefaultAsync(s => s.ProductId == product && s.UnitId == unit, ct).ConfigureAwait(false);
        if (existing is null)
        {
            existing = new InterProductSpecificUnit { ProductId = product, UnitId = unit, OwnerId = document.OwnerId };
            db.Add(existing);
        }

        _specifics[(product, unit)] = existing.Id;
        return existing.Id;
    }
}
