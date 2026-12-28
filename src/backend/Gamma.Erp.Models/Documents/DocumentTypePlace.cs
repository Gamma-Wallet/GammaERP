using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Documents;

/// <summary>
/// A cost centre a document type may name on its from or its to side, with everything under it in the cost centre tree (the founder, 2026-12-28). A side
/// with no rows takes what its scope says (<see cref="DocumentTypeConfFrom"/>, <see cref="DocumentTypeConfTo"/>), as before.
/// </summary>
[Table("tbl_document_type_place")]
public sealed class DocumentTypePlace : Row
{
    public Guid? DocumentTypeId { get; set; }

    /// <summary>The side: false the from side, true the to side.</summary>
    public bool IsTo { get; set; }

    public Guid? CostCenterId { get; set; }
}
