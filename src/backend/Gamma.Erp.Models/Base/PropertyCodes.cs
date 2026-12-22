namespace Gamma.Erp.Models.Base;

/// <summary>
/// The property codes the engine finds a property by (<see cref="TypeInfo.Code"/>): the only place they are named. A property with one of these codes
/// can be renamed and translated freely, but its code can't be changed and it can't be removed, or the engine would stop finding it.
/// </summary>
public static class PropertyCodes
{
    /// <summary>A company's country (two-letter code): the country pack, fiscalisation, the posting country.</summary>
    public const string Country = "COUNTRY";

    /// <summary>A company's activity code from the catalogue.</summary>
    public const string Activity = "ACTIVITY";

    /// <summary>A company's or partner's tax number: fiscalisation, e-invoices, reports, printed documents.</summary>
    public const string TaxNumber = "TAX_NUMBER";

    public const string TradeName = "TRADE_NAME";

    public const string Address = "ADDRESS";

    /// <summary>A partner's town: fiscalisation, e-invoices, reports.</summary>
    public const string City = "CITY";

    /// <summary>A phone number: printed documents, repairs (the customer's phone).</summary>
    public const string Phone = "PHONE";

    public const string Email = "EMAIL";

    /// <summary>A company's logo on printed documents.</summary>
    public const string Logo = "LOGO";

    /// <summary>A product's barcode, read at the till.</summary>
    public const string Barcode = "BARCODE";

    /// <summary>How long (minutes) a document stays held by the person editing it.</summary>
    public const string HoldTimeout = "HOLD_TIMEOUT";

    /// <summary>
    /// The start of the codes that say whether an entity's stock may go negative (several properties on the Company type, told apart by the entity
    /// they point at): NEGATIVE_STOCK_COST_CENTERS, _PARTNERS, _EMPLOYEES, or NEGATIVE_STOCK alone in a company that has not taken the update that
    /// gave each its own code.
    /// </summary>
    public const string NegativeStock = "NEGATIVE_STOCK";

    /// <summary>The negative-stock setting for the company's cost centres (warehouses, cash desks…).</summary>
    public const string NegativeStockCostCenters = "NEGATIVE_STOCK_COST_CENTERS";

    /// <summary>The negative-stock setting for stock held at partners.</summary>
    public const string NegativeStockPartners = "NEGATIVE_STOCK_PARTNERS";

    /// <summary>The negative-stock setting for stock held by employees.</summary>
    public const string NegativeStockEmployees = "NEGATIVE_STOCK_EMPLOYEES";

    /// <summary>The month (1 to 12) a company's fiscal year starts in; January when empty.</summary>
    public const string FiscalYearStart = "FISCAL_YEAR_START";

    /// <summary>Whether a company's stock documents may be dated before the last movement of their product at their place (1 = yes; empty = no).</summary>
    public const string AllowBackdatedStock = "ALLOW_BACKDATED_STOCK";

    /// <summary>A company's share in its group (percent), for consolidation.</summary>
    public const string OwnershipShare = "OWNERSHIP_SHARE";

    /// <summary>How a company is consolidated into its group.</summary>
    public const string ConsolidationMethod = "CONSOLIDATION_METHOD";

    /// <summary>A partner's bank account number (IBAN), where a payment run's transfers go.</summary>
    public const string Iban = "IBAN";

    /// <summary>The BIC of a partner's bank.</summary>
    public const string Bic = "BIC";

    /// <summary>Every code the engine reads.</summary>
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Country, Activity, TaxNumber, TradeName, Address, City, Phone, Email, Logo, Barcode, HoldTimeout, NegativeStock, NegativeStockCostCenters, NegativeStockPartners, NegativeStockEmployees, FiscalYearStart, AllowBackdatedStock, OwnershipShare, ConsolidationMethod, Iban, Bic,
    };

    /// <summary>Whether the engine reads a property with this code.</summary>
    public static bool UsedByErp(string? code) => code is not null && All.Contains(code);
}
