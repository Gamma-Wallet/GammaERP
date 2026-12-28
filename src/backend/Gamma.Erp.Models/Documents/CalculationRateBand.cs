using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>One band of a rate: from this amount up to the next band's. bands() reads its value as the percent of that part, step() as the value itself.</summary>
[Table("tbl_calculation_rate_band")]
public sealed class CalculationRateBand : Row
{
    public Guid RateId { get; set; }

    public decimal FromAmount { get; set; }

    public decimal Value { get; set; }
}
