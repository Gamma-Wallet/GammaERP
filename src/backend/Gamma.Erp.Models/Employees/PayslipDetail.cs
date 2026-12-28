using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Employees;

/// <summary>
/// One of the employee's details on a payslip (social insurance number, IBAN…) as it was when the payslip was posted (the founder, 2026-12-28): a change of the
/// employee later never changes a payslip already given.
/// </summary>
[Table("tbl_payslip_detail")]
public sealed class PayslipDetail : Row
{
    /// <summary>The company the row belongs to.</summary>
    public Guid CompanyId { get; set; }

    /// <summary>The payslip, or its reversal.</summary>
    public Guid DocumentId { get; set; }

    public Guid EmployeeId { get; set; }

    /// <summary>The property's code, if it has one.</summary>
    public string? Code { get; set; }

    /// <summary>The property's name in the company's language, as printed.</summary>
    public string Label { get; set; } = "";

    /// <summary>Its value as printed.</summary>
    public string Value { get; set; } = "";

    public double SortOrder { get; set; }
}
