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
    private static void MapApprovalsBillingClosing(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder reports, RouteGroupBuilder billing, RouteGroupBuilder migration, RouteGroupBuilder audit, RouteGroupBuilder lots, RouteGroupBuilder serials)
    {
        // Approvals, always by hand.
        api.MapGet("/approvals", (Approvals s, string? language, CancellationToken ct) => s.WaitingAsync(language ?? "en", ct)).WithTags("documents").RequireScreen("approvals");
        api.MapPost("/approvals/{id:guid}", async (Approvals s, Guid id, CancellationToken ct) =>
        {
            await s.ApproveAsync(id, ct);
            return Results.NoContent();
        }).WithTags("documents").RequireScreen("approvals");

        // Contract billing and renewals. The plan is read and set on the contract; the run and the renewals have their own screens.
        billing.MapGet("/due", (ContractBillingService s, DateOnly until, CancellationToken ct) => s.DueAsync(until, ct)).RequireScreen("invoice-run");
        billing.MapPost("/run", (ContractBillingService s, DateOnly until, CancellationToken ct) => s.RunAsync(until, null, ct)).RequireScreen("invoice-run");
        billing.MapGet("/renewals", (ContractBillingService s, int days, CancellationToken ct) => s.RenewalsAsync(days, ct)).RequireScreen("renewals");
        billing.MapPost("/{id:guid}/renew", (ContractBillingService s, Guid id, DateOnly endDate, CancellationToken ct) => s.RenewAsync(id, endDate, ct)).RequireScreen("renewals");
        billing.MapGet("/{id:guid}", (ContractBillingService s, Guid id, CancellationToken ct) => s.PlanAsync(id, ct)).RequireScreen("documents");
        billing.MapPut("/{id:guid}", async (ContractBillingService s, Guid id, ContractPlanRequest plan, CancellationToken ct) =>
        {
            await s.SetPlanAsync(id, plan.EveryMonths, plan.NextDate, ct);
            return Results.NoContent();
        }).RequireScreen("documents").RequireScreen("documents");

        // Closing a fiscal year: its state, and locking it.
        api.MapGet("/year-closing", (Gamma.Erp.Services.Reports.YearClosing s, DateOnly day, CancellationToken ct) => s.CheckAsync(day, ct)).WithTags("reports").RequireScreen("year-closing");
        api.MapPost("/year-closing", (Gamma.Erp.Services.Reports.YearClosing s, DateOnly day, Guid? nextCurrency, CancellationToken ct) => s.CloseAsync(day, ct, nextCurrency))
            .WithTags("reports").RequireScreen("year-closing");

        // What is open and how late it is.
        reports.MapGet("/ageing", (OpenItems s, DateOnly to, CancellationToken ct) => s.AgeingAsync(to, ct)).RequireReport("ageing");
        reports.MapGet("/open-items", (OpenItems s, DateOnly to, Guid? partner, CancellationToken ct) => s.ListAsync(to, partner, ct)).RequireReport("open-items");

        // Stock and sales reports.
        reports.MapGet("/stock", (Gamma.Erp.Services.Reports.StockReportService s, Guid? costCenter, Guid? productCategory, string? holder, string? language, CancellationToken ct) =>
            s.StockAsync(costCenter, productCategory, holder ?? Gamma.Erp.Services.Reports.StockReportService.PlaceHolder, language ?? "en", ct)).RequireReport("stock");
        // The dashboard: the company's configured cards and charts, for whoever has the screen in their menu.
        api.MapGet("/dashboard", (Gamma.Erp.Services.Reports.DashboardService s, DateOnly from, DateOnly to, Guid? costCenter, string? language, CancellationToken ct) =>
            s.DashboardAsync(from, to, costCenter, language ?? "en", ct)).ServiceChecks("DashboardService: the dashboard screen").WithTags("reports");
        // The Migration menu: each step's export, template and import. An import without confirm only checks.
        migration.MapGet("/", (Gamma.Erp.Services.Migration.MigrationService s, string? language, CancellationToken ct) => s.StepsAsync(language ?? "en", ct)).ServiceChecks("MigrationService: the Migration screen");
        migration.MapGet("/opening", (Gamma.Erp.Services.Migration.MigrationService s, string? language, CancellationToken ct) => s.OpeningAsync(language ?? "en", ct)).ServiceChecks("MigrationService: the Migration screen");
        migration.MapGet("/{code}/export", async (Gamma.Erp.Services.Migration.MigrationService s, string code, CancellationToken ct) =>
            Results.File(await s.ExportAsync(code, ct), Gamma.Erp.Services.Migration.MigrationService.ContentType, $"{code}.xlsx")).ServiceChecks("MigrationService: the Migration screen");
        migration.MapGet("/{code}/template", async (Gamma.Erp.Services.Migration.MigrationService s, string code, CancellationToken ct) =>
            Results.File(await s.TemplateAsync(code, ct), Gamma.Erp.Services.Migration.MigrationService.ContentType, $"{code}-template.xlsx")).ServiceChecks("MigrationService: the Migration screen");
        migration.MapPost("/{code}/import", async (Gamma.Erp.Services.Migration.MigrationService s, string code, IFormFile file, bool? confirm, CancellationToken ct) =>
        {
            if (file.Length > Gamma.Erp.Services.Migration.MigrationService.MaxBytes)
            {
                throw Gamma.Erp.Services.ValidationException.For("file", "The file is too large.");
            }

            await using var content = file.OpenReadStream();
            return await s.ImportAsync(code, content, file.FileName, confirm ?? false, ct);
        }).DisableAntiforgery().ServiceChecks("MigrationService: the Migration screen");

        // Who did what: for whoever has the User activity screen in their menu.
        audit.MapGet("/users", (Gamma.Erp.Services.Audit.AuditService s, CancellationToken ct) => s.UsersAsync(ct)).ServiceChecks("AuditService: the Audit screen");
        audit.MapGet("/sign-ins", (Gamma.Erp.Services.Audit.AuditService s, DateOnly from, DateOnly to, Guid? user, CancellationToken ct) => s.SignInsAsync(from, to, user, ct)).ServiceChecks("AuditService: the Audit screen");
        audit.MapGet("/activity", (Gamma.Erp.Services.Audit.AuditService s, DateOnly from, DateOnly to, Guid? user, CancellationToken ct) => s.ActivityAsync(from, to, user, ct)).ServiceChecks("AuditService: the Audit screen");
        audit.MapGet("/activity/{table}", (Gamma.Erp.Services.Audit.AuditService s, string table, DateOnly from, DateOnly to, Guid? user, string? language, CancellationToken ct) =>
            s.RowsAsync(table, from, to, user, language ?? "en", ct)).ServiceChecks("AuditService: the Audit screen");
        audit.MapGet("/activity/{table}/{id:guid}", (Gamma.Erp.Services.Audit.AuditService s, string table, Guid id, string? language, CancellationToken ct) => s.ChangeAsync(table, id, language ?? "en", ct)).ServiceChecks("AuditService: the Audit screen");
        // Lots. A point of sale reads what it needs without the Lots screen.
        lots.MapGet("/", (Gamma.Erp.Services.Stock.LotService s, string? search, DateOnly? expiresBy, string? language, CancellationToken ct) => s.ListAsync(search, expiresBy, language ?? "en", ct)).RequireScreen("lots");
        lots.MapGet("/stock", (Gamma.Erp.Services.Stock.LotService s, string? language, CancellationToken ct) => s.StockAsync(language ?? "en", ct)).RequireScreen("lots");
        lots.MapPost("/assign", async (Gamma.Erp.Services.Stock.LotService s, Gamma.Erp.Services.Stock.AssignLotRequest body, CancellationToken ct) =>
        {
            await s.AssignAsync(body, ct);
            return Results.NoContent();
        }).RequireScreen("lots").RequireScreen("lots");
        lots.MapGet("/held", (Gamma.Erp.Services.Stock.LotService s, Guid product, Guid holder, Guid? unit, CancellationToken ct) => s.HeldAsync(product, holder, unit, ct)).AnyUser("which lots a place holds, as the document editor offers them on a line");
        lots.MapGet("/tracked", (Gamma.Erp.Services.Stock.LotService s, CancellationToken ct) => s.TrackedAsync(ct)).AnyUser("which products track lots, for the document editor");

        serials.MapGet("/", (Gamma.Erp.Services.Stock.SerialService s, Guid? product, Guid? holder, string? search, string? language, CancellationToken ct) => s.SerialsAsync(product, holder, search, language ?? "en", ct)).AnyUser("the serial numbers a place holds, as the document editor offers them on a line");
        serials.MapGet("/stock", (Gamma.Erp.Services.Stock.SerialService s, string? language, CancellationToken ct) => s.StockAsync(language ?? "en", ct)).RequireScreen("serials");
        serials.MapGet("/{id:guid}/moves", (Gamma.Erp.Services.Stock.SerialService s, Guid id, string? language, CancellationToken ct) => s.MovesAsync(id, language ?? "en", ct)).RequireScreen("serials");
        serials.MapPost("/assign", (Gamma.Erp.Services.Stock.SerialService s, Gamma.Erp.Services.Stock.AssignSerialsRequest body, string? language, CancellationToken ct) => s.AssignAsync(body, language ?? "en", ct)).RequireScreen("serials");
        reports.MapGet("/purchase-prices", (Gamma.Erp.Services.Reports.StockReportService s, Guid product, DateOnly from, DateOnly to, CancellationToken ct) =>
            s.PurchasePricesAsync(product, from, to, ct)).RequireReport("purchase-prices");
        reports.MapGet("/item-tracking", (Gamma.Erp.Services.Reports.StockReportService s, Guid product, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.ItemTrackingAsync(product, from, to, language ?? "en", ct)).RequireReport("item-tracking");
        reports.MapGet("/lines", (Gamma.Erp.Services.Reports.StockReportService s, Guid[] category, DateOnly from, DateOnly to, Guid? costCenter, Guid? partner, string? language,
            CancellationToken ct) => s.LinesAsync(category, from, to, costCenter, partner, language ?? "en", ct)).RequireReport("lines", "lines-by-partner", "lines-by-cost-center", "lines-by-user", "transfers");
    }
}
