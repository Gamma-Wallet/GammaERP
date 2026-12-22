using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Users;

/// <summary>
/// A list's filters, sort, columns and grouping saved under a name (the 2026-12-22 redesign): the list's address and the query that rebuilds it.
/// Per user and per company (the row's owner), because the queries hold the company's own ids. A shared view is offered to every user of the
/// company on the same list; only its author changes or removes it. Removing one switches it off.
/// </summary>
[Table("tbl_user_view")]
public sealed class UserView : Row
{
    public Guid UserId { get; set; }

    /// <summary>The list's address without its query, from the first slash: e.g. /documents/{category}.</summary>
    public string List { get; set; } = "";

    /// <summary>The name shown.</summary>
    public string Name { get; set; } = "";

    /// <summary>The query that rebuilds the list, without the leading question mark: e.g. posted=false&amp;sort=total.</summary>
    public string Query { get; set; } = "";

    /// <summary>Offered to every user of the company on this list.</summary>
    public bool Shared { get; set; }
}
