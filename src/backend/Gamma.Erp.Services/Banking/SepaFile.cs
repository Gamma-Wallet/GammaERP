using System.Globalization;
using System.Text;
using System.Xml;

namespace Gamma.Erp.Services.Banking;

/// <summary>One credit transfer: its end-to-end id, the amount in euro, the creditor's name, IBAN and BIC (if known), and the remittance text.</summary>
public sealed record SepaTransfer(string EndToEndId, decimal Amount, string Creditor, string Iban, string? Bic, string Remittance);

/// <summary>The transfers of one payment: from one bank account, on one day.</summary>
public sealed record SepaBatch(string Id, DateOnly Date, string Debtor, string DebtorIban, string? DebtorBic, IReadOnlyList<SepaTransfer> Transfers);

/// <summary>
/// Writes a SEPA credit transfer initiation, ISO 20022 pain.001.001.09 as the EPC's implementation guidelines read it: one payment information block per
/// payment (its bank account and execution day), service level SEPA, charges shared (SLEV), unstructured remittance. Texts keep to the SEPA Latin
/// character set and their lengths (names 70, remittance 140, ids 35).
/// </summary>
public static class SepaFile
{
    /// <summary>The only currency of a SEPA credit transfer.</summary>
    public const string Euro = "EUR";

    private const string Ns = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.09";

    /// <summary>The file; a day already gone is asked for today, as banks refuse an execution day in the past.</summary>
    public static string Write(string messageId, DateTimeOffset created, string initiator, IReadOnlyList<SepaBatch> batches, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(batches);
        var all = batches.SelectMany(b => b.Transfers).ToList();
        var output = new StringBuilder();
        var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), OmitXmlDeclaration = false };
        using (var x = XmlWriter.Create(new StringWriterUtf8(output), settings))
        {
            x.WriteStartDocument();
            x.WriteStartElement("Document", Ns);
            x.WriteStartElement("CstmrCdtTrfInitn");
            x.WriteStartElement("GrpHdr");
            x.WriteElementString("MsgId", Id(messageId));
            x.WriteElementString("CreDtTm", created.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
            x.WriteElementString("NbOfTxs", all.Count.ToString(CultureInfo.InvariantCulture));
            x.WriteElementString("CtrlSum", Amount(all.Sum(t => t.Amount)));
            x.WriteStartElement("InitgPty");
            x.WriteElementString("Nm", Text(initiator, 70));
            x.WriteEndElement();
            x.WriteEndElement();
            foreach (var batch in batches)
            {
                x.WriteStartElement("PmtInf");
                x.WriteElementString("PmtInfId", Id(batch.Id));
                x.WriteElementString("PmtMtd", "TRF");
                x.WriteElementString("NbOfTxs", batch.Transfers.Count.ToString(CultureInfo.InvariantCulture));
                x.WriteElementString("CtrlSum", Amount(batch.Transfers.Sum(t => t.Amount)));
                x.WriteStartElement("PmtTpInf");
                x.WriteStartElement("SvcLvl");
                x.WriteElementString("Cd", "SEPA");
                x.WriteEndElement();
                x.WriteEndElement();
                x.WriteStartElement("ReqdExctnDt");
                x.WriteElementString("Dt", (batch.Date < today ? today : batch.Date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                x.WriteEndElement();
                x.WriteStartElement("Dbtr");
                x.WriteElementString("Nm", Text(batch.Debtor, 70));
                x.WriteEndElement();
                Account(x, "DbtrAcct", batch.DebtorIban);
                Agent(x, "DbtrAgt", batch.DebtorBic, required: true);
                x.WriteElementString("ChrgBr", "SLEV");
                foreach (var transfer in batch.Transfers)
                {
                    x.WriteStartElement("CdtTrfTxInf");
                    x.WriteStartElement("PmtId");
                    x.WriteElementString("EndToEndId", Id(transfer.EndToEndId));
                    x.WriteEndElement();
                    x.WriteStartElement("Amt");
                    x.WriteStartElement("InstdAmt");
                    x.WriteAttributeString("Ccy", Euro);
                    x.WriteString(Amount(transfer.Amount));
                    x.WriteEndElement();
                    x.WriteEndElement();
                    Agent(x, "CdtrAgt", transfer.Bic, required: false);
                    x.WriteStartElement("Cdtr");
                    x.WriteElementString("Nm", Text(transfer.Creditor, 70));
                    x.WriteEndElement();
                    Account(x, "CdtrAcct", transfer.Iban);
                    x.WriteStartElement("RmtInf");
                    x.WriteElementString("Ustrd", Text(transfer.Remittance, 140));
                    x.WriteEndElement();
                    x.WriteEndElement();
                }

                x.WriteEndElement();
            }

            x.WriteEndElement();
            x.WriteEndElement();
            x.WriteEndDocument();
        }

        return output.ToString();
    }

    private static void Account(XmlWriter x, string name, string iban)
    {
        x.WriteStartElement(name);
        x.WriteStartElement("Id");
        x.WriteElementString("IBAN", iban);
        x.WriteEndElement();
        x.WriteEndElement();
    }

    /// <summary>A bank by its BIC; the debtor's bank without one is "not provided", as the guidelines allow within the SEPA area.</summary>
    private static void Agent(XmlWriter x, string name, string? bic, bool required)
    {
        if (string.IsNullOrWhiteSpace(bic) && !required)
        {
            return;
        }

        x.WriteStartElement(name);
        x.WriteStartElement("FinInstnId");
        if (string.IsNullOrWhiteSpace(bic))
        {
            x.WriteStartElement("Othr");
            x.WriteElementString("Id", "NOTPROVIDED");
            x.WriteEndElement();
        }
        else
        {
            x.WriteElementString("BICFI", bic);
        }

        x.WriteEndElement();
        x.WriteEndElement();
    }

    private static string Amount(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>An identifier: SEPA characters without spaces, at most 35.</summary>
    private static string Id(string value)
    {
        var text = new string([.. Text(value, 200).Where(c => c != ' ')]).TrimStart('/');
        return text.Length > 35 ? text[..35] : text.Length == 0 ? "NOTPROVIDED" : text;
    }

    /// <summary>A text in the SEPA Latin character set: accents taken off, any other character a space, cut to the length.</summary>
    public static string Text(string? value, int length)
    {
        var plain = new StringBuilder();
        foreach (var c in (value ?? "").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            plain.Append(char.IsAsciiLetterOrDigit(c) || "/-?:().,'+ ".Contains(c, StringComparison.Ordinal) ? c : c switch { 'ß' => 's', 'ø' or 'Ø' => 'o', 'æ' => 'a', 'Æ' => 'A', 'ł' => 'l', 'Ł' => 'L', 'đ' => 'd', 'Đ' => 'D', _ => ' ' });
        }

        var text = string.Join(' ', plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return text.Length > length ? text[..length].TrimEnd() : text;
    }

    /// <summary>A string writer that says UTF-8, so the declaration does too.</summary>
    private sealed class StringWriterUtf8(StringBuilder builder) : StringWriter(builder, CultureInfo.InvariantCulture)
    {
        public override Encoding Encoding => new UTF8Encoding(false);
    }
}
