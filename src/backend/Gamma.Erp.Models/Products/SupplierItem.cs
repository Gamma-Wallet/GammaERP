using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Products;

/// <summary>
/// A supplier's item as the company buys it (the founder, 2026-12-19, supplier invoice import): the supplier's own code and name, paired once by a person
/// with the line the company books it as (a product, or an expense line without stock). The next invoice of that supplier finds the line by itself.
/// </summary>
[Table("tbl_supplier_item")]
public sealed class SupplierItem : Row
{
    /// <summary>The company the row belongs to.</summary>
    public Guid CompanyId { get; set; }

    /// <summary>The supplier.</summary>
    public Guid PartnerId { get; set; }

    /// <summary>The supplier's code of the item, as on its invoices; empty when it gives none (then the name pairs).</summary>
    public string? SupplierCode { get; set; }

    /// <summary>The supplier's name of the item, as on its invoices.</summary>
    public string SupplierName { get; set; } = string.Empty;

    /// <summary>The line type and its scope the item is booked with.</summary>
    public Guid TransactionTypeId { get; set; }

    public Guid? TypeConfId { get; set; }

    /// <summary>What the line books: the product, or the expense element.</summary>
    public Guid ElementId { get; set; }

    public Guid? ElementTypeId { get; set; }

    /// <summary>The company's unit the supplier's quantity is in.</summary>
    public Guid? UnitId { get; set; }
}
