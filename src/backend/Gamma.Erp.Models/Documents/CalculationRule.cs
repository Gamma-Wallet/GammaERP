using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>
/// How a line of a document type is worked out, from a day on: the item, the kind of line and the formula. The latest row on or before the document's day is in
/// force; one for the employee's type goes before one for everyone. An empty formula: no longer worked out from that day.
/// </summary>
[Table("tbl_calculation_rule")]
public sealed class CalculationRule : Row
{
    public Guid DocumentTypeId { get; set; }

    /// <summary>The kind of line it makes.</summary>
    public Guid TransactionTypeId { get; set; }

    /// <summary>The item of the line.</summary>
    public Guid ProductId { get; set; }

    /// <summary>Only for employees of this type; empty: for everyone.</summary>
    public Guid? EmployeeTypeId { get; set; }

    /// <summary>The first day it is in force.</summary>
    public DateOnly ValidFrom { get; set; }

    public string? Formula { get; set; }

    /// <summary>The place of its line on the document. The order of the sums comes from the formulas themselves.</summary>
    public double SortOrder { get; set; }
}
