using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Api.Setup;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Partners;
using Gamma.Erp.Services.Posting;
using Charts = Gamma.Erp.Models.Charts;
using CostCenters = Gamma.Erp.Models.CostCenters;
using Documents = Gamma.Erp.Models.Documents;
using Employees = Gamma.Erp.Models.Employees;
using Opportunities = Gamma.Erp.Models.Opportunities;
using Partners = Gamma.Erp.Models.Partners;
using Products = Gamma.Erp.Models.Products;
using Transactions = Gamma.Erp.Models.Transactions;
using Units = Gamma.Erp.Models.Units;
using Users = Gamma.Erp.Models.Users;

namespace Gamma.Erp.Api;

public static partial class Endpoints
{
    private static void MapChartsMenuDocuments(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder documents)
    {
        // Which chart category is the statutory one (the chart the reports read; the account mapping maps the others into it).
        api.MapGet("/charts/categories/statutory", (Gamma.Erp.Services.Configuration.StatutoryChartService s, CancellationToken ct) => s.StatutoryAsync(ct))
            .WithTags("charts").RequireAdministrator();
        api.MapPost("/charts/categories/{id:guid}/statutory", (Gamma.Erp.Services.Configuration.StatutoryChartService s, Guid id, bool statutory, CancellationToken ct) =>
            s.SetAsync(id, statutory, ct)).WithTags("charts").RequireAdministrator();
        MapEntity<Units.UnitCategory, Units.UnitType, Units.InterUnitTypeCategory, Units.UnitTypeInfo, Units.UnitTypeInfoChoice,
            Units.Unit, Units.UnitInfo, Units.InterUnitCategory, Units.UnitAccess>(api, "units");
        MapEntity<Employees.EmployeeCategory, Employees.EmployeeType, Employees.InterEmployeeTypeCategory, Employees.EmployeeTypeInfo, Employees.EmployeeTypeInfoChoice,
            Employees.Employee, Employees.EmployeeInfo, Employees.InterEmployeeCategory, Employees.EmployeeAccess>(api, "employees");
        MapEntity<Users.UserCategory, Users.UserType, Users.InterUserTypeCategory, Users.UserTypeInfo, Users.UserTypeInfoChoice,
            Users.User, Users.UserInfo, Users.InterUserCategory, Users.UserAccess>(api, "users");
        MapEntity<Transactions.TransactionCategory, Transactions.TransactionType, Transactions.InterTransactionTypeCategory, Transactions.TransactionTypeInfo,
            Transactions.TransactionTypeInfoChoice, Transactions.Transaction, Transactions.TransactionInfo, Transactions.InterTransactionCategory,
            Transactions.TransactionAccess>(api, "transactions", elements: false);

        MapEntity<Opportunities.OpportunityCategory, Opportunities.OpportunityType, Opportunities.InterOpportunityTypeCategory, Opportunities.OpportunityTypeInfo,
            Opportunities.OpportunityTypeInfoChoice, Opportunities.Opportunity, Opportunities.OpportunityInfo, Opportunities.InterOpportunityCategory, Opportunities.OpportunityAccess>(api, "opportunities");

        LookupEndpoints.MapLookups(api);

        // The signed-in user's menu: the company's tree, the nodes given to the user or their roles, each documents item with its types.
        api.MapGet("/menu", (MenuService s, string? language, CancellationToken ct) => s.MenuAsync(language ?? "en", ct)).AnyUser("the signed-in user's own menu").WithTags("menu");

        // The home page: its panels of operations, and what waits today (read apart: the figures take longer than the buttons).
        api.MapGet("/home", (HomeService s, string? language, CancellationToken ct) => s.HomeAsync(language ?? "en", ct))
            .AnyUser("only the buttons whose screen or document type the signed-in user has").WithTags("menu");
        api.MapGet("/home/to-do", (HomeService s, string? language, CancellationToken ct) => s.ToDoAsync(language ?? "en", ct))
            .AnyUser("only the figures whose screen the signed-in user has").WithTags("menu");

        // Documents: their categories and types as every entity's; the documents themselves through the document service.
        documents.MapGet("/categories", (DocumentService s, CancellationToken ct) => s.Entities.CategoriesAsync(ct)).AnyUser("the names of the document categories, which every screen's lists show");
        documents.MapPost("/categories", (DocumentService s, CategoryDto dto, CancellationToken ct) => s.Entities.SaveCategoryAsync(dto, ct)).RequireScreen("document-types");
        documents.MapGet("/types", (DocumentService s, CancellationToken ct) => s.Entities.TypesAsync(ct)).AnyUser("the names of the document types, which every screen's lists show");
        documents.MapPost("/types", (DocumentService s, ElementTypeDto dto, CancellationToken ct) => s.Entities.SaveTypeAsync(dto, ct)).RequireScreen("document-types");
        documents.MapPost("/types/{id:guid}/properties/copy", (DocumentService s, Guid id, CopyPropertiesRequest body, CancellationToken ct) =>
            s.Entities.CopyPropertiesAsync(id, body.FromTypeId, body.PropertyIds, ct)).RequireScreen("document-types");
        documents.MapGet("/types/allowed", (DocumentService s, Guid? category, CancellationToken ct) => s.AllowedTypesAsync(category, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPut("/types/{id:guid}/users", async (DocumentService s, Guid id, DocumentTypeUsersRequest body, CancellationToken ct) =>
        {
            await s.SaveTypeUsersAsync(id, body.UserIds ?? [], body.RoleIds ?? [], ct);
            return Results.NoContent();
        }).ServiceChecks("DocumentService: administrators only");
        documents.MapGet("/", (DocumentService s, [AsParameters] DocumentListParameters p, CancellationToken ct) => s.ListAsync(p.Query(), ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        // What the document editor needs: a type's form, and a line's units and proposed price once its product is picked.
        documents.MapGet("/types/{id:guid}/form", (DocumentService s, Guid id, string? language, CancellationToken ct) => s.FormAsync(id, language ?? "en", ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/types/{id:guid}/places", (DocumentService s, Guid id, bool? to, string? search, bool? all, string? language, CancellationToken ct) => s.PlacesAsync(id, to ?? false, search, all ?? false, language ?? "en", ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/payment-methods", (Gamma.Erp.Services.Pos.PosService s, Guid costCenter, CancellationToken ct) => s.MethodsAtAsync(costCenter, ct)).AnyUser("the payment methods a place offers, which the document editor proposes");
        documents.MapGet("/line-proposal", (DocumentService s, Guid documentType, Guid product, Guid? partner, Guid? unit, Guid? currency, DateOnly? date, string? language,
            CancellationToken ct) => s.LineProposalAsync(documentType, product, partner, unit, currency, language ?? "en", ct, date)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/repeat", async (DocumentService s, Guid id, RepeatRequest body, CancellationToken ct) =>
            await s.RepeatAsync(id, body.Date, body.Post, ct) is { } d ? Results.Ok(d) : Results.NotFound()).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/neighbours", async (DocumentService s, Guid id, CancellationToken ct) =>
            await s.NeighboursAsync(id, ct) is { } n ? Results.Ok(n) : Results.NotFound()).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/posting-preview", async (DocumentService s, Guid id, CancellationToken ct) =>
            await s.PostingPreviewAsync(id, ct) is { } rows ? Results.Ok(rows) : Results.NotFound()).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}", async (DocumentService s, Guid id, CancellationToken ct) => await s.DocumentAsync(id, ct) is { } d ? Results.Ok(d) : Results.NotFound()).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/", (DocumentService s, DocumentDto dto, CancellationToken ct) => s.SaveAsync(dto, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapDelete("/{id:guid}", async (DocumentService s, Guid id, CancellationToken ct) => { await s.DeleteAsync(id, ct); return Results.NoContent(); }).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/flows", (DocumentService s, Guid id, string? language, CancellationToken ct) => s.FlowsAsync(id, language ?? "en", ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/made", (DocumentService s, Guid id, string? language, CancellationToken ct) => s.MadeFromAsync(id, language ?? "en", ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/sources", (DocumentService s, Guid id, string? language, CancellationToken ct) => s.SourcesAsync(id, language ?? "en", ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/make/{type:guid}", (DocumentService s, Guid id, Guid type, CancellationToken ct) => s.MakeAsync(id, type, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/journals", (DocumentService s, Guid id, CancellationToken ct) => s.JournalsAsync(id, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/sheet", (DocumentService s, SheetDto sheet, CancellationToken ct) => s.SaveSheetAsync(sheet, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/calculate", (DocumentService s, Guid id, CancellationToken ct) => s.CalculateAsync(id, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/post", (DocumentService s, Guid id, CancellationToken ct) => s.PostAsync(id, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/reversible", (DocumentService s, Guid id, CancellationToken ct) => s.ReversibleAsync(id, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/reverse", (DocumentService s, Guid id, ReverseRequest body, CancellationToken ct) => s.ReverseAsync(id, body.Quantities, body.Serials, body.PostingDate, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/hold", async (DocumentService s, Guid id, CancellationToken ct) => { await s.HoldAsync(id, ct); return Results.NoContent(); }).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/release", async (DocumentService s, Guid id, CancellationToken ct) => { await s.ReleaseAsync(id, ct); return Results.NoContent(); }).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        // On sign-out: every draft the user holds is let go.
        documents.MapPost("/release-all", async (DocumentService s, CancellationToken ct) => { await s.ReleaseAllAsync(ct); return Results.NoContent(); }).AnyUser("releases only the user's own holds");
        documents.MapGet("/{id:guid}/holder", async (DocumentService s, Guid id, CancellationToken ct) => Results.Ok(new { holder = await s.HolderAsync(id, ct) })).AnyUser("only who is editing a document, so that two people don't change it at once");
        documents.MapGet("/{id:guid}/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid id, string? language, CancellationToken ct) =>
            await s.DocumentAsync(id, language ?? "en", ct) is { } pdf ? Results.File(pdf.Content, "application/pdf", pdf.FileName) : Results.NotFound()).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapPost("/{id:guid}/email", async (Gamma.Erp.Services.Mail.MailService s, Guid id, Gamma.Erp.Services.Mail.SendDocumentRequest body, CancellationToken ct) =>
            await s.SendDocumentAsync(id, body, ct) is { } sent ? Results.Ok(new { messageId = sent }) : Results.NotFound()).ServiceChecks("MailService: only a document the user may see (DocumentService)");
        // What is still open on an invoice (the record page's "Paid" step): its open item, read for the document's own partner; null when it holds none.
        documents.MapGet("/{id:guid}/open", async (DocumentService s, OpenItems items, Guid id, CancellationToken ct) =>
        {
            if (await s.DocumentAsync(id, ct) is not { } d)
            {
                return Results.NotFound();
            }

            var today = DateOnly.FromDateTime(TimeProvider.System.GetLocalNow().Date);
            foreach (var partner in new[] { d.ToId, d.FromId }.OfType<Guid>().Distinct())
            {
                if ((await items.ListAsync(today, partner, ct)).FirstOrDefault(i => i.Id == id) is { } item)
                {
                    return Results.Ok(new { item.Total, item.Open, item.DueDate, item.DaysOverdue });
                }
            }

            return Results.Ok((object?)null);
        }).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/changes", async (DocumentService s, Guid id, CancellationToken ct) => await s.DocumentHistoryAsync(id, ct) is { } h ? Results.Ok(h) : Results.NotFound())
            .ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
        documents.MapGet("/{id:guid}/history", (DocumentService s, Guid id, CancellationToken ct) => s.Entities.HistoryAsync(id, ct)).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");
    }
}
