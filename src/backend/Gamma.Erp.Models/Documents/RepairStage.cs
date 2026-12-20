using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>A stage of the repair board: configuration.</summary>
[Table("tbl_repair_stage")]
public sealed class RepairStage : Row
{
    public TranslatedText Name { get; set; } = new();

    public decimal SortOrder { get; set; }

    /// <summary>The job is over: collected or refused.</summary>
    public bool IsFinal { get; set; }

    /// <summary>
    /// When a card moves to this stage by itself (data, not code): Offer = its offer is made, Accepted / Refused = the client's decision is
    /// recorded, Bill = its invoice is made. Empty: the card comes here only when a person moves it.
    /// </summary>
    public string? ReachedOn { get; set; }
}
