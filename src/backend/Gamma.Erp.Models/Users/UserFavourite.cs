using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Users;

/// <summary>
/// A screen a user pinned to the top of the side menu (the 2026-12-22 redesign): its address in the screens and the name shown. Per user and per
/// company (the row's owner), because the addresses hold the company's own ids. Removing one switches it off.
/// </summary>
[Table("tbl_user_favourite")]
public sealed class UserFavourite : Row
{
    public Guid UserId { get; set; }

    /// <summary>The screen's address, from the first slash: e.g. /documents/{category}?type={type}.</summary>
    public string Route { get; set; } = "";

    /// <summary>The name shown, as the user saw it when pinning.</summary>
    public string Title { get; set; } = "";

    /// <summary>The place in the user's list, smallest first.</summary>
    public int SortOrder { get; set; }
}
