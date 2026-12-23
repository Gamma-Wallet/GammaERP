using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Gamma.Erp.Models.CostCenters;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Units;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>A row the Fiskalizimi screen maps to an easyPos code: its id, name and what helps to choose (rate, code, cash).</summary>
/// <remarks><c>Group</c> is the folder a document type sits in, so two types of the same name can be told apart.</remarks>
public sealed record FiskalizimiItem(Guid Id, string Name, string? Code, decimal? Rate = null, bool IsCash = false, bool Fiscalise = false, bool IsReversal = false,
    string? Group = null);

/// <summary>An easyPos code with what it means.</summary>
public sealed record FiskalizimiCode(string Code, string Label);

/// <summary>An easyPos server the company can use.</summary>
public sealed record FiskalizimiEnvironment(string Name, string ApiBase);

/// <summary>What the Fiskalizimi screen chooses from: the easyPos servers and codes, and the company's own rows to map.</summary>
public sealed record FiskalizimiChoices(IReadOnlyList<FiskalizimiEnvironment> Environments, IReadOnlyList<FiskalizimiCode> VatCodes, IReadOnlyList<string> PaymentTypes,
    IReadOnlyList<FiskalizimiCode> UnitCodes, IReadOnlyList<FiskalizimiItem> VatGroups, IReadOnlyList<FiskalizimiItem> PaymentMethods, IReadOnlyList<FiskalizimiItem> Units,
    IReadOnlyList<FiskalizimiItem> DocumentTypes, IReadOnlyList<FiskalizimiItem> CostCenters, IReadOnlyList<FiskalizimiItem> PartnerTypes,
    IReadOnlyList<FiskalizimiItem> PartnerCategories);

/// <summary>The company's easyPos connection as shown: never the token, only whether one is set and still readable.</summary>
public sealed record FiskalizimiSettings(Guid Id, string Environment, string ApiBase, bool TokenSet, string? TokenFingerprint, bool TokenReadable, string? IntegrationApp,
    string Nipt, DateTimeOffset? CheckedOn, bool AutoOpeningCash, bool EInvoicing, JsonNode? Codes);

/// <summary>The screen: whether the company may use Fiskalizimi (its country), its settings, and the choices.</summary>
public sealed record FiskalizimiDto(bool Available, string? Country, string? Unavailable, FiskalizimiSettings? Settings, FiskalizimiChoices? Choices);

/// <summary>What the administrator saves; an empty token keeps the one set.</summary>
public sealed record FiskalizimiInput(string Environment, string? Token, string? IntegrationApp, JsonNode? Codes, bool AutoOpeningCash, bool EInvoicing,
    IReadOnlyList<Guid>? FiscaliseTypeIds);

/// <summary>An easyPos operator.</summary>
public sealed record FiskalizimiOperator(string Name, string Code);

/// <summary>A filter of the fiscal register.</summary>
public sealed record FiskalizimiRegisterQuery(DateOnly? From, DateOnly? To, string? Status, string? Operation, int Page = 1);

/// <summary>A page of the fiscal register.</summary>
public sealed record FiskalizimiRegisterPage(IReadOnlyList<FiscalReceiptDto> Rows, int Total, int Page, int PageSize);

/// <summary>
/// The Fiskalizimi screen (the founder, 2026-12-19): an Albanian company's easyPos connection and every code its bills need, set by an administrator. The
/// company may use it only when its country is the one the configuration names for the kind (<see cref="FiscalKindCountry"/>, seeded by the pack). The
/// token is tested with easyPos before it is kept, sealed, and never shown again.
/// </summary>
public sealed partial class Fiskalizimi(ErpDbContext db, RequestContext request, Visibility visibility, ISecretBox secrets, EasyPosClient easyPos, TimeProvider? clock = null)
{
    private readonly TimeProvider time = clock ?? TimeProvider.System;

    /// <summary>The easyPos VAT codes (their documentation): which one fits a group depends on the company's VAT status, so a person confirms it.</summary>
    public static readonly IReadOnlyList<FiskalizimiCode> VatCodes =
    [
        new("A", "0% — business not subject to VAT"), new("B", "20% — standard rate"), new("C", "0% — exempt supply"), new("D", "10%"), new("E", "6%"),
        new("J", "0% — export of goods"),
    ];

