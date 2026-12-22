using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Users;

/// <summary>
/// Where a user works through one sign-in to Claude (the founder, 2026-12-22): the cost centre chosen with choose_workplace, per user and per
/// sign-in (a Claude sign-in, or a personal token), so Claude Code, Claude on the phone and a script keep their own places, and the choice
/// survives restarts and updates. The screens send their place with every request and keep none here.
/// </summary>
[Table("tbl_user_workplace")]
public sealed class UserWorkplace : Row
{
    public Guid UserId { get; set; }

    /// <summary>Which sign-in: "auth:" and the sign-in's authorization id, "token:" and the personal token's id, or "user" when neither is known.</summary>
    public string SignIn { get; set; } = "";

    public Guid CostCenterId { get; set; }
}
