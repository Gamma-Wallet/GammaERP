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
    private static void MapCrmAndRepairs(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder pipeline, RouteGroupBuilder repairs)
    {
        // The pipeline: what a form offers, the board, moving by hand, the forecast.
        pipeline.MapGet("/form", (Gamma.Erp.Services.Opportunities.OpportunityService s, string? language, CancellationToken ct) => s.FormAsync(language ?? "en", ct)).AnyUser("the stages and lists the opportunity form offers");
        pipeline.MapGet("/board", (Gamma.Erp.Services.Opportunities.OpportunityService s, string? language, CancellationToken ct) => s.BoardAsync(language ?? "en", ct)).RequireScreen("opportunity-board");
        pipeline.MapPut("/{id:guid}/stage", async (Gamma.Erp.Services.Opportunities.OpportunityService s, Guid id, OpportunityMove move, CancellationToken ct) =>
        {
            await s.MoveAsync(id, move.StageId, move.LostReason, ct);
            return Results.NoContent();
        }).RequireScreen("opportunity-board").RequireScreen("opportunity-board");
        pipeline.MapGet("/{id:guid}/documents", async (Gamma.Erp.Services.Opportunities.OpportunityService s, DocumentService documents, Guid id, string? language, CancellationToken ct) =>
            await s.SeesAsync(id, ct) ? Results.Ok(await documents.OpportunityDocumentsAsync(id, language ?? "en", ct)) : Results.NotFound()).ServiceChecks("OpportunityService: only an opportunity the user sees");
        pipeline.MapGet("/documents-report", (Gamma.Erp.Services.Opportunities.OpportunityService s, DateOnly? from, DateOnly? to, Guid? stage, string? language, CancellationToken ct) =>
            s.DocumentsReportAsync(from, to, stage, language ?? "en", ct)).RequireReport("opportunity-documents");
        pipeline.MapGet("/documents-report/xlsx", async (Gamma.Erp.Services.Opportunities.OpportunityService s, DateOnly? from, DateOnly? to, Guid? stage, string? language, CancellationToken ct) =>
            Xlsx(await s.DocumentsReportAsync(from, to, stage, language ?? "en", ct), "opportunity-documents")).RequireReport("opportunity-documents");
        pipeline.MapGet("/forecast", (Gamma.Erp.Services.Opportunities.OpportunityService s, string? language, CancellationToken ct) => s.ForecastAsync(language ?? "en", ct)).RequireReport("opportunity-forecast");
        pipeline.MapGet("/forecast/xlsx", async (Gamma.Erp.Services.Opportunities.OpportunityService s, string? language, CancellationToken ct) =>
            Xlsx(await s.ForecastAsync(language ?? "en", ct), "forecast")).RequireReport("opportunity-forecast");

        // Repairs: every step by hand.
        repairs.MapGet("/", (RepairService s, string? language, CancellationToken ct) => s.BoardAsync(language ?? "en", ct));
        repairs.MapGet("/clients", (RepairService s, string search, string? language, CancellationToken ct) => s.ClientsAsync(search, language ?? "en", ct));
        repairs.MapPost("/", (RepairService s, NewRepairRequest body, CancellationToken ct) => s.NewAsync(body, ct));
        repairs.MapPost("/{id:guid}/move/{stage:guid}", async (RepairService s, Guid id, Guid stage, CancellationToken ct) =>
        {
            await s.MoveAsync(id, stage, ct);
            return Results.NoContent();
        });
        repairs.MapPost("/{id:guid}/technician", async (RepairService s, Guid id, Guid? technician, CancellationToken ct) =>
        {
            await s.AssignAsync(id, technician, ct);
            return Results.NoContent();
        });
        repairs.MapPost("/{id:guid}/offer", (RepairService s, Guid id, CancellationToken ct) => s.OfferAsync(id, ct));
        repairs.MapPost("/{id:guid}/bill", (RepairService s, Guid id, CancellationToken ct) => s.BillAsync(id, ct));
        repairs.MapPost("/{id:guid}/diagnosis", (RepairService s, Guid id, string? language, CancellationToken ct) => s.BillDiagnosisAsync(id, language ?? "en", ct));
        repairs.MapPost("/{id:guid}/decide", async (RepairService s, Guid id, bool accepted, CancellationToken ct) =>
        {
            await s.DecideAsync(id, accepted, ct);
            return Results.NoContent();
        });
    }
}