    /// <summary>The easyPos payment types; the first payment of a bill decides cash or non-cash.</summary>
    public static readonly IReadOnlyList<string> PaymentTypes =
        ["CASH", "BANKNOTE", "CARD", "CHECK", "SVOUCHER", "COMPANY", "ORDER", "ACCOUNT", "FACTORING", "COMPENSATION", "TRANSFER", "WAIVER", "KIND", "OTHER"];

    /// <summary>The UN/CEFACT units most used (easyPos's full list: lista-e-njesive-matese.xlsx); any other code of that list may be typed.</summary>
    public static readonly IReadOnlyList<FiskalizimiCode> UnitCodes =
    [
        new("XPP", "piece"), new("C62", "one (unit)"), new("KGM", "kilogram"), new("GRM", "gram"), new("LTR", "litre"), new("MLT", "millilitre"), new("MTR", "metre"),
        new("MTK", "square metre"), new("MTQ", "cubic metre"), new("HUR", "hour"), new("DAY", "day"), new("MON", "month"), new("SET", "set"), new("XBX", "box"),
        new("XBO", "bottle"), new("KWH", "kilowatt hour"),
    ];

    /// <summary>Loads the screen.</summary>
    public async Task<FiskalizimiDto> GetAsync(string language, CancellationToken ct)
    {
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var (allowed, country, why) = await AllowedAsync(company, ct).ConfigureAwait(false);
        if (!allowed)
        {
            return new FiskalizimiDto(false, country, why, null, null);
        }

        var row = await db.Set<FiscalProvider>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company && p.Kind == EasyPosFiscalisation.Kind, ct)
            .ConfigureAwait(false);
        return new FiskalizimiDto(true, country, null, row is null ? null : Settings(row), await ChoicesAsync(company, language, ct).ConfigureAwait(false));
    }

    /// <summary>Saves the connection and the codes: a new token (or a new server) is tested with easyPos first.</summary>
    public async Task<FiskalizimiSettings> SaveAsync(FiskalizimiInput input, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var (allowed, _, why) = await AllowedAsync(company, ct).ConfigureAwait(false);
        if (!allowed)
        {
            throw ValidationException.For("kind", $"{ErrorCodes.NotAllowedError}: {why}");
        }

        var errors = new Dictionary<string, string>();
        var environment = EasyPosFiscalisation.Environments.FirstOrDefault(e => string.Equals(e.Name, input.Environment?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (environment is null)
        {
            errors["environment"] = $"Choose {string.Join(" or ", EasyPosFiscalisation.Environments.Select(e => e.Name))}.";
        }

        var nipt = await CompanyFacts.PropertyAsync(db, company, CompanyFacts.TaxNumber, ct).ConfigureAwait(false);
        if (nipt is null)
        {
            errors["nipt"] = "Fill in the company's NIPT first (Company › the company's properties).";
        }

        CheckCodes(input.Codes, errors);
        var row = await db.Set<FiscalProvider>().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company, ct).ConfigureAwait(false);
        var token = input.Token?.Trim();
        if (string.IsNullOrEmpty(token) && row is { Kind: EasyPosFiscalisation.Kind, AccessToken: { Length: > 0 } kept })
        {
            token = secrets.Open(kept);
            if (token is null)
            {
                errors["token"] = "The server can no longer open the saved token: paste it again.";
            }
        }
        else if (string.IsNullOrEmpty(token))
        {
            errors["token"] = "Paste the easyPos integration token of the company's fiscal device.";
        }

        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        var app = string.IsNullOrWhiteSpace(input.IntegrationApp) ? EasyPosFiscalisation.DefaultIntegrationApp : input.IntegrationApp.Trim();
        var test = await easyPos.OperatorsAsync(new EasyPosConnection(environment!.ApiBase, token!, app), ct).ConfigureAwait(false);
        if (!test.Answered)
        {
            throw ValidationException.For("token", $"easyPos did not accept the connection: {test.Error}");
        }

        var isNew = row is null;
        row ??= new FiscalProvider { TenantId = request.TenantId, OwnerId = company };
        (row.Kind, row.Name, row.Environment, row.ApiBase, row.IssuerTaxNumber) = (EasyPosFiscalisation.Kind, "easyPos", environment.Name, environment.ApiBase, nipt!);
        (row.IntegrationApp, row.AutoOpeningCash, row.EInvoicing, row.CheckedOn) = (app, input.AutoOpeningCash, input.EInvoicing, time.GetUtcNow());
        row.Codes = input.Codes?.DeepClone() ?? row.Codes;
        if (!string.IsNullOrWhiteSpace(input.Token) && token is { Length: > 0 } fresh)
        {
            row.AccessToken = secrets.Seal(fresh);
            row.TokenFingerprint = "…" + fresh[^Math.Min(4, fresh.Length)..];
        }

        if (isNew)
        {
            db.Add(row);
        }

        if (input.FiscaliseTypeIds is { } chosen)
        {
            var types = await db.Set<DocumentType>().Where(t => t.Active && t.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
            foreach (var type in types.Where(t => t.Fiscalise != chosen.Contains(t.Id)))
            {
                type.Fiscalise = chosen.Contains(type.Id);
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return Settings(row);
    }

    /// <summary>Switches the connection off: nothing is deleted, the register stays; bills are no longer reported until it is set again.</summary>
    public async Task SwitchOffAsync(CancellationToken ct)
    {
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var row = await db.Set<FiscalProvider>().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company && p.Kind == EasyPosFiscalisation.Kind, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("provider", "Fiskalizimi is not set.");
        row.Active = false;
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>The company's easyPos operators (the one the company uses is chosen from them).</summary>
    public async Task<IReadOnlyList<FiskalizimiOperator>> OperatorsAsync(CancellationToken ct)
    {
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var connection = await ConnectionAsync(company, ct).ConfigureAwait(false);
        var answer = await easyPos.OperatorsAsync(connection, ct).ConfigureAwait(false);
        if (!answer.Answered)
        {
            throw ValidationException.For("operators", answer.Error ?? "easyPos did not answer.");
        }

        var list = answer.Json as JsonArray ?? answer.Json?["operators"] as JsonArray ?? [];
        return [.. list.OfType<JsonObject>().Select(o => new FiskalizimiOperator((string?)o["name"] ?? "", (string?)o["opCode"] ?? "")).Where(o => o.Code.Length > 0)];
    }

    /// <summary>Taxpayers by NIPT or name (3 letters at least), to fill a client's details.</summary>
    public async Task<JsonNode?> TaxpayersAsync(string term, CancellationToken ct)
    {
        if (term is null || term.Trim().Length < 3)
        {
            throw ValidationException.For("term", "Type 3 letters of the NIPT or the name at least.");
        }

        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var answer = await easyPos.TaxpayersAsync(await ConnectionAsync(company, ct).ConfigureAwait(false), term.Trim(), ct).ConfigureAwait(false);
        return answer.Answered ? answer.Json : throw ValidationException.For("term", answer.Error ?? "easyPos did not answer.");
    }

    /// <summary>The fiscal register: every operation with easyPos, newest first.</summary>
    public async Task<FiskalizimiRegisterPage> RegisterAsync(FiskalizimiRegisterQuery query, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        Administrator();
        var company = await CompanyAsync(ct).ConfigureAwait(false);
        var rows = db.Set<FiscalReceipt>().AsNoTracking().Where(r => r.Active && r.OwnerId == company && r.FiscalProviderId != null);
        if (query.From is { } from)
        {
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            rows = rows.Where(r => r.CreatedOn >= start);
        }

        if (query.To is { } to)
        {
            var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            rows = rows.Where(r => r.CreatedOn < end);
        }

        if (query.Status is { Length: > 0 } status)
        {
            rows = status == "NotFiscalised" ? rows.Where(r => r.Status == "Declared" || r.Status == "Refused") : rows.Where(r => r.Status == status);
        }

        if (query.Operation is { Length: > 0 } operation)
        {
            rows = rows.Where(r => r.Operation == operation);
        }

        const int size = 50;
        var page = Math.Max(1, query.Page);
        var total = await rows.CountAsync(ct).ConfigureAwait(false);
        var list = await rows.OrderByDescending(r => r.CreatedOn).Skip((page - 1) * size).Take(size).ToListAsync(ct).ConfigureAwait(false);
        var codes = await DocumentCodesAsync(list.Where(r => r.DocumentId != null).Select(r => r.DocumentId!.Value), ct).ConfigureAwait(false);
        return new FiskalizimiRegisterPage([.. list.Select(r => EasyPosFiscalisation.Dto(r, r.DocumentId is { } d ? codes.GetValueOrDefault(d) : null))], total, page, size);
    }

    private async Task<Dictionary<Guid, string?>> DocumentCodesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var list = ids.Distinct().ToList();
        return await db.Set<Document>().AsNoTracking().Where(d => list.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Code, ct).ConfigureAwait(false);
    }

    /// <summary>Whether the company may use easyPos: a configuration row names its country for the kind.</summary>
    internal async Task<(bool Allowed, string? Country, string? Why)> AllowedAsync(Guid company, CancellationToken ct)
    {
        var country = await CompanyFacts.PropertyAsync(db, company, CompanyFacts.Country, ct).ConfigureAwait(false);
        var countries = await db.Set<FiscalKindCountry>().AsNoTracking().Where(k => k.Active && k.OwnerId == company && k.Kind == EasyPosFiscalisation.Kind)
            .Select(k => k.CountryCode).ToListAsync(ct).ConfigureAwait(false);
        if (countries.Count == 0)
        {
            return (false, country, "Fiskalizimi is not part of this company's configuration.");
        }

        return country is not null && countries.Contains(country, StringComparer.OrdinalIgnoreCase)
            ? (true, country, null)
            : (false, country, $"Fiskalizimi is only for companies of {string.Join(", ", countries)}; this company's country is {country ?? "not set"}.");
    }

    private async Task<EasyPosConnection> ConnectionAsync(Guid company, CancellationToken ct)
    {
        var row = await db.Set<FiscalProvider>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company && p.Kind == EasyPosFiscalisation.Kind, ct)
            .ConfigureAwait(false) ?? throw ValidationException.For("provider", $"{ErrorCodes.NotConfiguredError}: set the easyPos connection first.");
        return EasyPosFiscalisation.Connection(row, secrets) ?? throw ValidationException.For("token", "The server can no longer open the saved token: paste it again.");
    }

    private async Task<FiskalizimiChoices> ChoicesAsync(Guid company, string language, CancellationToken ct)
    {
        var groups = await db.Set<VatGroup>().AsNoTracking().Where(g => g.Active && g.OwnerId == company).OrderByDescending(g => g.Rate).ToListAsync(ct).ConfigureAwait(false);
        var methods = await db.Set<PaymentMethod>().AsNoTracking().Where(m => m.Active && m.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        var units = await db.Set<Unit>().AsNoTracking().Where(u => u.Active && u.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        // Every type that posts is offered, with the name of the type it sits under. IsElement does not tell a folder here: sales and till types are without it.
        var allTypes = await db.Set<DocumentType>().AsNoTracking().Where(t => t.Active && t.OwnerId == company).OrderBy(t => t.SortOrder).ToListAsync(ct)
            .ConfigureAwait(false);
        var folders = allTypes.ToDictionary(t => t.Id, t => t.Name.In(language) ?? t.Code ?? "");
        var types = allTypes.Where(t => !t.NeverPosted).ToList();
        var centers = await db.Set<CostCenter>().AsNoTracking().Where(c => c.Active && (c.OwnerId == company || c.Id == company)).ToListAsync(ct).ConfigureAwait(false);
        var partnerTypes = await db.Set<Models.Partners.PartnerType>().AsNoTracking().Where(p => p.Active && p.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        var partnerCategories = await db.Set<Models.Partners.PartnerCategory>().AsNoTracking().Where(p => p.Active && p.OwnerId == company).ToListAsync(ct)
            .ConfigureAwait(false);
        return new FiskalizimiChoices(EasyPosFiscalisation.Environments, VatCodes, PaymentTypes, UnitCodes,
            [.. groups.Select(g => new FiskalizimiItem(g.Id, g.Name?.In(language) ?? g.Code ?? "", g.Code, g.Rate))],
            [.. methods.Select(m => new FiskalizimiItem(m.Id, m.Name?.In(language) ?? m.Code ?? "", m.Code, IsCash: m.IsCash))],
            [.. units.Select(u => new FiskalizimiItem(u.Id, u.Name.In(language) ?? u.Code ?? "", u.Code))],
            [.. types.Select(t => new FiskalizimiItem(t.Id, t.Name.In(language) ?? t.Code ?? "", t.Code, Fiscalise: t.Fiscalise, IsReversal: t.IsReversal,
                Group: t.IdSup is { } sup && folders.TryGetValue(sup, out var folder) ? folder : null))],
            [.. centers.Select(c => new FiskalizimiItem(c.Id, c.Name.In(language) ?? c.Code ?? "", c.Code))],
            [.. partnerTypes.Select(p => new FiskalizimiItem(p.Id, p.Name.In(language) ?? p.Code ?? "", p.Code))],
            [.. partnerCategories.Select(p => new FiskalizimiItem(p.Id, p.Name.In(language) ?? p.Code ?? "", p.Code))]);
    }

    private FiskalizimiSettings Settings(FiscalProvider r) =>
        new(r.Id, r.Environment, r.ApiBase, r.AccessToken is { Length: > 0 }, r.TokenFingerprint, r.AccessToken is { Length: > 0 } t && secrets.Open(t) is not null,
            r.IntegrationApp, r.IssuerTaxNumber, r.CheckedOn, r.AutoOpeningCash, r.EInvoicing, r.Codes);

    /// <summary>The codes as easyPos takes them: VAT A–L, payment types of its list, an operator like ab123cd456, two-letter bank country.</summary>
    private static void CheckCodes(JsonNode? codes, Dictionary<string, string> errors)
    {
        if (codes is null)
        {
            return;
        }

        if (codes is not JsonObject o)
        {
            errors["codes"] = "The codes are an object.";
            return;
        }

        if (o["vat"] is JsonObject vat && vat.Select(p => (string?)p.Value).FirstOrDefault(v => v is null || !VatCode().IsMatch(v)) is { } badVat)
        {
            errors["codes.vat"] = $"{badVat ?? "(empty)"} is not an easyPos VAT code (A–L).";
        }

        if (o["payment"] is JsonObject pay && pay.Select(p => (string?)p.Value).FirstOrDefault(v => v is null || !PaymentTypes.Contains(v)) is { } badPay)
        {
            errors["codes.payment"] = $"{badPay ?? "(empty)"} is not an easyPos payment type.";
        }

        if (o["unit"] is JsonObject unit && unit.Select(p => (string?)p.Value).FirstOrDefault(v => v is null || !UnitCode().IsMatch(v)) is { } badUnit)
        {
            errors["codes.unit"] = $"{badUnit ?? "(empty)"} is not a UN/CEFACT unit code.";
        }

        if ((string?)o["operator"] is { Length: > 0 } op && !OperatorCode().IsMatch(op))
        {
            errors["codes.operator"] = "An easyPos operator code is two letters, three digits, two letters, three digits (e.g. ab123cd456).";
        }

        if (o["bank"] is JsonObject bank && (string?)bank["countryCode"] is { } cc && !CountryCode().IsMatch(cc))
        {
            errors["codes.bank.countryCode"] = "The bank's country is two capital letters (AL).";
        }
    }

    private void Administrator()
    {
        if (!request.IsAdministrator)
        {
            throw ValidationException.For("rights", $"{ErrorCodes.NotAllowedError}: only an administrator sets Fiskalizimi.");
        }
    }

    private async Task<Guid> CompanyAsync(CancellationToken ct) =>
        await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Fiskalizimi belongs to a company: choose one of its nodes.");

    [GeneratedRegex("^[A-L]$")]
    private static partial Regex VatCode();

    [GeneratedRegex("^[A-Z0-9]{2,3}$")]
    private static partial Regex UnitCode();

    [GeneratedRegex(@"^[a-z]{2}\d{3}[a-z]{2}\d{3}$")]
    private static partial Regex OperatorCode();

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryCode();
}
