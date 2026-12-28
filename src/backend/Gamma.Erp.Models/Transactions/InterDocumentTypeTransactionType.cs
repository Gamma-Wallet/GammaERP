using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Transactions;

[Table("tbl_inter_document_type_transaction_type")]
public sealed class InterDocumentTypeTransactionType : Row
{
    public Guid? DocumentTypeId { get; set; }

    public Guid? TransactionTypeId { get; set; }

    /// <summary>The amount of a line that goes on the debit of its element's own balance (a journal row on a client, cash desk or staff); empty: none.</summary>
    public Guid? ElementDebitValueElementsId { get; set; }

    /// <summary>The amount that goes on the credit of the element's own balance.</summary>
    public Guid? ElementCreditValueElementsId { get; set; }

    /// <summary>
    /// A foreign-currency revaluation line (Operations › Revalue foreign currency): true when this line type revalues what clients owe (receivables),
    /// false when it revalues what is owed to suppliers (payables); empty: not a revaluation line. A document type with such line types revalues
    /// currency: its lines name the open invoice they revalue, and posting works out each one's exchange difference at the posting day's rate.
    /// </summary>
    public bool? RevaluesReceivables { get; set; }

    /// <summary>
    /// What a line does to the document's total and to its sides' balances: 1 or empty adds (every line of a bill), -1 takes away (a payslip's
    /// deduction), 0 neither (an employer's cost). The amounts stay positive and the scenario posts every line, whatever its sign.
    /// </summary>
    public int? TotalSign { get; set; }
}
