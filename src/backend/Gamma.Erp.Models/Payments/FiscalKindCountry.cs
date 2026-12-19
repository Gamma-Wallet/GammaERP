using System.ComponentModel.DataAnnotations.Schema;
using Gamma.Erp.Models.Base;

namespace Gamma.Erp.Models.Payments;

/// <summary>
/// Which fiscal provider kind a company may use, by the company's country (the founder, 2026-12-19): a company of another country cannot set the kind. Seeded
/// by the country's pack (EasyPos → AL), so nothing about a country is written in code.
/// </summary>
[Table("tbl_fiscal_kind_country")]
public sealed class FiscalKindCountry : Row
{
    /// <summary>The provider kind (<see cref="FiscalProvider.Kind"/>), e.g. EasyPos.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>The company country it is for (the company's COUNTRY property), e.g. AL.</summary>
    public string CountryCode { get; set; } = string.Empty;
}
