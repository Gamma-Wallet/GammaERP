using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>
/// A rate the formulas use, from a day on (the founder, 2026-12-28): one value (10, a ceiling, a minimum), or bands (income tax). The latest row of a code on or
/// before a day is in force on it. A percent is kept as people say it: 10, and the formula writes rate(CODE)%.
/// </summary>
[Table("tbl_calculation_rate")]
public sealed class CalculationRate : Row
{
    /// <summary>What the formulas call it.</summary>
    public string Code { get; set; } = string.Empty;

    public TranslatedText? Name { get; set; }

    /// <summary>The first day it is in force.</summary>
    public DateOnly ValidFrom { get; set; }

    /// <summary>The value; empty when it has bands.</summary>
    public decimal? Value { get; set; }
}
