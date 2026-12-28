using Gamma.Erp.Models.Currencies;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Services.Calculations;
using Gamma.Erp.Services.Payroll;
using Gamma.Erp.Services.Stock;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Documents;

/// <summary>The lines a document type's formulas work out: made on a draft when a person asks, and worked out again when it is posted.</summary>
public sealed partial class DocumentService
{
    /// <summary>
    /// Works out the draft's calculated lines from the typed ones, with the formulas and rates in force on its day, and saves it. The lines worked out before are
    /// made again; a line somebody typed stays, and its item is not worked out.
    /// </summary>
    public async Task<DocumentDto> CalculateAsync(Guid id, CancellationToken ct)
    {
        var document = await DocumentAsync(id, ct).ConfigureAwait(false) ?? throw ValidationException.For("id", "The document does not exist.");
        if (document.Posted)
        {
            throw ValidationException.For("id", $"{ErrorCodes.NotAllowedError}: a posted document is final.");
        }

        var typed = document.Transactions.Where(t => t.Calculation is null).ToList();
        var calculator = await CalculatorAsync(document.TypeId, document.FromId, document.ToId, document.DocumentDate ?? document.PostingDate, ct).ConfigureAwait(false);
        if (calculator.Rules.Count == 0)
        {
            throw ValidationException.For("calculation", $"{ErrorCodes.NotConfiguredError}: this document type has no formulas in force on this day.");
        }

        await CheckOwnCurrencyAsync(typed.Select(t => t.CurrencyId), ct).ConfigureAwait(false);
        var worked = calculator.Run(Typed(typed.Select(t => (t.ElementId, t.ValueVat))));
        var language = await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false);
        var units = new ProductUnitService(db, request, visibility);
        var lines = new List<TransactionDto>(typed);
        foreach (var line in worked)
        {
            var offered = await units.OfferedAsync(line.Item.Id, ct).ConfigureAwait(false);
            lines.Add(new TransactionDto
            {
                TypeId = line.Kind.Id, ElementId = line.Item.Id, ElementName = line.Item.Name.In(language), UnitId = offered.Count > 0 ? offered[0] : null,
                Quantity = 1, Price = line.Amount, CurrencyId = typed.FirstOrDefault()?.CurrencyId, Calculation = line.Text,
            });
        }

        return await SaveAsync(document with { Transactions = lines }, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A document with calculated lines is posted only while they are what the formulas give now: a quantity, a rate or a formula changed since refuses it. A
    /// document whose lines were all typed is not looked at.
    /// </summary>
    private async Task CheckCalculatedAsync(Document document, IReadOnlyList<Transaction> lines, CancellationToken ct)
    {
        if (document.ReversedDocumentId is not null || lines.All(l => l.Calculation is null))
        {
            return;
        }

        await CheckOwnCurrencyAsync(lines.Select(t => t.CurrencyId), ct).ConfigureAwait(false);
        var calculator = await CalculatorAsync(document.TypeId, document.FromId, document.ToId, document.DocumentDate ?? document.PostingDate, ct).ConfigureAwait(false);
        var worked = calculator.Run(Typed(lines.Where(l => l.Calculation is null).Select(l => (l.ElementId, l.ValueVat)))).ToDictionary(w => w.Item.Id);
        var calculated = lines.Where(l => l.Calculation is not null).ToList();
        if (calculated.Count != worked.Count || calculated.Any(l => l.ElementId is not { } item || !worked.TryGetValue(item, out var w) || w.Amount != l.ValueVat || w.Kind.Id != l.TypeId))
        {
            throw ValidationException.For("calculation", "The amounts changed since they were calculated: press Calculate again, then post.");
        }

        foreach (var line in calculated)
        {
            line.Calculation = worked[line.ElementId!.Value].Text;
        }
    }

    private async Task<Calculator> CalculatorAsync(Guid typeId, Guid? fromId, Guid? toId, DateOnly? day, CancellationToken ct) =>
        await Calculator.ReadAsync(db, visibility, typeId, await new PayslipDetails(db, visibility).EmployeeAsync(typeId, fromId, toId, ct).ConfigureAwait(false),
            day ?? DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), ct).ConfigureAwait(false);

    private static List<TypedAmount> Typed(IEnumerable<(Guid? Item, decimal? Amount)> lines) => [.. lines.Where(l => l.Item is not null).Select(l => new TypedAmount(l.Item!.Value, l.Amount ?? 0))];

    /// <summary>The rates and the bands are amounts in the company's own currency.</summary>
    private async Task CheckOwnCurrencyAsync(IEnumerable<Guid?> currencies, CancellationToken ct)
    {
        var used = currencies.OfType<Guid>().Distinct().ToList();
        if (used.Count > 0 && await db.Set<Currency>().AsNoTracking().AnyAsync(c => used.Contains(c.Id) && !c.IsBase, ct).ConfigureAwait(false))
        {
            throw ValidationException.For("calculation", "The formulas work in the company's own currency only: change the document's currency, or type the amounts.");
        }
    }
}
