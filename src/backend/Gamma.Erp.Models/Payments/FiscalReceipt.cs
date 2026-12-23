using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Payments;

/// <summary>
/// One fiscal operation with the tax authority: a declared bill (plan 4.3c), and for EasyPos (Fiskalizimi, Albania) also a cancellation or correction, a cash
/// report (opening cash, deposit, withdrawal) or an imported supplier invoice. Confirmed holds the authority's answer (MARK / FIC / CSV / ATCUD, the EIC of an
/// e-invoice) and the fiscal QR text; Refused or Declared (no answer) show Send again. Nothing retries by itself.
/// </summary>
[Table("tbl_fiscal_receipt")]
public sealed class FiscalReceipt : Row
{
    /// <summary>The bill (or the reversal, the money document, the imported purchase draft); empty for an opening cash report.</summary>
    public Guid? DocumentId { get; set; }

    /// <summary>The connection it went through; empty on a bill brought in from the system used before, which keeps the codes it was given there.</summary>
    public Guid? FiscalProviderId { get; set; }

    /// <summary>The series the number comes from; empty for EasyPos, whose device numbers the bills.</summary>
    public Guid? FiscalSeriesId { get; set; }

    /// <summary>Invoice, Cancellation, Correction, OpeningCash, Deposit, Withdraw or SupplierInvoice.</summary>
    public string Operation { get; set; } = "Invoice";

    /// <summary>EasyPos: the key sent with the operation, kept before the first call; sending it again never makes a second fiscal document.</summary>
    public string? DocId { get; set; }

    /// <summary>The number in the series, given when the authority confirms.</summary>
    public int? Number { get; set; }

    /// <summary>The authority's own number of the bill (EasyPos invoiceNumber, e.g. 12/2026).</summary>
    public string? InvoiceNumber { get; set; }

    /// <summary>The record's hash or the country's own key of it (IIC, huella, UID).</summary>
    public string? Hash { get; set; }

    /// <summary>Declared (sent, no answer yet), Confirmed, Refused, Cancelled or Corrected.</summary>
    public string Status { get; set; } = "Declared";

    /// <summary>The authority's code for it (MARK, FIC, CSV, ATCUD; FCDC of a cash report).</summary>
    public string? AuthorityCode { get; set; }

    /// <summary>Albania: the e-invoice's EIC (an e-invoice is complete only with it).</summary>
    public string? Eic { get; set; }

    /// <summary>The text of the fiscal QR code printed on the bill.</summary>
    public string? QrText { get; set; }

    /// <summary>The cash reported (opening cash, deposit, withdrawal).</summary>
    public decimal? Amount { get; set; }

    /// <summary>The shift whose opening cash was reported.</summary>
    public Guid? PosShiftId { get; set; }

    /// <summary>The cancellation or correction that cancelled this bill.</summary>
    public Guid? CancelledByReceiptId { get; set; }

    /// <summary>EasyPos: the exact request body, so Send again resends the same operation.</summary>
    public JsonNode? RequestBody { get; set; }

    /// <summary>The authority's whole answer, as given.</summary>
    public JsonNode? Answer { get; set; }

    /// <summary>The bank statement line the Paid press matched (the payment's confirmation).</summary>
    public Guid? BankStatementLineId { get; set; }

    /// <summary>How it was paid (its authority code comes from the provider's codes), and the bank's or card's proof of it.</summary>
    public Guid? PaymentMethodId { get; set; }

    public string? PaymentReference { get; set; }

    public string? Errors { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset? DeclaredOn { get; set; }

    public DateTimeOffset? ConfirmedOn { get; set; }
}
