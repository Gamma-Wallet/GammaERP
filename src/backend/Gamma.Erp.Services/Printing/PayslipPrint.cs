using System.Globalization;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Payroll;
using Microsoft.EntityFrameworkCore;
using MigraDoc.DocumentObjectModel;
using static Gamma.Erp.Services.Printing.PdfLayout;

namespace Gamma.Erp.Services.Printing;

public sealed partial class PrintService
{
    /// <summary>
    /// The body of a payslip: the month, the employee and the details the company chose to print, what they earned, what is taken away, the net to pay with the
    /// account it goes to, and what the employer pays on top. Which kind of line is which is the document type's configuration (the sign in the total).
    /// </summary>
    private async Task PayslipAsync(Section section, DocumentDto document, Guid employeeId, string language, CultureInfo culture, CancellationToken ct)
    {
        string W(string key) => PayslipWords.Word(language, key);
        var details = await new PayslipDetails(db, visibility).OfAsync(document.Id!.Value, document.Posted, employeeId, ct).ConfigureAwait(false);
        var signs = await LineSigns.ReadAsync(db, document.TypeId, ct).ConfigureAwait(false);
        var month = (document.DocumentDate ?? document.PostingDate)?.ToString("MMMM yyyy", culture) ?? "";
        var facts = new List<(string Label, string Value)>
        {
            (W("month"), month.Length > 0 ? char.ToUpper(month[0], culture) + month[1..] : ""),
            (W("employee"), (document.FromId == employeeId ? document.FromName : document.ToName) ?? ""),
        };
        // The bank account stands beside the amount that goes to it.
        facts.AddRange(details.Where(d => d.Code != PropertyCodes.Iban).Select(d => (d.Label, d.Value)));
        Facts(section, facts);

        // A line keeps its unit's name in English; the payslip is in the company's language, as the rest of it.
        var unitIds = document.Transactions.Where(t => t.UnitId is not null).Select(t => t.UnitId!.Value).Distinct().ToList();
        var units = (await db.Set<Gamma.Erp.Models.Units.Unit>().AsNoTracking().Where(u => unitIds.Contains(u.Id)).ToListAsync(ct).ConfigureAwait(false))
            .ToDictionary(u => u.Id, u => (string?)u.Name.In(language));

        foreach (var total in document.Totals)
        {
            var lines = document.Transactions.Where(t => t.CurrencyId == total.CurrencyId).ToList();
            var currency = lines.FirstOrDefault()?.CurrencyName ?? "";
            List<TransactionDto> Of(int sign) => [.. lines.Where(t => signs.Of(t.TypeId) == sign)];
            Block(section, W("earnings"), Of(1), W("gross"), currency, W, units, culture);
            Block(section, W("deductions"), Of(-1), W("totalDeductions"), currency, W, units, culture);

            var net = section.AddParagraph();
            net.Format.SpaceBefore = Unit.FromPoint(12);
            net.Format.Shading.Color = Colors.WhiteSmoke;
            net.Format.Borders.Distance = Unit.FromPoint(6);
            net.Format.TabStops.AddTabStop(Unit.FromCentimeter(17.6), TabAlignment.Right);
            net.Format.Font.Size = 12;
            net.Format.Font.Bold = true;
            net.AddText(W("netToPay"));
            net.AddTab();
            net.AddText($"{Amount(total.ValueVat, culture)} {currency}".TrimEnd());
            if (details.FirstOrDefault(d => d.Code == PropertyCodes.Iban) is { } account)
            {
                var paid = section.AddParagraph($"{W("paidTo")}: {account.Value}");
                paid.Format.SpaceBefore = Unit.FromPoint(8);
            }

            Block(section, W("employerCosts"), Of(0), W("totalEmployerCosts"), currency, W, units, culture);
        }
    }

    /// <summary>Labels and values in two columns, without borders.</summary>
    private static void Facts(Section section, IEnumerable<(string Label, string Value)> facts)
    {
        var table = section.AddTable();
        table.Format.SpaceAfter = Unit.FromPoint(2);
        table.AddColumn(Unit.FromCentimeter(6));
        table.AddColumn(Unit.FromCentimeter(12));
        foreach (var (label, value) in facts)
        {
            var row = table.AddRow();
            row.Cells[0].AddParagraph(label).Format.Font.Color = Colors.DimGray;
            row.Cells[1].AddParagraph(value).Format.Font.Bold = true;
        }
    }

    /// <summary>One kind of line with its total; nothing when the payslip has none.</summary>
    private static void Block(Section section, string heading, List<TransactionDto> lines, string total, string currency, Func<string, string> word,
        Dictionary<Guid, string?> units, CultureInfo culture)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var title = section.AddParagraph(heading);
        title.Format.Font.Size = 11;
        title.Format.Font.Bold = true;
        title.Format.SpaceBefore = Unit.FromPoint(14);
        title.Format.SpaceAfter = Unit.FromPoint(4);
        title.Format.KeepWithNext = true;
        var rows = lines.Select(t => ((IReadOnlyList<string>)[t.ElementName ?? "", Number(t.Quantity, culture), (t.UnitId is { } unit ? units.GetValueOrDefault(unit) : null) ?? t.UnitName ?? "", Amount(t.Price, culture), Amount(t.ValueVat, culture)], false)).ToList();
        rows.Add(([total, "", "", "", Amount(lines.Sum(t => t.ValueVat ?? 0), culture)], true));
        Table(section, [(word("description"), 7.6, false), (word("quantity"), 2.2, true), (word("unit"), 2.4, false), (word("rate"), 2.6, true),
            ($"{word("amount")} {currency}".TrimEnd(), 3.2, true)], rows);
    }
}
