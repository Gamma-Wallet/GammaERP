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
    private static void MapReports(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder reports)
    {
        // Depreciation.
        // Reports: the accounts' language is the one asked for, else the chart's own (each country's chart is in its language).
        reports.MapGet("/trial-balance", (Gamma.Erp.Services.Reports.ReportService s, DateOnly from, DateOnly to, Guid? chart, string? language, Guid? costCenter,
            Guid? company, CancellationToken ct) => s.TrialBalanceAsync(from, to, chart, language ?? "en", costCenter, ct, company)).RequireReport("trial-balance");
        reports.MapGet("/ledger", async (Gamma.Erp.Services.Reports.ReportService s, Guid account, DateOnly from, DateOnly to, string? language, Guid? costCenter,
            CancellationToken ct) => await s.LedgerAsync(account, from, to, language ?? "en", costCenter, ct) is { } l ? Results.Ok(l) : Results.NotFound()).RequireReport("ledger");
        reports.MapGet("/vat-register", (Gamma.Erp.Services.Reports.ReportService s, Guid[] category, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.VatRegisterAsync(category, from, to, language ?? "en", ct)).RequireReport("vat-register");
        reports.MapGet("/document-totals", (Gamma.Erp.Services.Reports.ReportService s, Guid[] category, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.DocumentTotalsAsync(category, from, to, language ?? "en", ct)).RequireReport("document-totals");
        reports.MapGet("/contracts", (Gamma.Erp.Services.Reports.ReportService s, Guid[] category, Guid? partner, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.ContractsAsync(category, partner, from, to, language ?? "en", ct)).RequireReport("contracts");
        reports.MapGet("/balance-sheet", (Gamma.Erp.Services.Reports.ReportService s, DateOnly to, Guid? chart, string? language, CancellationToken ct) => s.BalanceSheetAsync(to, chart, language ?? "en", ct)).RequireReport("balance-sheet");
        reports.MapGet("/profit-loss", (Gamma.Erp.Services.Reports.ReportService s, DateOnly from, DateOnly to, Guid? chart, string? language, CancellationToken ct) => s.ProfitLossAsync(from, to, chart, language ?? "en", ct)).RequireReport("profit-loss");
        reports.MapGet("/vat-return/form", (Gamma.Erp.Services.Reports.ReportService s, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.VatReturnFormAsync(from, to, language ?? "en", ct)).RequireReport("vat-return-form");
        reports.MapGet("/vat-return", (Gamma.Erp.Services.Reports.ReportService s, Guid[] output, Guid[] input, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            s.VatReturnAsync(output, input, from, to, language ?? "en", ct)).RequireReport("vat-return");

        // The reports as PDF, with the same parameters.
        reports.MapGet("/trial-balance/pdf", async (Gamma.Erp.Services.Printing.PrintService s, DateOnly from, DateOnly to, Guid? chart, string? language,
            Guid? costCenter, Guid? company, CancellationToken ct) => Pdf(await s.TrialBalanceAsync(from, to, chart, language ?? "en", costCenter, ct, company))).RequireReport("trial-balance");
        reports.MapGet("/ledger/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid account, DateOnly from, DateOnly to, string? language,
            Guid? costCenter, CancellationToken ct) => await s.LedgerAsync(account, from, to, language ?? "en", costCenter, ct) is { } pdf ? Pdf(pdf) : Results.NotFound()).RequireReport("ledger");
        reports.MapGet("/vat-register/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid[] category, DateOnly from, DateOnly to, string? language, CancellationToken ct) =>
            Pdf(await s.VatRegisterAsync(category, from, to, language ?? "en", ct))).RequireReport("vat-register");
        reports.MapGet("/vat-return/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid[] output, Guid[] input, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => Pdf(await s.VatReturnAsync(output, input, from, to, language ?? "en", ct))).RequireReport("vat-return");

        api.MapGet("/cost-centers/{id:guid}/balance", async (Gamma.Erp.Services.Reports.ReportService s, Guid id, DateOnly? until, CancellationToken ct) =>
            await s.CostCenterBalanceAsync(id, until, ct) is { } b ? Results.Ok(b) : Results.NotFound()).ServiceChecks("ReportService: only cost centres the user sees").WithTags("cost-centers");
        api.MapGet("/employees/{id:guid}/ledger", async (Gamma.Erp.Services.Reports.ReportService s, Guid id, DateOnly from, DateOnly to, CancellationToken ct) =>
            await s.EmployeeLedgerAsync(id, from, to, ct) is { } l ? Results.Ok(l) : Results.NotFound()).WithTags("employees").RequireReport("staff-ledger");
        api.MapGet("/cost-centers/{id:guid}/ledger", async (Gamma.Erp.Services.Reports.ReportService s, Guid id, DateOnly from, DateOnly to, CancellationToken ct) =>
            await s.CostCenterLedgerAsync(id, from, to, ct) is { } l ? Results.Ok(l) : Results.NotFound()).WithTags("cost-centers").RequireReport("cost-center-ledger");
        api.MapGet("/cost-centers/{id:guid}/ledger/xlsx", async (Gamma.Erp.Services.Reports.ReportService s, Guid id, DateOnly from, DateOnly to, CancellationToken ct) =>
            await s.CostCenterLedgerAsync(id, from, to, ct) is { } l ? Xlsx(l, "cost-centre-ledger") : Results.NotFound()).WithTags("cost-centers").RequireReport("cost-center-ledger");
        api.MapGet("/cost-centers/{id:guid}/ledger/pdf", async (Gamma.Erp.Services.Printing.PrintService s, Guid id, DateOnly from, DateOnly to, string? language,
            CancellationToken ct) => await s.CostCenterLedgerAsync(id, from, to, language ?? "en", ct) is { } pdf ? Pdf(pdf) : Results.NotFound()).WithTags("cost-centers").RequireReport("cost-center-ledger");
    }
}
