using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>A company's own properties (its country, NIPT, address…), found by the property's code on the company type, whatever its name.</summary>
internal static class CompanyFacts
{
    public const string Country = PropertyCodes.Country;
    public const string TaxNumber = PropertyCodes.TaxNumber;
    public const string Address = PropertyCodes.Address;

    /// <summary>The company's value of the property with this code, as text; null when it has none.</summary>
    public static async Task<string?> PropertyAsync(ErpDbContext db, Guid company, string code, CancellationToken ct)
    {
        var values = await (from v in db.Set<CostCenterInfo>().AsNoTracking()
                            join p in db.Set<CostCenterTypeInfo>().AsNoTracking() on v.TypeInfoId equals p.Id
                            where v.ElementId == company && v.Active && p.Active && p.Code == code
                            select new { v.Value }).ToListAsync(ct).ConfigureAwait(false);
        var text = values.FirstOrDefault()?.Value switch
        {
            JsonObject translated => (string?)translated[TranslatedText.DefaultLanguage] ?? translated.Select(p => (string?)p.Value).FirstOrDefault(),
            JsonValue value => value.ToString(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }
}
