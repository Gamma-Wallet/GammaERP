using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Units;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Banking;

/// <summary>A company row the screen maps to a code of the network.</summary>
public sealed record EInvoicingItem(Guid Id, string Name, string? Code, decimal? Rate = null, string? Group = null);

/// <summary>A code of the network; <paramref name="Rate"/> and <paramref name="Unit"/> say which VAT rate or unit it is proposed for when nothing is set yet.</summary>
public sealed record EInvoicingCode(string Code, decimal? Rate = null, string? Unit = null);

/// <summary>One of the network's servers; the address is empty when the network gives it only to its customers.</summary>
public sealed record EInvoicingEnvironment(string Name, string? ApiBase);

/// <summary>A property that may hold a tax number.</summary>
public sealed record EInvoicingProperty(string Code, string Name);

/// <summary>What the screen chooses from.</summary>
public sealed record EInvoicingChoices(IReadOnlyList<EInvoicingEnvironment> Environments, IReadOnlyList<EInvoicingCode> VatCodes, IReadOnlyList<EInvoicingCode> UnitCodes,
    IReadOnlyList<EInvoicingItem> VatGroups, IReadOnlyList<EInvoicingItem> Units, IReadOnlyList<EInvoicingItem> DocumentTypes, IReadOnlyList<EInvoicingItem> PaymentTypes, IReadOnlyList<EInvoicingItem> CostCenters,
    IReadOnlyList<EInvoicingProperty> CompanyProperties, IReadOnlyList<EInvoicingProperty> PartnerProperties);

/// <summary>The screen: whether the company may use the network (its country), its connection, and the choices.</summary>
public sealed record EInvoicingSetupDto(bool Available, string? Country, string? Unavailable, EInvoiceProviderDto? Settings, EInvoicingChoices? Choices);

/// <summary>Currencies and payments › Jinius: the screen of the connection, with the network's own codes (Jinius Integrations API v3, enumeration mappings).</summary>
public sealed partial class EInvoiceProviders
{
    private static readonly EInvoicingEnvironment[] Environments = [new("Integration", "https://api.integration.platform.cy"), new("Production", null)];

    private static readonly EInvoicingCode[] VatCodes =
    [
        new("NineteenPercent", 19), new("NinePercent", 9), new("FivePercent", 5), new("ThreePercent", 3), new("None", 0), new("Exempted"), new("ReverseCharge"),
        new("ExportItem"), new("EeaIntraCommunity"), new("OutsideVatScope"),
    ];

    private static readonly EInvoicingCode[] UnitCodes =
    [
        new("Pieces", Unit: "PIECE"), new("Boxes"), new("Kilos", Unit: "KG"), new("Litres", Unit: "L"), new("Activity"), new("Hours", Unit: "HOUR"), new("Days", Unit: "DAY"),
        new("Months", Unit: "MONTH"), new("Meters", Unit: "M"), new("Kilometers", Unit: "KM"), new("SquareMeters"), new("CubicMeters"), new("KilowattHours"),
    ];

    /// <summary>Loads the screen.</summary>
    public async Task<EInvoicingSetupDto> SetupAsync(string language, CancellationToken ct)
    {
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var (allowed, country, why) = await AllowedAsync(db, company, ct).ConfigureAwait(false);
        return allowed
            ? new EInvoicingSetupDto(true, country, null, await GetAsync(ct).ConfigureAwait(false), await ChoicesAsync(company, language, ct).ConfigureAwait(false))
            : new EInvoicingSetupDto(false, country, why, null, null);
    }

