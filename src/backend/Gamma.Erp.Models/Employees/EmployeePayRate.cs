using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Employees;

/// <summary>
/// What an employee is paid for one unit of a pay item from a day on (the founder, 2026-12-28): 40 for a day shift, 1000 for a month. The latest row on or
/// before a day is in force on it. The pay settings grid (every employee) and the contract view (one employee) are two views of these rows.
/// </summary>
[Table("tbl_employee_pay_rate")]
public sealed class EmployeePayRate : Row
{
    /// <summary>The company the row belongs to.</summary>
    public Guid CompanyId { get; set; }

    public Guid EmployeeId { get; set; }

    /// <summary>The pay item.</summary>
    public Guid ProductId { get; set; }

    /// <summary>The unit the rate is for: a shift, an hour, a month.</summary>
    public Guid UnitId { get; set; }

    /// <summary>The rate for one unit, in the company's own currency; empty: the item is no longer paid from this day on.</summary>
    public decimal? Rate { get; set; }

    /// <summary>The first day the rate is in force.</summary>
    public DateOnly ValidFrom { get; set; }
}
