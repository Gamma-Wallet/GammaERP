using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Persistence;
using Gamma.Erp.Seed;
using Gamma.Erp.Services.Fiscalisation;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Api.Setup;

/// <summary>
/// Pack updates from the server, for whoever runs the installation: <c>pack-update --company CODE</c> lists the updates of the company's pack and
/// what each would do; <c>--update NAME</c> shows one; <c>--apply</c> applies the one named, or every one not applied yet, oldest first. The same as
/// Configuration › Updates (see <see cref="PackUpdates"/>); nothing runs unless asked. Exit codes: 0 done, 1 refused, 2 wrong use.
/// </summary>
public static class PackUpdateCommand
{
    /// <summary>The command's name, the first argument.</summary>
    public const string Name = "pack-update";

    /// <summary>Runs the command.</summary>
    public static async Task<int> RunAsync(ErpDbContext db, IReadOnlyList<string> args, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        string? Option(string name)
        {
            var at = args.ToList().IndexOf($"--{name}");
            return at >= 0 && at + 1 < args.Count ? args[at + 1] : null;
        }

        var code = Option("company");
        if (string.IsNullOrWhiteSpace(code))
        {
            await output.WriteLineAsync("Usage: pack-update --company CODE [--update NAME] [--apply]", ct).ConfigureAwait(false);
            return 2;
        }

        var companies = await db.Set<CostCenter>().AsNoTracking().Where(c => c.Active && c.Code == code).ToListAsync(ct).ConfigureAwait(false);
        if (companies.Count != 1)
        {
            await output.WriteLineAsync(companies.Count == 0 ? $"There is no company {code}." : $"{companies.Count} companies have the code {code}.", ct).ConfigureAwait(false);
            return 2;
        }

        var company = companies[0];
        var country = (await CompanyFacts.PropertyAsync(db, company.Id, PropertyCodes.Country, ct).ConfigureAwait(false))?.ToUpperInvariant();
        if (country is null || !StarterPacks.Countries.Contains(country))
        {
            await output.WriteLineAsync($"The company {code} has no country with a pack: set its Country.", ct).ConfigureAwait(false);
            return 1;
        }

        // The company and the nodes above it hold its configuration.
        var nodes = new HashSet<Guid> { company.Id };
        for (var up = company.IdSup; up is { } id && nodes.Add(id);)
        {
            up = await db.Set<CostCenter>().AsNoTracking().Where(c => c.Id == id).Select(c => c.IdSup).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        }

        var named = Option("update");
        var updates = await PackUpdates.ListAsync(db, country, company.Id, ct).ConfigureAwait(false);
        var chosen = updates.Where(u => named is null ? u.AppliedOn is null : u.Name == named).ToList();
        if (named is not null && chosen.Count == 0)
        {
            await output.WriteLineAsync($"The {country} pack has no update {named}.", ct).ConfigureAwait(false);
            return 2;
        }

        foreach (var update in updates)
        {
            await output.WriteLineAsync($"{update.Name}  {update.Title}  ({update.Rows} rows)  {(update.AppliedOn is { } on ? $"applied {on:yyyy-MM-dd}" : "not applied")}", ct).ConfigureAwait(false);
        }

        var apply = args.Contains("--apply");
        foreach (var update in chosen)
        {
            try
            {
                var plan = apply
                    ? await PackUpdates.ApplyAsync(db, country, update.Name, company.TenantId, company.Id, nodes, ct).ConfigureAwait(false)
                    : await PackUpdates.PlanAsync(db, country, update.Name, company.TenantId, company.Id, nodes, ct).ConfigureAwait(false);
                await output.WriteLineAsync($"{(apply ? "Applied" : "Would apply")} {plan.Name}: {plan.Add} added, {plan.Change} changed, {plan.Off} switched off, {plan.LeftOut} left out, {plan.Rows.Count(r => r.Outcome == "exists")} there already.", ct).ConfigureAwait(false);
                foreach (var row in plan.Rows.Where(r => r.Outcome == "left out"))
                {
                    await output.WriteLineAsync($"  left out: {row.Model} {row.What}: {row.Reason}", ct).ConfigureAwait(false);
                }
            }
            catch (InvalidOperationException e)
            {
                await output.WriteLineAsync(e.Message, ct).ConfigureAwait(false);
                return 1;
            }
        }

        return 0;
    }
}
