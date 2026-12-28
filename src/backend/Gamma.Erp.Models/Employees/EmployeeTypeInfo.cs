using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Employees;

/// <summary>A property of a employee type.</summary>
[Table("tbl_employee_type_info")]
public sealed class EmployeeTypeInfo : TypeInfo
{
    /// <summary>Printed on the employee's payslips (the founder, 2026-12-28), e.g. the social insurance number; each company chooses.</summary>
    public bool ShownOnPayslip { get; set; }

    /// <summary>The kinds a payslip can print: a picture, a point on a map and a link to another row are not a line of text.</summary>
    public static bool Prints(PropertyKind kind) => kind is not (PropertyKind.Photo or PropertyKind.Location or PropertyKind.Lookup);
}
