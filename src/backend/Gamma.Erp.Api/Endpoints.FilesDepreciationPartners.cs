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
    private static void MapFilesDepreciationPartners(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder files, RouteGroupBuilder depreciation)
    {
        // Files: uploaded as multipart (field "file"), read back as a download that the browser never runs or renders in the page.
        files.MapDelete("/{id:guid}", async (Gamma.Erp.Services.Files.FileService s, Guid id, CancellationToken ct) =>
        {
            await s.RemoveAsync(id, ct);
            return Results.NoContent();
        });
        files.MapPost("/", async (Gamma.Erp.Services.Files.FileService s, IFormFile file, CancellationToken ct) =>
        {
            await using var content = file.OpenReadStream();
            var stored = await s.UploadAsync(file.FileName, file.ContentType, content, ct);
            return Results.Created(stored.Link, stored);
        }).DisableAntiforgery();
        files.MapGet("/", (Gamma.Erp.Services.Files.FileService s, string? search, int? page, int? pageSize, CancellationToken ct) =>
            s.ListAsync(search, page ?? 1, pageSize ?? 50, ct));
        files.MapGet("/{id:guid}/info", async (Gamma.Erp.Services.Files.FileService s, Guid id, CancellationToken ct) =>
            await s.FileAsync(id, ct) is { } f ? Results.Ok(f) : Results.NotFound());
        files.MapGet("/{id:guid}", async (HttpContext http, Gamma.Erp.Services.Files.FileService s, Guid id, CancellationToken ct) =>
        {
            if (await s.OpenAsync(id, ct) is not { } f)
            {
                return Results.NotFound();
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            return Results.File(f.Content, f.File.ContentType, f.File.FileName);
        });

        depreciation.MapGet("/books", (DepreciationService s, string? language, CancellationToken ct) => s.BooksAsync(language ?? "en", ct)).RequireScreen("depreciation", "asset-value");
        depreciation.MapPost("/assets", (DepreciationService s, AssetRegistration asset, CancellationToken ct) => s.RegisterAsync(asset, ct)).RequireScreen("depreciation");
        depreciation.MapGet("/asset-products", (DepreciationService s, string? language, CancellationToken ct) => s.AssetProductsAsync(language ?? "en", ct))
            .RequireScreen("depreciation", "asset-value");
        depreciation.MapGet("/books/{book:guid}/calculate", (DepreciationService s, Guid book, DateOnly date, CancellationToken ct) => s.CalculateAsync(book, date, ct)).RequireScreen("depreciation");
        depreciation.MapPost("/books/{book:guid}/runs", (DepreciationService s, Guid book, DateOnly date, CancellationToken ct) => s.RunAsync(book, date, ct)).RequireScreen("depreciation");
        depreciation.MapPost("/books/{book:guid}/journals", (DepreciationService s, Guid book, JournalRequest body, CancellationToken ct) =>
            s.JournalAsync(book, body.Date, body.DocumentTypeId, body.CategoryId, ct)).RequireScreen("depreciation");
        depreciation.MapGet("/books/{book:guid}/assets", (DepreciationService s, Guid book, string? language, CancellationToken ct) => s.AssetsAsync(book, language ?? "en", ct)).RequireScreen("depreciation");
        depreciation.MapPost("/assets/{id:guid}/disposed", async (DepreciationService s, Guid id, bool disposed, CancellationToken ct) =>
        {
            await s.SetDisposedAsync(id, disposed, ct);
            return Results.NoContent();
        }).RequireScreen("depreciation");
        depreciation.MapGet("/assets/{id:guid}/history", (DepreciationService s, Guid id, CancellationToken ct) => s.AssetHistoryAsync(id, ct)).RequireScreen("depreciation");
        depreciation.MapGet("/books/{book:guid}/runs", (DepreciationService s, Guid book, CancellationToken ct) => s.RunsAsync(book, ct)).RequireScreen("depreciation");
        depreciation.MapGet("/books/{book:guid}/runs/{date}", (DepreciationService s, Guid book, DateOnly date, string? language, CancellationToken ct) => s.RunLinesAsync(book, date, language ?? "en", ct)).RequireScreen("depreciation");
        depreciation.MapDelete("/books/{book:guid}/runs/{date}", async (DepreciationService s, Guid book, DateOnly date, CancellationToken ct) =>
        {
            await s.UndoRunAsync(book, date, ct);
            return Results.NoContent();
        }).RequireScreen("depreciation");
        depreciation.MapGet("/remaining", async (DepreciationService s, Guid product, Guid unit, Guid book, CancellationToken ct) =>
            Results.Ok(new { remaining = await s.RemainingValueAsync(product, unit, book, ct) })).RequireScreen("asset-value");

        // CRM statistics per partner.
        api.MapGet("/partners/{id:guid}/statistics", async (PartnerStatisticsService s, Guid id, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            await s.StatisticsAsync(id, from, to, ct) is { } f ? Results.Ok(f) : Results.NotFound()).WithTags("statistics")
            // The partner register, the Client statistics report, or writing documents (the editor shows the partner's balance from here).
            .AddEndpointFilter(async (context, next) =>
            {
                var visibility = context.HttpContext.RequestServices.GetRequiredService<Visibility>();
                var ct = context.HttpContext.RequestAborted;
                if (!await visibility.OpensScreenAsync(["entities", "report"], ["partners", "partner-statistics"], ct) && !await visibility.OpensScreenAsync("documents", ct))
                {
                    throw Gamma.Erp.Services.ValidationException.For("rights", $"{Gamma.Erp.Services.ErrorCodes.NotAllowedError}: this screen is not in your menu.");
                }

                return await next(context);
            }).ChecksInside("the filter above: the partner register, the Client statistics report, or a documents screen");
        api.MapGet("/partners/{id:guid}/ledger", (PartnerStatisticsService s, Guid id, DateOnly from, DateOnly to, CancellationToken ct) => s.LedgerAsync(id, from, to, ct))
            .WithTags("statistics").RequireReport("partner-ledger");
        // The report itself: bills with what covers each, payments with what each covers, and what the closing balance is made of.
        api.MapGet("/partners/{id:guid}/account", async (PartnerAccounts s, Guid id, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            await s.AccountAsync(id, from, to, language ?? "en", ct) is { } account ? Results.Ok(account) : Results.NotFound()).Produces<Gamma.Erp.Models.Partners.Dto.PartnerAccountDto>()
            .WithTags("statistics").RequireReport("partner-ledger");
        api.MapGet("/statistics/partners", (PartnerStatisticsService s, Guid category, DateOnly? from, DateOnly? to, int? page, int? pageSize, CancellationToken ct) =>
            s.RankingAsync(category, from, to, page ?? 1, pageSize ?? 50, ct)).WithTags("statistics").RequireReport("partner-statistics");
        // B8 / B9 (C3 phase 6): the partner ledger and the partners' ranking as Excel and PDF.
        api.MapGet("/partners/{id:guid}/ledger/xlsx", async (Gamma.Erp.Services.Printing.PrintService s, Guid id, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            await s.PartnerLedgerSheetAsync(id, from, to, language ?? "en", ct) is { } sheet
                ? Results.File(sheet, Gamma.Erp.Services.Printing.ExcelExport.ContentType, "partner-ledger.xlsx") : Results.NotFound()).WithTags("statistics").RequireReport("partner-ledger");
        api.MapGet("/partners/{id:guid}/ledger/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid id, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => await s.PartnerLedgerAsync(id, from, to, language ?? "en", ct) is { } pdf ? Pdf(pdf) : Results.NotFound()).WithTags("statistics").RequireReport("partner-ledger");
        api.MapGet("/statistics/partners/xlsx", async (PartnerStatisticsService s, Guid category, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            Xlsx((await s.RankingAsync(category, from, to, 1, 500, ct)).Items, "partners")).WithTags("statistics").RequireReport("partner-statistics");
        api.MapGet("/statistics/partners/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid category, DateOnly? from, DateOnly? to, string? language,
            CancellationToken ct) => Pdf(await s.PartnerRankingAsync(category, from, to, language ?? "en", ct))).WithTags("statistics").RequireReport("partner-statistics");
    }
}
