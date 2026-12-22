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
    private static void MapExports(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder documents, RouteGroupBuilder reports)
    {
        // Every list and report as an Excel sheet.
        reports.MapGet("/trial-balance/xlsx", async (Gamma.Erp.Services.Reports.ReportService s, DateOnly from, DateOnly to, Guid? chart, string? language, Guid? costCenter,
            Guid? company, CancellationToken ct) => Xlsx((await s.TrialBalanceAsync(from, to, chart, language ?? "en", costCenter, ct, company)).Rows, "trial-balance")).RequireReport("trial-balance");
        reports.MapGet("/ledger/xlsx", async (Gamma.Erp.Services.Reports.ReportService s, Guid account, DateOnly from, DateOnly to, string? language, Guid? costCenter,
            CancellationToken ct) => await s.LedgerAsync(account, from, to, language ?? "en", costCenter, ct) is { } l ? Xlsx(l.Lines, "ledger") : Results.NotFound()).RequireReport("ledger");
        reports.MapGet("/vat-register/xlsx", async (Gamma.Erp.Services.Reports.ReportService s, Guid[] category, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => Xlsx((await s.VatRegisterAsync(category, from, to, language ?? "en", ct)).Lines, "vat-register")).RequireReport("vat-register");
        reports.MapGet("/stock/xlsx", async (Gamma.Erp.Services.Reports.StockReportService s, Guid? costCenter, Guid? productCategory, string? holder, string? language, CancellationToken ct) =>
            Xlsx(await s.StockAsync(costCenter, productCategory, holder ?? Gamma.Erp.Services.Reports.StockReportService.PlaceHolder, language ?? "en", ct), "stock")).RequireReport("stock");
        reports.MapGet("/item-tracking/xlsx", async (Gamma.Erp.Services.Reports.StockReportService s, Guid product, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => Xlsx(await s.ItemTrackingAsync(product, from, to, language ?? "en", ct), "item-tracking")).RequireReport("item-tracking");
        reports.MapGet("/lines/xlsx", async (Gamma.Erp.Services.Reports.StockReportService s, Guid[] category, DateOnly from, DateOnly to, Guid? costCenter, Guid? partner,
            string? language, CancellationToken ct) => Xlsx((await s.LinesAsync(category, from, to, costCenter, partner, language ?? "en", ct)).Lines, "lines")).RequireReport("lines", "lines-by-partner", "lines-by-cost-center", "lines-by-user", "transfers");
        // B8 (C3 phase 6): the VAT return as a sheet, output then input, one row per VAT group.
        reports.MapGet("/vat-return/xlsx", async (Gamma.Erp.Services.Reports.ReportService s, Guid[] output, Guid[] input, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) =>
        {
            var vat = await s.VatReturnAsync(output, input, from, to, language ?? "en", ct);
            return Xlsx(vat.Output.Select(v => new VatReturnRow("Output", v.VatGroup, v.Rate, v.Base, v.Vat))
                .Concat(vat.Input.Select(v => new VatReturnRow("Input", v.VatGroup, v.Rate, v.Base, v.Vat))), "vat-return");
        }).RequireReport("vat-return").RequireReport("vat-return");
        // B9 (C3 phase 6): the stock reports as PDF.
        reports.MapGet("/stock/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid? costCenter, Guid? productCategory, string? holder, string? language, CancellationToken ct) =>
            Pdf(await s.StockAsync(costCenter, productCategory, holder ?? Gamma.Erp.Services.Reports.StockReportService.PlaceHolder, language ?? "en", ct))).RequireReport("stock");
        reports.MapGet("/item-tracking/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid product, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => Pdf(await s.ItemTrackingAsync(product, from, to, language ?? "en", ct))).RequireReport("item-tracking");
        reports.MapGet("/lines/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid[] category, DateOnly from, DateOnly to, Guid? costCenter, Guid? partner,
            string? language, CancellationToken ct) => Pdf(await s.LinesAsync(category, from, to, costCenter, partner, language ?? "en", ct))).RequireReport("lines", "lines-by-partner", "lines-by-cost-center", "lines-by-user", "transfers");
        documents.MapGet("/find", (DocumentService s, string? categories, string? search, bool? mine, int? limit, CancellationToken ct) =>
            s.FindAsync([.. (categories ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(c => Guid.TryParse(c, out var g) ? g : throw ValidationException.For("categories", "Categories are ids, separated by commas."))],
                search, mine ?? false, limit ?? 8, ct))
            .ServiceChecks("DocumentService: each category is read as its own list, with the same visibility and rights");
        documents.MapGet("/xlsx", async (DocumentService s, [AsParameters] DocumentListParameters p, CancellationToken ct) =>
        {
            // The whole list, page by page (500 a page), up to 50 000 rows.
            var rows = new List<DocumentListItemDto>();
            for (var page = 1; page <= 100; page++)
            {
                var part = await s.ListAsync(p.Query() with { Page = page, PageSize = 500 }, ct);
                rows.AddRange(part.Items);
                if (rows.Count >= part.Total || part.Items.Count == 0)
                {
                    break;
                }
            }

            return Xlsx(rows, "documents");
        }).ServiceChecks("DocumentService: only documents of the types given to the user or their roles, in the categories they may see; a change needs write rights");

        // A product's units and a product type's (the founder, 2026-10-31): the list in order, the first the default.
        api.MapGet("/products/{id:guid}/units", async (Gamma.Erp.Services.Stock.ProductUnitService s, Guid id, string? language, CancellationToken ct) =>
            await s.ProductAsync(id, language ?? "en", ct) is { } units ? Results.Ok(units) : Results.NotFound()).AnyUser("the units a product is sold in; saving needs the product's write right").WithTags("products");
        api.MapPut("/products/{id:guid}/units", (Gamma.Erp.Services.Stock.ProductUnitService s, Guid id, Guid[] unitIds, string? language, CancellationToken ct) =>
            s.SaveProductAsync(id, unitIds, language ?? "en", ct)).ServiceChecks("ProductUnitService: the product's write right").WithTags("products");
        api.MapGet("/products/types/{id:guid}/units", async (Gamma.Erp.Services.Stock.ProductUnitService s, Guid id, string? language, CancellationToken ct) =>
            await s.TypeAsync(id, language ?? "en", ct) is { } units ? Results.Ok(units) : Results.NotFound()).AnyUser("the units a product type offers; saving is administrators only").WithTags("products");
        api.MapPut("/products/types/{id:guid}/units", (Gamma.Erp.Services.Stock.ProductUnitService s, Guid id, Guid[] unitIds, string? language, CancellationToken ct) =>
            s.SaveTypeAsync(id, unitIds, language ?? "en", ct)).ServiceChecks("ProductUnitService: administrators only").WithTags("products");
    }
}
