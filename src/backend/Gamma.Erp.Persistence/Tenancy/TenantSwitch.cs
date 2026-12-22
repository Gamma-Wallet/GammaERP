using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Persistence.Tenancy;

/// <summary>
/// A request that came without sign-in (a bank's or a card company's message, a payer opening a payment link) finds the company it
/// belongs to by the secret it carries. From that moment it works inside that company: the next connection switches to the tenant
/// role, so row-level security holds as it does for a signed-in user, and every row it adds carries that company.
/// </summary>
public static class TenantSwitch
{
    public static void Enter(this TenantContext tenant, DbContext db, Guid tenantId)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        ArgumentNullException.ThrowIfNull(db);
        if (tenantId == Guid.Empty)
        {
            throw new InvalidOperationException("A row with no company cannot choose where the request works.");
        }

        if (tenant.TenantId == tenantId)
        {
            return;
        }

        if (db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("The company of a request is chosen before its transaction starts.");
        }

        // The tenant role is taken when a connection opens: one EF holds open now is closed, so the next command reopens it inside the company.
        db.Database.CloseConnection();
        tenant.Set(tenantId, tenant.UserId);
    }
}
