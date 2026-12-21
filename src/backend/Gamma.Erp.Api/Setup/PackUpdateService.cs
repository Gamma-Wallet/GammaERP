using Gamma.Erp.Models.Base;
using Gamma.Erp.Persistence;
using Gamma.Erp.Seed;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Fiscalisation;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// Pack updates for the company chosen: the updates of its country's pack, what one would do, and applying it. Administrators only; applying is a
/// person's act (nothing runs by itself). See <see cref="PackUpdates"/>.
/// </summary>
public sealed class PackUpdateService(ErpDbContext db, RequestContext request, Visibility visibility)
{
    /// <summary>The updates of the company's pack, oldest first, and when each was applied.</summary>
    public async Task<IReadOnlyList<PackUpdateInfo>> ListAsync(CancellationToken ct)
    {
        var (company, country, _) = await ContextAsync(ct).ConfigureAwait(false);
        return await PackUpdates.ListAsync(db, country, company, ct).ConfigureAwait(false);
    }

    /// <summary>What applying an update would do, row by row; nothing changes.</summary>
    public async Task<PackUpdatePlan> PlanAsync(string name, CancellationToken ct)
    {
        var (company, country, nodes) = await ContextAsync(ct).ConfigureAwait(false);
        return await Guard(() => PackUpdates.PlanAsync(db, country, name, request.TenantId, company, nodes, ct)).ConfigureAwait(false);
    }

    /// <summary>Applies an update to the company, all or nothing, and records it.</summary>
    public async Task<PackUpdatePlan> ApplyAsync(string name, CancellationToken ct)
    {
        var (company, country, nodes) = await ContextAsync(ct).ConfigureAwait(false);
        return await Guard(() => PackUpdates.ApplyAsync(db, country, name, request.TenantId, company, nodes, ct)).ConfigureAwait(false);
    }

    private async Task<(Guid Company, string Country, IReadOnlyCollection<Guid> Nodes)> ContextAsync(CancellationToken ct)
    {
        if (!request.IsAdministrator)
        {
            throw ValidationException.For("user", $"{ErrorCodes.NotAllowedError}: only an administrator does this.");
        }

        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Choose a company first.");
        var country = await CompanyFacts.PropertyAsync(db, company, PropertyCodes.Country, ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(country) || !StarterPacks.Countries.Contains(country.Trim().ToUpperInvariant()))
        {
            throw ValidationException.For("country", $"{ErrorCodes.NotConfiguredError}: the company's country has no pack: set the company's Country.");
        }

        var nodes = await visibility.ConfigurationNodesAsync(ct).ConfigureAwait(false);
        return (company, country.Trim().ToUpperInvariant(), nodes);
    }

    private static async Task<PackUpdatePlan> Guard(Func<Task<PackUpdatePlan>> work)
    {
        try
        {
            return await work().ConfigureAwait(false);
        }
        catch (ArgumentException e)
        {
            throw ValidationException.For("name", e.Message);
        }
        catch (InvalidOperationException e)
        {
            throw ValidationException.For("name", $"{ErrorCodes.NotAllowedError}: {e.Message}");
        }
    }
}
