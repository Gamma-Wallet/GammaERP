using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>A closed period of the company that owns the row: nothing posts on a day up to this one, reversals included (on its chart only, when it names one).</summary>
[Table("tbl_posting_lock")]
public sealed class PostingLock : Row
{
    /// <summary>The last closed day.</summary>
    public DateOnly LockedUntil { get; set; }

    /// <summary>The chart it closes (e.g. the group's chart), leaving the others open; empty closes every chart.</summary>
    public Guid? ChartCategoryId { get; set; }
}
