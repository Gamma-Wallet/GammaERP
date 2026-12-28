namespace Gamma.Erp.Models.Partners.Dto;

/// <summary>
/// A client's or supplier's account in a period, in the company's currency: their bills with what covers each, their payments with what each covers, the
/// rest, and how the closing balance comes together. Client and supplier in one: the closing balance is the opening one plus the parts' debit less credit.
/// </summary>
public sealed record PartnerAccountDto(Guid PartnerId, string? Code, string? Name, DateOnly From, DateOnly To, decimal Opening, decimal Closing,
    IReadOnlyList<PartnerAccountPartDto> Parts, IReadOnlyList<PartnerOldRowDto> Old, PartnerMatchingDto Matching);

/// <summary>A part of the account: <c>client</c> (sales bills, money received), <c>supplier</c> (purchase bills, money paid) or <c>other</c> (openings, journals, the rest).</summary>
public sealed record PartnerAccountPartDto(string Part, decimal Debit, decimal Credit, IReadOnlyList<PartnerAccountRowDto> Rows);

/// <summary>
/// A posted document of the account. <c>Kind</c>: bill, payment, reversal or other. <c>Status</c>, on the last day of the period: a bill is paid, open, overdue or
/// reversed; a payment is matched, partlyMatched, withoutInvoice or reversed; null for a document nothing is matched to. <c>Before</c>: posted before the
/// period and still open or unmatched, shown for the matching and in no total of the period.
/// </summary>
public sealed record PartnerAccountRowDto(Guid DocumentId, string? Code, string Kind, string? Type, DateOnly? Date, string? TheirNumber, DateOnly? DueDate, decimal Debit, decimal Credit,
    decimal? Paid, decimal? Open, string? Status, int DaysOverdue, bool Before, IReadOnlyList<PartnerMatchDto> Matches);

/// <summary>The other end of a match: the payment covering a bill, or the bill a payment covers.</summary>
public sealed record PartnerMatchDto(Guid DocumentId, string? Code, DateOnly? Date, decimal Amount);

/// <summary>
/// A bill or payment brought in from the system used before: to read only, in no total, its amount already in the opening balance. A reversal is below zero.
/// <c>Kind</c>: bill, payment or reversal. What covers it is what was matched there: <c>Status</c> is paid, open or reversed for a bill, matched, partlyMatched or
/// withoutInvoice for a payment; none (and no covered and open amounts) in a company that brought in no payments, where nothing says what was paid.
/// </summary>
public sealed record PartnerOldRowDto(Guid DocumentId, string? Code, string Part, string Kind, string? Type, DateOnly? Date, string? TheirNumber, DateOnly? DueDate, decimal Amount,
    decimal? Paid, decimal? Open, string? Status, IReadOnlyList<PartnerMatchDto> Matches);

/// <summary>
/// How the closing balance comes together: bills open to receive, less bills open to pay, less money received without an invoice, plus money paid without one,
/// plus everything nothing is matched to. <c>Difference</c>: what these leave unexplained.
/// </summary>
public sealed record PartnerMatchingDto(decimal OpenToReceive, decimal OpenToPay, decimal ReceivedWithoutInvoice, decimal PaidWithoutInvoice, decimal Other, decimal Difference, decimal Closing);
