using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Platform;

/// <summary>
/// What the home page offers, per company: the panels of operations, their buttons, and the figures of the "To do today" strip. A row with nothing to
/// open is a panel; the rows under it (<see cref="Row.IdSup"/>) are its buttons, in their order. A button opens a screen of the menu, or an empty document
/// of a type. A row with a <see cref="Count"/> is a to-do figure. Who sees a button is never set here: it follows the menu and the document types the
/// user was given.
/// </summary>
[Table("tbl_home_tile")]
public sealed class HomeTile : Row
{
    public string? Code { get; set; }

    /// <summary>What the button says; empty, the name of the screen or document type it opens.</summary>
    public TranslatedText? Name { get; set; }

    /// <summary>The menu item it opens.</summary>
    public Guid? MenuId { get; set; }

    /// <summary>With no menu item: the type of the new document it opens. With one: the type the company must work with for the button to show.</summary>
    public Guid? DocumentTypeId { get; set; }

    /// <summary>The category a new document is written in, when its type has several; the documents a report opens on.</summary>
    public Guid? DocumentCategoryId { get; set; }

    /// <summary>The clients or suppliers a register opens on.</summary>
    public Guid? PartnerCategoryId { get; set; }

    /// <summary>What the screen opens filtered on, as its address holds it, e.g. "posted=true".</summary>
    public string? Query { get; set; }

    /// <summary>For a to-do figure: what is counted.</summary>
    public string? Count { get; set; }

    /// <summary>The icon; empty, the menu item's.</summary>
    public string? Icon { get; set; }

    public double SortOrder { get; set; }
}
