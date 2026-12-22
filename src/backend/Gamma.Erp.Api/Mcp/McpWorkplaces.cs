using System.Security.Claims;
using Gamma.Erp.Models.Users;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Gamma.Erp.Api.Mcp;

/// <summary>
/// Where each user works through Claude: the cost centre chosen with the choose_workplace tool, kept per user and per sign-in
/// (<see cref="UserWorkplace"/>, the 2026-12-22 review: two Claude sign-ins of one user no longer share one place). The screens send it as the
/// X-Gamma-Node header; Claude chooses it once per sign-in. A user with one workplace never has to choose.
/// </summary>
public sealed class McpWorkplaces(ErpDbContext db)
{
    /// <summary>The claim a personal token's sign-in carries: the token's id (<see cref="Auth.TokenSignIn"/>).</summary>
    public const string TokenClaim = "gamma_token";

    /// <summary>Which sign-in the request comes through: the Claude sign-in's authorization (the same while its tokens renew), or the personal token.</summary>
    public static string SignInOf(ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.FindFirstValue(TokenClaim) is { Length: > 0 } token ? $"token:{token}"
            : user.FindFirstValue(Claims.Private.AuthorizationId) is { Length: > 0 } authorization ? $"auth:{authorization}"
            : "user";
    }

    public Task<Guid?> OfAsync(Guid userId, string signIn, CancellationToken ct) =>
        db.Set<UserWorkplace>().AsNoTracking().Where(w => w.Active && w.UserId == userId && w.SignIn == signIn).Select(w => (Guid?)w.CostCenterId).FirstOrDefaultAsync(ct);

    public async Task ChooseAsync(Guid userId, string signIn, Guid node, CancellationToken ct)
    {
        var row = await db.Set<UserWorkplace>().FirstOrDefaultAsync(w => w.Active && w.UserId == userId && w.SignIn == signIn, ct).ConfigureAwait(false);
        if (row is null)
        {
            db.Add(new UserWorkplace { UserId = userId, SignIn = signIn, CostCenterId = node });
        }
        else if (row.CostCenterId != node)
        {
            row.CostCenterId = node;
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}
