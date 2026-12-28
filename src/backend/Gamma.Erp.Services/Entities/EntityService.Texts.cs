using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Entities;

public sealed partial class EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>
{
    // ---------- Texts and DTOs ----------

    private static TranslatedText? Text(Dictionary<string, string>? values)
    {
        var kept = values?.Where(v => !string.IsNullOrWhiteSpace(v.Value)).ToDictionary(v => v.Key, v => v.Value.Trim(), StringComparer.OrdinalIgnoreCase);
        return kept is { Count: > 0 } ? new TranslatedText { Values = kept } : null;
    }

    /// <summary>Two names are the same when they agree in a language both have.</summary>
    private static bool SameName(TranslatedText a, TranslatedText b) =>
        a.Values.Any(v => b.Values.TryGetValue(v.Key, out var other) && string.Equals(v.Value.Trim(), other.Trim(), StringComparison.OrdinalIgnoreCase));

    private static bool SameText(TranslatedText? a, TranslatedText? b) =>
        (a is null || a.Values.Count == 0) ? (b is null || b.Values.Count == 0) : b is not null && SameName(a, b);

    private static Dictionary<string, string> Values(TranslatedText? text) => text is null ? [] : new(text.Values, StringComparer.OrdinalIgnoreCase);

    private static CategoryDto ToDto(TCategory c) => new()
    {
        Id = c.Id, OwnerId = c.OwnerId, IdSup = c.IdSup, Active = c.Active, CreatedOn = c.CreatedOn, CreatedBy = c.CreatedBy, IsElement = c.IsElement, Code = c.Code,
        Name = Values(c.Name), Description = c.Description is null ? null : Values(c.Description), SortOrder = c.SortOrder,
    };

    private static ElementTypeDto ToDto(TType t, IEnumerable<TTypeCategory> links, IEnumerable<TTypeInfo> properties, ILookup<Guid, TChoice> choices) => new()
    {
        Id = t.Id, OwnerId = t.OwnerId, IdSup = t.IdSup, Active = t.Active, CreatedOn = t.CreatedOn, CreatedBy = t.CreatedBy, IsElement = t.IsElement, Code = t.Code,
        TracksSerial = t is Gamma.Erp.Models.Products.ProductType { TracksSerial: true },
        TracksLot = t is Gamma.Erp.Models.Products.ProductType { TracksLot: true },
        RefusesExpired = t is Gamma.Erp.Models.Products.ProductType { RefusesExpired: true },
        TakesBankStatements = t is Gamma.Erp.Models.CostCenters.CostCenterType { TakesBankStatements: true },
        IsProductionPoint = t is Gamma.Erp.Models.CostCenters.CostCenterType { IsProductionPoint: true },
        VatGroupId = (t as Gamma.Erp.Models.Products.ProductType)?.VatGroupId,
        FixedAsset = t is Gamma.Erp.Models.Products.ProductType { FixedAsset: true },
        CodeStart = t.CodeStart, CodeEnd = t.CodeEnd, CodeCurrent = t.CodeCurrent, Name = Values(t.Name), Description = t.Description is null ? null : Values(t.Description),
        SortOrder = t.SortOrder, CategoryIds = [.. links.Select(l => l.CategoryId)],
        Properties = [.. properties.Select(p => new TypeInfoDto
        {
            Id = p.Id, OwnerId = p.OwnerId, Active = p.Active, Name = Values(p.Name), Code = p.Code, UsedByErp = PropertyCodes.UsedByErp(p.Code), Description = p.Description is null ? null : Values(p.Description), Required = p.Required,
            Kind = p.Kind, SortOrder = p.SortOrder, ElementsId = p.ElementsId, IsFile = p.IsFile, ShownForChoiceId = p.ShownForChoiceId,
            ShownOnPayslip = p is Gamma.Erp.Models.Employees.EmployeeTypeInfo { ShownOnPayslip: true },
            Choices = [.. choices[p.Id].Select(c => new TypeInfoChoiceDto { Id = c.Id, Active = c.Active, Name = Values(c.Name), Description = c.Description is null ? null : Values(c.Description) })],
        })],
    };

    private static ElementDto ToDto(TElement e, IEnumerable<Guid> categories, IEnumerable<TInfo> values, IEnumerable<Guid> users, IEnumerable<Guid> roles) => new()
    {
        Id = e.Id, OwnerId = e.OwnerId, IdSup = e.IdSup, Active = e.Active, CreatedOn = e.CreatedOn, CreatedBy = e.CreatedBy, TypeId = e.TypeId, Code = e.Code,
        Name = Values(e.Name), Description = e.Description is null ? null : Values(e.Description), IsComposite = e.IsComposite, DefaultVatGroupId = (e as Gamma.Erp.Models.Products.Product)?.VatGroupId, PaymentDays = (e as Gamma.Erp.Models.Partners.Partner)?.PaymentDays,
        Opportunity = e is Gamma.Erp.Models.Opportunities.Opportunity o ? new OpportunityFieldsDto(o.PartnerId, o.StageId, o.Amount, o.CurrencyId, o.ExpectedClose, o.OwnerUserId, o.LostReason) : null, CategoryIds = [.. categories],
        Values = values.ToDictionary(v => v.TypeInfoId, v => v.Value?.DeepClone()), AccessUserIds = [.. users], AccessRoleIds = [.. roles],
    };
}
