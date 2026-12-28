using System.Globalization;
using Gamma.Erp.Models.Partners.Dto;
using static Gamma.Erp.Services.Printing.PdfLayout;

namespace Gamma.Erp.Services.Printing;

/// <summary>A line of the printed client and supplier ledger: a heading or total, a document, or the other end of a match under it.</summary>
internal sealed record PartnerAccountLine(string? Part, DateOnly? Date = null, string? Document = null, string? Type = null, string? TheirNumber = null, DateOnly? DueDate = null,
    decimal? Debit = null, decimal? Credit = null, decimal? Paid = null, decimal? Open = null, string? Status = null, bool Heading = false);

/// <summary>The client and supplier ledger as lines, the same for the PDF and the Excel sheet.</summary>
internal static class PartnerAccountLines
{
    public static IEnumerable<PartnerAccountLine> Of(PartnerAccountDto account, string language)
    {
        string W(string key) => Word(language, key);
        PartnerAccountLine Balance(string key, DateOnly day, decimal amount) =>
            new(W(key), day, null, W(key), null, null, amount > 0 ? amount : null, amount < 0 ? -amount : null, Heading: true);

        yield return Balance("openingBalance", account.From, account.Opening);
        foreach (var part in account.Parts.Where(p => p.Rows.Count > 0))
        {
            var name = W(PartWord(part.Part));
            yield return new(name, Type: name, Heading: true);
            foreach (var row in part.Rows)
            {
                var type = row.Before ? $"{row.Type} ({W("beforePeriod")})" : row.Type;
                yield return new(name, row.Date, row.Code, type, row.TheirNumber, row.DueDate, row.Debit == 0 ? null : row.Debit, row.Credit == 0 ? null : row.Credit, row.Paid, row.Open,
                    row.Status is null ? null : string.Format(CultureInfo.InvariantCulture, W($"st_{row.Status}"), row.DaysOverdue));
                foreach (var match in row.Matches)
                {
                    yield return new(name, match.Date, null, $"    {W(row.Kind == "bill" ? "coveredBy" : "coversBill")} {match.Code ?? "…"}", Paid: match.Amount);
                }
            }

            yield return new(name, Type: W("subtotal"), Debit: part.Debit, Credit: part.Credit, Heading: true);
        }

        yield return Balance("closingBalance", account.To, account.Closing);

        var made = W("matching");
        yield return new(made, Type: made, Heading: true);
        foreach (var (key, amount) in new[] { ("toReceive", account.Matching.OpenToReceive), ("toPay", -account.Matching.OpenToPay), ("receivedAlone", -account.Matching.ReceivedWithoutInvoice),
            ("paidAlone", account.Matching.PaidWithoutInvoice), ("otherMoves", account.Matching.Other), ("difference", account.Matching.Difference) })
        {
            if (amount != 0)
            {
                yield return new(made, Type: W(key), Debit: amount > 0 ? amount : null, Credit: amount < 0 ? -amount : null);
            }
        }

        yield return Balance("closingBalance", account.To, account.Closing);
        if (account.Old.Count > 0)
        {
            var old = W("oldBills");
            yield return new(old, Type: old, Heading: true);
            foreach (var row in account.Old)
            {
                // As in the parts above: a bill to the client and money paid are debit.
                var debit = row.Part == "client" != (row.Kind == "payment");
                yield return new(old, row.Date, row.Code, row.Type, row.TheirNumber, row.DueDate, debit ? row.Amount : null, debit ? null : row.Amount, row.Paid, row.Open,
                    row.Status is null ? null : W($"st_{row.Status}"));
                foreach (var match in row.Matches)
                {
                    yield return new(old, match.Date, null, $"    {W(row.Kind == "payment" ? "coversBill" : "coveredBy")} {match.Code ?? "…"}", Paid: match.Amount);
                }
            }
        }
    }

    private static string PartWord(string part) => part switch { "client" => "asClient", "supplier" => "asSupplier", _ => "otherMoves" };
}
