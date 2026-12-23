using Gamma.Erp.Models.Payments;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>
/// Whether a company may use a country's own connection (easyPos in Albania, Jinius in Cyprus): the company's configuration has a row naming its country for
/// the kind (<see cref="FiscalKindCountry"/>, seeded by the country's pack), so no country is written in code.
/// </summary>
public static class KindCountries
{
    /// <summary>Whether the company may use the kind, its country, and why not (<paramref name="name"/> is what the person knows it by).</summary>
    public static async Task<(bool Allowed, string? Country, string? Why)> AllowedAsync(ErpDbContext db, Guid company, string kind, string name, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(db);
        var country = await CompanyFacts.PropertyAsync(db, company, CompanyFacts.Country, ct).ConfigureAwait(false);
        var countries = await db.Set<FiscalKindCountry>().AsNoTracking().Where(k => k.Active && k.OwnerId == company && k.Kind == kind)
            .Select(k => k.CountryCode).ToListAsync(ct).ConfigureAwait(false);
        if (countries.Count == 0)
        {
            return (false, country, $"{name} is not part of this company's configuration.");
        }

        return country is not null && countries.Contains(country, StringComparer.OrdinalIgnoreCase)
            ? (true, country, null)
            : (false, country, $"{name} is only for companies of {string.Join(", ", countries)}; this company's country is {country ?? "not set"}.");
    }
}
