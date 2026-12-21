using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Gamma.Erp.Models.Documents;

namespace Gamma.Erp.Services.Documents;

/// <summary>What a CAMT.053 file holds: its booked entries and the balances it opens and closes with, in its currency.</summary>
public sealed record CamtRead(IReadOnlyList<BankStatementLine> Lines, string? Currency, decimal? Opening, DateOnly? OpeningDate, decimal? Closing, DateOnly? ClosingDate,
    DateOnly? From, DateOnly? To);

/// <summary>
/// Reads an ISO 20022 bank-to-customer statement (camt.053, any version: elements are found by name, whatever the namespace). Each booked entry (Ntry)
/// becomes a line: its booking date, its amount (money in positive for CRDT, money out negative for DBIT), its text (the remittance information, else the
/// entry's additional information), its reference (the end-to-end id, else the structured creditor reference), the bank's reference of the entry
/// (AcctSvcrRef, so an entry already held is never taken twice) and the other party. The opening balance is the first statement's OPBD (else PRCD), the
/// closing balance the last statement's CLBD. A file that is not readable XML, or an entry without date or amount, refuses the whole file. No DTD is read.
/// </summary>
public static class CamtStatement
{
    public static CamtRead Read(Stream content)
    {
        XDocument xml;
        try
        {
            using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            xml = XDocument.Load(reader);
        }
        catch (XmlException e)
        {
            throw ValidationException.For("file", $"The file is not a CAMT.053 statement: {e.Message}");
        }

        var statements = xml.Descendants().Where(e => e.Name.LocalName == "Stmt").ToList();
        if (statements.Count == 0)
        {
            throw ValidationException.For("file", "The file is not a CAMT.053 statement: it has no statement (Stmt).");
        }

        var lines = new List<BankStatementLine>();
        foreach (var (entry, number) in statements.SelectMany(s => Children(s, "Ntry")).Select((e, i) => (e, i + 1)))
        {
            var status = Child(entry, "Sts");
            var code = Child(status, "Cd")?.Value ?? status?.Value;
            if (code is not null && !code.Trim().Equals("BOOK", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var date = Day(Child(entry, "BookgDt")) ?? Day(Child(entry, "ValDt"))
                ?? throw ValidationException.For("file", $"Entry {number}: it has no booking date.");
            var amount = Amount(Child(entry, "Amt")) ?? throw ValidationException.For("file", $"Entry {number}: the amount can't be read.");
            var debit = Child(entry, "CdtDbtInd")?.Value.Trim() == "DBIT";
            var details = Find(entry, "TxDtls").FirstOrDefault();
            var text = string.Join(" ", Find(details ?? entry, "Ustrd").Select(u => u.Value.Trim()).Where(u => u.Length > 0));
            if (text.Length == 0)
            {
                text = Child(entry, "AddtlNtryInf")?.Value.Trim() ?? Find(details, "AddtlTxInf").FirstOrDefault()?.Value.Trim() ?? string.Empty;
            }

            var endToEnd = Find(details, "EndToEndId").FirstOrDefault()?.Value.Trim();
            var reference = endToEnd is { Length: > 0 } and not "NOTPROVIDED" ? endToEnd : Find(details, "CdtrRefInf").SelectMany(r => Children(r, "Ref")).FirstOrDefault()?.Value.Trim();
            // The other party: who paid money in (the debtor), who was paid money out (the creditor).
            var parties = Find(details, "RltdPties").FirstOrDefault();
            var party = Child(parties, debit ? "Cdtr" : "Dbtr");
            var name = (Child(Child(party, "Pty"), "Nm") ?? Child(party, "Nm"))?.Value.Trim();
            var iban = Find(Child(parties, debit ? "CdtrAcct" : "DbtrAcct"), "IBAN").FirstOrDefault()?.Value.Trim();
            if (amount != 0)
            {
                lines.Add(new BankStatementLine
                {
                    LineDate = date, Amount = debit ? -amount : amount, Text = Cut(text, 500), Reference = Cut(reference, 200),
                    ExternalId = Cut(Child(entry, "AcctSvcrRef")?.Value.Trim() ?? Find(details, "AcctSvcrRef").FirstOrDefault()?.Value.Trim(), 200),
                    CounterpartyName = Cut(name, 200), CounterpartyIban = iban?.Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant(),
                });
            }
        }

        var opening = Balance(statements[0], "OPBD") ?? Balance(statements[0], "PRCD");
        var closing = Balance(statements[^1], "CLBD");
        var period = Child(statements[0], "FrToDt");
        var last = Child(statements[^1], "FrToDt");
        var currency = Child(Child(statements[0], "Acct"), "Ccy")?.Value.Trim()
            ?? (string?)Find(statements[0], "Amt").FirstOrDefault()?.Attribute("Ccy");
        return new CamtRead(lines, currency, opening?.Amount, opening?.Date, closing?.Amount, closing?.Date,
            Day(Child(period, "FrDtTm")) ?? opening?.Date, Day(Child(last, "ToDtTm")) ?? closing?.Date);
    }

    /// <summary>A balance of the type, signed (DBIT below zero), and its day.</summary>
    private static (decimal Amount, DateOnly? Date)? Balance(XElement statement, string type)
    {
        var balance = Children(statement, "Bal").FirstOrDefault(b => Find(Child(b, "Tp"), "Cd").Any(c => c.Value.Trim() == type));
        if (balance is null || Amount(Child(balance, "Amt")) is not { } amount)
        {
            return null;
        }

        return (Child(balance, "CdtDbtInd")?.Value.Trim() == "DBIT" ? -amount : amount, Day(Child(balance, "Dt")));
    }

    private static decimal? Amount(XElement? amount) =>
        amount is not null && decimal.TryParse(amount.Value.Trim(), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>A day from a date element (Dt or DtTm inside it), or from a date-time text.</summary>
    private static DateOnly? Day(XElement? element)
    {
        if (element is null)
        {
            return null;
        }

        var text = (Child(element, "Dt") ?? Child(element, "DtTm") ?? element).Value.Trim();
        return text.Length >= 10 && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;
    }

    private static XElement? Child(XElement? parent, string name) => parent?.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    private static IEnumerable<XElement> Children(XElement parent, string name) => parent.Elements().Where(e => e.Name.LocalName == name);

    private static IEnumerable<XElement> Find(XElement? parent, string name) => parent?.Descendants().Where(e => e.Name.LocalName == name) ?? [];

    private static string? Cut(string? value, int length) => string.IsNullOrWhiteSpace(value) ? null : value.Length > length ? value[..length] : value;
}