    private async Task<EInvoicingChoices> ChoicesAsync(Guid company, string language, CancellationToken ct)
    {
        var groups = await db.Set<VatGroup>().AsNoTracking().Where(g => g.Active && g.OwnerId == company).OrderByDescending(g => g.Rate).ToListAsync(ct).ConfigureAwait(false);
        var units = await db.Set<Unit>().AsNoTracking().Where(u => u.Active && u.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        var types = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.OwnerId == company).OrderBy(t => t.SortOrder).ToListAsync(ct).ConfigureAwait(false);
        var folders = types.ToDictionary(t => t.Id, t => t.Name.In(language) ?? t.Code ?? "");
        var centers = await (from c in db.Set<CostCenter>().AsNoTracking() join t in db.Set<CostCenterType>().AsNoTracking() on c.TypeId equals t.Id
                             where c.Active && c.OwnerId == company orderby c.Code select new { Center = c, Type = t }).ToListAsync(ct).ConfigureAwait(false);
        var (own, theirs) = await PropertiesAsync(company, ct).ConfigureAwait(false);
        // Invoices are the types whose documents wait for a payment; payments are the types that cover them. A reversal is not offered: what is sent
        // does not say it is a credit note, so the network would take it for another invoice.
        EInvoicingItem Item(DocumentType t) => new(t.Id, t.Name.In(language) ?? t.Code ?? "", t.Code,
            Group: t.IdSup is { } sup && folders.TryGetValue(sup, out var folder) ? folder : null);
        return new EInvoicingChoices(Environments, VatCodes, UnitCodes,
            [.. groups.Select(g => new EInvoicingItem(g.Id, g.Name?.In(language) ?? g.Code ?? "", g.Code, g.Rate))],
            [.. units.Select(u => new EInvoicingItem(u.Id, u.Name.In(language) ?? u.Code ?? "", u.Code))],
            [.. types.Where(t => t.HoldsOpenItem && !t.NeverPosted).Select(Item)],
            [.. types.Where(t => t.PaysOpenItems && !t.NeverPosted).Select(Item)],
            [.. centers.Select(c => new EInvoicingItem(c.Center.Id, c.Center.Name.In(language) ?? c.Center.Code ?? "", c.Center.Code, Group: c.Type.Name.In(language)))],
            [.. own.Select(p => new EInvoicingProperty(p.Code!, p.Name.In(language) ?? p.Code!)).DistinctBy(p => p.Code)],
            [.. theirs.Select(p => new EInvoicingProperty(p.Code!, p.Name.In(language) ?? p.Code!)).DistinctBy(p => p.Code)]);
    }

    /// <summary>The coded properties of the company and of its partners: where the tax numbers may be.</summary>
    private async Task<(List<CostCenterTypeInfo> Own, List<PartnerTypeInfo> Theirs)> PropertiesAsync(Guid company, CancellationToken ct)
    {
        var companyType = await db.Set<CostCenter>().AsNoTracking().Where(c => c.Id == company).Select(c => c.TypeId).FirstAsync(ct).ConfigureAwait(false);
        var own = await db.Set<CostCenterTypeInfo>().AsNoTracking().Where(p => p.Active && p.TypeId == companyType && p.Code != null).OrderBy(p => p.SortOrder)
            .ToListAsync(ct).ConfigureAwait(false);
        var partnerTypes = await db.Set<PartnerType>().AsNoTracking().Where(t => t.Active && t.OwnerId == company).Select(t => t.Id).ToListAsync(ct).ConfigureAwait(false);
        var theirs = await db.Set<PartnerTypeInfo>().AsNoTracking().Where(p => p.Active && partnerTypes.Contains(p.TypeId) && p.Code != null).OrderBy(p => p.SortOrder)
            .ToListAsync(ct).ConfigureAwait(false);
        return (own, theirs);
    }

    /// <summary>The properties named for the tax numbers must exist: a wrong one would send no number and say nothing.</summary>
    private async Task CheckPropertiesAsync(Guid company, System.Text.Json.Nodes.JsonObject codes, Dictionary<string, string> errors, CancellationToken ct)
    {
        var (own, theirs) = await PropertiesAsync(company, ct).ConfigureAwait(false);
        void Check(string side, HashSet<string> known)
        {
            if (codes[side] is System.Text.Json.Nodes.JsonObject map
                && map.Select(p => p.Value?.ToString()).FirstOrDefault(v => !string.IsNullOrEmpty(v) && !known.Contains(v)) is { } bad)
            {
                errors[$"codes.{side}"] = $"{bad} is not a property of the {side}.";
            }
        }

        Check("company", [.. own.Select(p => p.Code!)]);
        Check("partner", [.. theirs.Select(p => p.Code!)]);
    }

    /// <summary>The VAT and unit codes named must be the network's.</summary>
    private static void CheckCodes(System.Text.Json.Nodes.JsonObject codes, Dictionary<string, string> errors)
    {
        void Check(string key, EInvoicingCode[] known)
        {
            if (codes[key] is System.Text.Json.Nodes.JsonObject map
                && map.Select(p => (string?)p.Value).FirstOrDefault(v => !known.Any(k => k.Code == v)) is { } bad)
            {
                errors[$"codes.{key}"] = $"{bad} is not a Jinius code.";
            }
        }

        Check("vat", VatCodes);
        Check("unit", UnitCodes);
        if ((string?)codes["defaultUnit"] is { Length: > 0 } unit && !UnitCodes.Any(k => k.Code == unit))
        {
            errors["codes.defaultUnit"] = $"{unit} is not a Jinius code.";
        }
    }
}
